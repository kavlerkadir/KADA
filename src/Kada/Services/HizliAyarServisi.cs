using System.ComponentModel;
using System.Diagnostics;
using System.Management;
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace Kada.Services;

/// <summary>Var olmayan donanım null döner.</summary>
public sealed record HizliDurum(bool? Wifi, string? Ag, bool? Bluetooth, double? Parlaklik, bool EtkinNokta);

/// <summary>Windows'un Hızlı Ayarlar panelindeki düğmelerin, yönetici izni istemeyen ve belgelenmiş yolları.</summary>
public sealed class HizliAyarServisi
{
    IReadOnlyList<Radio>? _radyolar;
    bool? _izin;
    bool _parlaklikYok;
    double? _istenen;
    bool _yaziyor;
    readonly HashSet<string> _yazilan = [];

    public async Task<HizliDurum> OkuAsync()
    {
        // Radyo nesneleri tak çıkar adaptörlerde eskiyebilir; liste her seferinde yeniden alınır.
        _radyolar = await Dene<IReadOnlyList<Radio>?>("Radyolar", async () => await Radio.GetRadiosAsync(), null);
        var (ag, nokta) = await Task.Run(() => (Dene("Ağ adı", AgAdi, null), Dene("Etkin nokta", () => Nokta()?.TetheringOperationalState == TetheringOperationalState.On, false)));
        return new(Acik(RadioKind.WiFi), ag, Acik(RadioKind.Bluetooth), await Task.Run(ParlaklikOku), nokta);
    }

    bool? Acik(RadioKind tur) => _radyolar?.Where(r => r.Kind == tur && r.State != RadioState.Unknown).Select(r => (bool?)(r.State == RadioState.On)).Aggregate((bool?)null, (a, b) => (a ?? false) | b);

    /// <summary>İlk kullanımda Windows izin sorabildiği için arayüz sırasından çağrılır.</summary>
    public async Task<bool> RadyoAyarlaAsync(bool wifi, bool acik)
    {
        try
        {
            _izin ??= await Radio.RequestAccessAsync() == RadioAccessStatus.Allowed;
            if (_izin != true) { _izin = null; return false; }
            var oldu = false;
            foreach (var r in (await Radio.GetRadiosAsync()).Where(r => r.Kind == (wifi ? RadioKind.WiFi : RadioKind.Bluetooth)))
                oldu |= await r.SetStateAsync(acik ? RadioState.On : RadioState.Off) == RadioAccessStatus.Allowed;
            return oldu;
        }
        catch (Exception e) { Gunluk.Yaz("Radyo ayarı", e); return false; }
    }

    static string? AgAdi() => NetworkInformation.GetConnectionProfiles()
        .FirstOrDefault(p => p.IsWlanConnectionProfile && p.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None)?.ProfileName;

    static NetworkOperatorTetheringManager? Nokta() =>
        NetworkInformation.GetInternetConnectionProfile() is { } p ? NetworkOperatorTetheringManager.CreateFromConnectionProfile(p) : null;

    public async Task<bool> EtkinNoktaAyarlaAsync(bool acik)
    {
        try
        {
            if (await Task.Run(Nokta) is not { } n) return false;
            var s = acik ? await n.StartTetheringAsync() : await n.StopTetheringAsync();
            if (s.Status != TetheringOperationStatus.Success) Gunluk.Yaz($"Etkin nokta: {s.Status}");
            return s.Status == TetheringOperationStatus.Success;
        }
        catch (Exception e) { Gunluk.Yaz("Etkin nokta", e); return false; }
    }

    // ---- Parlaklık (yalnızca dizüstünün kendi ekranı) ----

    double? ParlaklikOku()
    {
        if (_parlaklikYok) return null;
        try
        {
            using var a = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active = TRUE");
            using var s = a.Get();
            foreach (var o in s) using (o) return (byte)o["CurrentBrightness"] / 100.0;
        }
        catch (Exception e)
        {
            // Desteklemeyen bilgisayarda her seferinde yeniden sorulmaz.
            _parlaklikYok = e is ManagementException { ErrorCode: ManagementStatus.NotSupported or ManagementStatus.InvalidClass } or PlatformNotSupportedException;
            BirKez("Parlaklık okuma", e);
        }
        return null;
    }

    /// <summary>Kaydırırken gelen ara değerlerden yalnızca sonuncusu yazılır.</summary>
    public async void ParlaklikAyarla(double oran)
    {
        _istenen = Math.Clamp(oran, 0, 1);
        if (_yaziyor) return;
        _yaziyor = true;
        while (_istenen is { } o)
        {
            _istenen = null;
            await Task.Run(() =>
            {
                try
                {
                    using var a = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active = TRUE");
                    using var s = a.Get();
                    foreach (ManagementObject m in s) using (m) m.InvokeMethod("WmiSetBrightness", [1u, (byte)Math.Round(o * 100)]);
                }
                catch (Exception e) { BirKez("Parlaklık ayarı", e); }
            });
        }
        _yaziyor = false;
    }

    /// <summary>Kullanıcı kaydırırken okunan eski değer çubuğu geri çekmesin.</summary>
    public bool ParlaklikYaziliyor => _yaziyor;

    // ---- Windows'un kendi ekranları ----

    /// <summary>Uygulamaların değiştirmesine izin verilmeyen ayarlar için Windows'un ilgili sayfası açılır.</summary>
    public static bool Ac(params string[] adresler)
    {
        foreach (var a in adresler)
            try { Process.Start(new ProcessStartInfo(a) { UseShellExecute = true })?.Dispose(); return true; }
            catch (Exception e) when (e is Win32Exception or FileNotFoundException) { Gunluk.Yaz($"Açılamadı: {a}", e); }
        return false;
    }

    /// <summary>Windows 11'in "Dinamik Aydınlatma"sına uyan klavye ya da başka ışıklı aygıt var mı. Bu ışığı arka plandaki uygulamalar değiştiremez.</summary>
    public static async Task<bool> IsikliAygitVarAsync()
    {
        if (Environment.OSVersion.Version.Build < 22621) return false;
        try { return (await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(Windows.Devices.Lights.LampArray.GetDeviceSelector())).Count > 0; }
        catch (Exception e) { Gunluk.Yaz("Işıklı aygıtlar", e); return false; }
    }

    async Task<T> Dene<T>(string ad, Func<Task<T>> is_, T yoksa) { try { return await is_(); } catch (Exception e) { BirKez(ad, e); return yoksa; } }
    T Dene<T>(string ad, Func<T> is_, T yoksa) { try { return is_(); } catch (Exception e) { BirKez(ad, e); return yoksa; } }
    void BirKez(string ad, Exception e) { lock (_yazilan) if (_yazilan.Add(ad)) Gunluk.Yaz(ad, e); }
}
