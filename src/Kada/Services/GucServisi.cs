using System.Management;
using System.Runtime.InteropServices;
using Kada.Core;

namespace Kada.Services;

public enum GucSonuc { Tamam, YalnizWindows, Basarisiz }

/// <summary>
/// Excalibur Control Center'daki üç modu değiştirir: üreticinin Windows güç planı ve anakartın fan/ısı profili.
/// Yalnızca üreticinin kullandığı üç değer yazılır; tanınmayan makinede donanıma hiçbir şey yazılmaz.
/// </summary>
public sealed class GucServisi
{
    static readonly Dictionary<GucModu, Guid> Planlar = new()
    {
        [GucModu.Performans] = new("a9932169-f1fb-4dff-9034-fe1c4ca1886e"),
        [GucModu.Oyun] = new("653fbb7f-248b-41d0-aa49-03fabbfd5e8e"),
        [GucModu.Ofis] = new("5da85d85-eb0c-4710-a805-6da8bbcf1f02"),
    };

    readonly Lock _kilit = new();
    bool _planVar, _genel;
    // Windows 10 1709 ve sonrasının güç modu kaydırıcısı.
    static readonly Dictionary<GucModu, Guid> Genel_ = new()
    {
        [GucModu.Performans] = new("ded574b5-45a0-4f42-8737-46345c09c238"),
        [GucModu.Oyun] = Guid.Empty,
        [GucModu.Ofis] = new("961cc777-2547-4f9d-8174-7d86181b8a7a"),
    };

    /// <summary>Mod ve sıcaklık komutları bu makinede doğrulandı.</summary>
    public bool Donanim { get; private set; }
    /// <summary>Klavye ışığı komutu bütün Excalibur modellerinde aynıdır; arayüzün yanıt vermesi yeter.</summary>
    public bool Isik { get; private set; }
    public KlavyeModeli Klavye { get; private set; }
    public bool Var => Donanim || _planVar || _genel;
    /// <summary>Excalibur olmayan bilgisayar: üç düğme Windows'un güç modunu (tasarruf, dengeli, performans) değiştirir.</summary>
    public bool Genel => _genel;

    public AsusServisi Asus { get; } = new();

    public Task HazirlaAsync() => Task.Run(() =>
    {
        _planVar = Planlar.Values.All(PlanKurulu);
        // Aynı WMI sınıfı başka markalarda farklı anlama gelebilir; Excalibur olmayan bilgisayarda hiç denenmez.
        if (!Excalibur())
        {
            if (!_planVar) _genel = GenelOku() is not null;
            Asus.Hazirla();
            Gunluk.Yaz($"Güç modu: Windows={_genel}, planlar={_planVar}");
            return;
        }
        try
        {
            var bios = Gonder(ExcaliburPaketi.BiosOku());
            Isik = true;
            Klavye = new(ExcaliburPaketi.ModelNo(bios));
            Donanim = ExcaliburPaketi.BiosUygun(bios); // Üreticinin yazılımı da yalnızca bu koşula bakar.
            if (!Donanim) Gunluk.Yaz("Excalibur arayüzü beklenen yanıtı vermedi; donanım modu kapalı.");
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException or InvalidOperationException)
        {
            Gunluk.Yaz($"Excalibur arayüzü yok ya da izin yok: {e.GetType().Name} {e.Message}");
        }
        Gunluk.Yaz($"Güç modu: donanım={Donanim}, klavye ışığı={Isik}, planlar={_planVar}, model={Klavye.No}");
    });

    public Task<GucModu?> OkuAsync() => Task.Run(() =>
    {
        if (_genel) return GenelOku();
        // Üreticinin yazılımı da o anki modu Windows güç planından anlar.
        if (EtkinPlan() is { } p) return p;
        try { return Donanim ? DonanimModu() : null; }
        catch (Exception e) when (e is ManagementException or COMException or InvalidOperationException) { Gunluk.Yaz("Mod okuma", e); return null; }
    });

    public Task<Sicaklik?> IsiAsync() => Task.Run(IsiOku);

    public Sicaklik? IsiOku()
    {
        try { return Donanim ? ExcaliburPaketi.IsiCoz(Gonder(ExcaliburPaketi.IsiOku())) : null; }
        catch (Exception e) when (e is ManagementException or COMException or InvalidOperationException) { Gunluk.Yaz("Isı okuma", e); return null; }
    }

