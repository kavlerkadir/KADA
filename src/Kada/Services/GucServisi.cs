using System.ComponentModel;
using System.Management;
using System.Runtime.InteropServices;
using Kada.Core;

namespace Kada.Services;

public enum GucSonuc { Tamam, YalnizWindows, Basarisiz }

/// <summary>
/// Bilgisayarın modunu değiştirir. Windows'un güç modu her bilgisayarda değişir; tanınan markalarda buna üreticinin fan profili de eklenir.
/// Tanınmayan makinede donanıma hiçbir şey yazılmaz.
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
    // Windows 10 1709 ve sonrasının güç modu. Yalnızca "Dengeli" plan seçiliyken etkilidir.
    static readonly Dictionary<GucModu, Guid> Genel_ = new()
    {
        [GucModu.Performans] = new("ded574b5-45a0-4f42-8737-46345c09c238"),
        [GucModu.Oyun] = Guid.Empty,
        [GucModu.Ofis] = new("961cc777-2547-4f9d-8174-7d86181b8a7a"),
    };
    // Windows'un eski güç planları.
    static readonly Guid Dengeli = new("381b4222-f694-41f0-9685-ff5bb260df2e"), EnYuksek = new("e9a42b02-d5df-448d-aa00-03f14749eb61");
    static readonly Dictionary<GucModu, Guid> Klasik = new()
    {
        [GucModu.Performans] = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"),
        [GucModu.Oyun] = Dengeli,
        [GucModu.Ofis] = new("a1841308-3541-4fab-bc81-f71556f20b4a"),
    };

    /// <summary>Mod ve sıcaklık komutları bu makinede doğrulandı.</summary>
    public bool Donanim { get; private set; }
    /// <summary>Klavye ışığı komutu bütün Excalibur modellerinde aynıdır; arayüzün yanıt vermesi yeter.</summary>
    public bool Isik { get; private set; }
    public KlavyeModeli Klavye { get; private set; }
    /// <summary>Excalibur olmayan bilgisayar: üç düğme Windows'un güç modunu (tasarruf, dengeli, performans) değiştirir.</summary>
    public bool Genel => _genel;

    public AsusServisi Asus { get; } = new();
    public IteServisi Ite { get; } = new();
    /// <summary>Yönetici izinli yardımcının tanıdığı donanım; yardımcı kurulmadıysa null.</summary>
    public MarkaDurumu? Marka { get; private set; }
    /// <summary>Üreticinin arayüzü var ama kullanmak için bir kez izin gerekiyor.</summary>
    public bool IzinGerek { get; private set; }
    public bool FanIzni { get; private set; }

    /// <summary>Yalnızca Excalibur olmayan bilgisayarda çağrılır. Yardımcı kuruluysa donanıma sorar.</summary>
    public async Task MarkaHazirlaAsync()
    {
        if (!_genel || Asus.Mod) return;
        // Işığı zaten doğrudan yöneten gövdede, fan modu bilinmiyorsa izin istemenin kazancı yoktur.
        var adaylar = await Task.Run(() => MarkaTanimi.Adaylar().Where(t => t.Olabilir() && !(Ite.Var && (t.Tur == MarkaTuru.Clevo || t.Tur == MarkaTuru.Uniwill && !UniwillPaketi.ModVar(Bilgisayar.Kart)))).ToList());
        if (adaylar.Count == 0) return;
        Marka = await MarkaKoprusu.IsteAsync();
        IzinGerek = !MarkaKoprusu.Yeni;
        FanIzni = IzinGerek && adaylar.Any(t => t.Tur != MarkaTuru.Clevo); // Clevo'da yalnızca ışık var.
        Gunluk.Yaz($"Üretici arayüzü: izin gerek={IzinGerek}, {Marka?.ToString() ?? "yanıt yok"}");
    }

    public async Task<bool> MarkaIsikAsync(int kademe, Renk renk)
    {
        if (await MarkaKoprusu.IsteAsync(kademe: kademe, renk: renk) is not { } d) return false;
        Marka = d;
        return d.Oldu;
    }

    public Task HazirlaAsync() => Task.Run(() =>
    {
        Gunluk.Yaz($"Bilgisayar: {Bilgisayar.Ozet}");
        _planVar = Planlar.Values.All(PlanKurulu);
        // Aynı WMI sınıfı başka markalarda farklı anlama gelebilir; Excalibur olmayan bilgisayarda hiç denenmez.
        if (!Excalibur()) { GenelHazirla(); return; }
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
        if (!Donanim && !_planVar) GenelHazirla(); // Excalibur olmayan Casper'lar (Nirvana gibi)
    });

    void GenelHazirla()
    {
        _genel = true;
        try { Asus.Hazirla(); Ite.Hazirla(); }
        catch (Exception e) when (e is Win32Exception or DllNotFoundException or EntryPointNotFoundException) { Gunluk.Yaz("Donanım tanıma", e); }
        Gunluk.Yaz($"Güç modu: Windows, şu an {GenelOku()}, plan {Plan()}, güç modu ayarı {Katman()?.ToString() ?? "yok"}");
    }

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

    /// <summary>Windows'un modu ile, varsa, üreticinin fan profili birlikte değişir.</summary>
    public async Task<GucSonuc> AyarlaAsync(GucModu m)
    {
        var windows = await WindowsAyarlaAsync(m);
        if (!_genel) return windows;
        bool? fan = null;
        if (Asus.Mod) fan = await Task.Run(() => Asus.ModYaz(m));
        else if (Marka is { Mod: true })
        {
            var d = await MarkaKoprusu.IsteAsync(mod: m);
            if (d is not null) Marka = d;
            fan = d is { Oldu: true };
        }
        return (windows, fan) switch { (GucSonuc.Tamam, false) => GucSonuc.YalnizWindows, (GucSonuc.Basarisiz, true) => GucSonuc.Tamam, _ => windows };
    }

    Task<GucSonuc> WindowsAyarlaAsync(GucModu m) => Task.Run(() =>
    {
        if (_genel) return GenelYaz(m) ? GucSonuc.Tamam : GucSonuc.Basarisiz;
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

    public static GucModu? EtkinPlan() => Plan() is { } g ? Planlar.Where(x => x.Value == g).Select(x => (GucModu?)x.Key).FirstOrDefault() : null;

    static Guid? Plan()
    {
        if (PowerGetActiveScheme(0, out var p) != 0) return null;
        try { return Marshal.PtrToStructure<Guid>(p); }
        finally { LocalFree(p); }
    }

    static bool PlanSec(Guid g) => PowerSetActiveScheme(0, ref g) == 0 && Plan() == g;

    static Guid? Katman()
    {
        try { return PowerGetEffectiveOverlayScheme(out var g) == 0 ? g : null; }
        catch (EntryPointNotFoundException) { return null; }
    }

    /// <summary>Tanınmayan plan ya da güç modu "Dengeli" sayılır; düğmeler her bilgisayarda çalışır.</summary>
    static GucModu GenelOku()
    {
        var plan = Plan();
        if (plan == EnYuksek) return GucModu.Performans;
        foreach (var (m, g) in Klasik) if (g == plan && m != GucModu.Oyun) return m;
        return Katman() is { } k ? Genel_.Where(x => x.Value == k).Select(x => (GucModu?)x.Key).FirstOrDefault() ?? GucModu.Oyun : GucModu.Oyun;
    }

    static bool GenelYaz(GucModu m)
    {
        // Eski planlar seçiliyken güç modu yok sayılır; önce "Dengeli"ye dönülür.
        var plan = Plan();
        if (plan == EnYuksek || Klasik.Any(x => x.Value == plan && x.Key != GucModu.Oyun)) PlanSec(Dengeli);
        if (KatmanYaz(m)) return true;
        // Üreticinin kendi planı güç modunu tutmuyor olabilir.
        if (Plan() != Dengeli && PlanSec(Dengeli) && KatmanYaz(m)) return true;
        var oldu = PlanSec(Klasik[m]);
        Gunluk.Yaz($"Güç modu ayarı tutmadı, güç planı {(oldu ? "değişti" : "de değişmedi")}: {m}");
        return oldu;
    }

    static bool KatmanYaz(GucModu m)
    {
        try
        {
            if (PowerSetActiveOverlayScheme(Genel_[m]) != 0) return false;
            for (var i = 0; i < 5; i++) { if (Katman() == Genel_[m]) return true; Thread.Sleep(40); }
        }
        catch (EntryPointNotFoundException) { }
        return false;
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