    public Task<GucSonuc> AyarlaAsync(GucModu m) => Task.Run(() =>
    {
        if (_genel)
        {
            if (PowerSetActiveOverlayScheme(Genel_[m]) != 0 || GenelOku() != m) return GucSonuc.Basarisiz;
            return Asus.Mod && !Asus.ModYaz(m) ? GucSonuc.YalnizWindows : GucSonuc.Tamam;
        }
        var plan = false;
        if (_planVar)
        {
            var g = Planlar[m];
            plan = PowerSetActiveScheme(0, ref g) == 0;
        }
        if (Donanim)
        {
            try
            {
                Gonder(ExcaliburPaketi.ModYaz(m));
                var okunan = DonanimModu(); // Bazı modeller bu değeri geri okutmaz; o zaman yazma başarılı sayılır.
                if (okunan is null || okunan == m) return GucSonuc.Tamam;
                Gunluk.Yaz($"Donanım {m} yerine {okunan} modunda kaldı.");
            }
            catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException or InvalidOperationException) { Gunluk.Yaz("Mod yazma", e); }
        }
        return plan ? GucSonuc.YalnizWindows : GucSonuc.Basarisiz;
    });

    public Task<bool> IsikAsync(KlavyeProfili p, bool acik) => Task.Run(() =>
    {
        if (!Isik) return false;
        try { foreach (var paket in p.Paketler(Klavye, acik)) Gonder(paket); return true; }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException or InvalidOperationException) { Gunluk.Yaz("Klavye ışığı", e); return false; }
    });

    GucModu? DonanimModu()
    {
        for (var i = 0; i < 3; i++)
        {
            if (ExcaliburPaketi.ModCoz(Gonder(ExcaliburPaketi.ModOku())) is { } m) return m;
            Thread.Sleep(40);
        }
        return null;
    }

    /// <summary>Paketi yazar ve yanıtı okur. Kutu ortak olduğu için çağrılar sıraya girer.</summary>
    byte[] Gonder(byte[] paket)
    {
        lock (_kilit)
        {
            using (var o = Nesne()) { o["BufferBytes"] = paket; o.Put(); }
            using (var o = Nesne()) return o["BufferBytes"] as byte[] ?? throw new InvalidOperationException("Boş yanıt");
        }
    }

    static ManagementObject Nesne()
    {
        using var arama = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM RW_GMWMI");
        using var sonuc = arama.Get();
        return sonuc.Cast<ManagementObject>().FirstOrDefault() ?? throw new InvalidOperationException("RW_GMWMI bulunamadı");
    }

    public static GucModu? EtkinPlan()
    {
        if (PowerGetActiveScheme(0, out var p) != 0) return null;
        try
        {
            var g = Marshal.PtrToStructure<Guid>(p);
            return Planlar.Where(x => x.Value == g).Select(x => (GucModu?)x.Key).FirstOrDefault();
        }
        finally { LocalFree(p); }
    }

    static GucModu? GenelOku()
    {
        try { return PowerGetEffectiveOverlayScheme(out var g) == 0 ? Genel_.Where(x => x.Value == g).Select(x => (GucModu?)x.Key).FirstOrDefault() : null; }
        catch (EntryPointNotFoundException) { return null; }
    }

    static bool Excalibur()
    {
        using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\CASPER EXCALIBUR\ControlCenter")) if (k is not null) return true;
        using var b = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        return new[] { "SystemManufacturer", "SystemProductName", "SystemFamily" }.Any(a => b?.GetValue(a) is string s && (s.Contains("CASPER", StringComparison.OrdinalIgnoreCase) || s.Contains("EXCALIBUR", StringComparison.OrdinalIgnoreCase)));
    }

    static bool PlanKurulu(Guid g)
    {
        uint boy = 0;
        return PowerReadFriendlyName(0, ref g, 0, 0, 0, ref boy) == 0 && boy > 0;
    }

    [DllImport("powrprof")] static extern uint PowerSetActiveOverlayScheme(Guid mod);
    [DllImport("powrprof")] static extern uint PowerGetEffectiveOverlayScheme(out Guid mod);
    [DllImport("powrprof")] static extern uint PowerGetActiveScheme(IntPtr kok, out IntPtr plan);
    [DllImport("powrprof")] static extern uint PowerSetActiveScheme(IntPtr kok, ref Guid plan);
    [DllImport("powrprof")] static extern uint PowerReadFriendlyName(IntPtr kok, ref Guid plan, IntPtr alt, IntPtr ayar, IntPtr tampon, ref uint boy);
    [DllImport("kernel32")] static extern IntPtr LocalFree(IntPtr p);
}
