using System.Globalization;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Kada.Core;
using Microsoft.Win32;

namespace Kada.Services;

public enum SistemBolumu { Genel, Islemci, EkranKarti, Bellek, Disk, Ag, Pil, Pc }

/// <summary>Oran verilirse satırın altında doluluk çubuğu çizilir.</summary>
public sealed record BilgiSatiri(string Ad, string Deger, double? Oran = null);

/// <summary>
/// Bilgisayar bilgilerini Windows'un kendi arayüzlerinden, yönetici izni ve sürücü istemeden okur. (Sıcaklık programlarının
/// yüklediği çekirdek sürücüleri oyun korumalarına takılır.) Sayfa kapalıyken hiçbir şey okunmaz.
/// </summary>
public sealed class SistemBilgisi(GucServisi guc) : IDisposable
{
    static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    const double Gb = 1024.0 * 1024 * 1024;

    readonly Lock _kilit = new();
    readonly SistemOlcer _olcer = new();
    readonly Dictionary<string, List<Dictionary<string, object?>>> _sorgular = [];
    readonly Dictionary<string, (long Zaman, long Alinan, long Giden)> _ag = [];
    SayacGrubu? _sayaclar;
    Nvml? _nvml;
    bool _nvmlDenendi;
    readonly HashSet<string> _yazilan = [];

    /// <summary>Donanımı beklediği için arka planda çağrılır.</summary>
    public List<BilgiSatiri> Oku(SistemBolumu b)
    {
        lock (_kilit)
        {
            var satirlar = new List<BilgiSatiri>();
            try
            {
                foreach (var s in Satirlar(b)) if (s.Deger.Length > 0) satirlar.Add(s);
            }
            catch (Exception e)
            {
                // Bir kaynak okunamazsa o ana kadar okunanlar yine gösterilir. Her saniye okunduğu için bir kez yazılır.
                if (_yazilan.Add($"{b} {e.GetType().Name}")) Gunluk.Yaz($"Sistem bilgisi {b}", e);
                if (satirlar.Count == 0) satirlar.Add(new("Bu bilgi okunamadı", ""));
            }
            return satirlar;
        }
    }

    IEnumerable<BilgiSatiri> Satirlar(SistemBolumu b) => b switch
    {
        SistemBolumu.Islemci => Islemci(), SistemBolumu.EkranKarti => EkranKarti(), SistemBolumu.Bellek => Bellek(), SistemBolumu.Disk => Disk(),
        SistemBolumu.Ag => Ag(), SistemBolumu.Pil => PilBilgisi(), SistemBolumu.Pc => Pc(), _ => []
    };

    /// <summary>Genel sayfası için. Nvml burada kullanılmaz: sorulduğunda uyuyan ekran kartını uyandırıp pil harcatır.</summary>
    public (Sicaklik? Isi, double? EkranKarti) Ozet() { lock (_kilit) return (Isi(), Sayaclar().Deger(Sayac.EkranKullanimi) / 100); }

    Sicaklik? Isi() => guc.IsiOku();

    // ---- Bölümler ----

    IEnumerable<BilgiSatiri> Islemci()
    {
        var c = Sorgu("Win32_Processor", "NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed,L2CacheSize,L3CacheSize").FirstOrDefault();
        using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        yield return new("Model", Temiz(k?.GetValue("ProcessorNameString")));
        var kullanim = _olcer.Oku().Islemci;
        yield return new("Kullanım", Yuzde(kullanim), kullanim);
        var mhz = k?.GetValue("~MHz") is int m ? m : 0;
        var hiz = Sayaclar().Deger(Sayac.IslemciHizi) is { } h && mhz > 0 ? mhz * h / 100 : 0;
        yield return new("Hız", mhz == 0 ? "" : (hiz > 0 ? $"{Ghz(hiz)}, " : "") + $"temel {Ghz(mhz)}");
        if (Isi() is { } i) yield return new("Sıcaklık ve fan", $"{i.IslemciDerece}°C, {i.IslemciFan} dev/dk");
        var cekirdek = Sayi(c, "NumberOfCores");
        yield return new("Çekirdek", (cekirdek > 0 ? $"{cekirdek} çekirdek, " : "") + $"{Environment.ProcessorCount} iş parçacığı");
        yield return new("Önbellek", Sayi(c, "L3CacheSize") is > 0 and var l3 ? $"L2 {Mb(Sayi(c, "L2CacheSize"))}, L3 {Mb(l3)}" : "");
        if (PerformansBilgisi() is { } p)
            yield return new("Çalışan", $"{p.Surec} işlem, {p.IsParcacigi.ToString("N0", Tr)} iş parçacığı");
        yield return new("Açık kalma süresi", Sure(TimeSpan.FromMilliseconds(Environment.TickCount64)));
    }

    IEnumerable<BilgiSatiri> EkranKarti()
    {
        var kartlar = Sorgu("Win32_VideoController", "Name,DriverVersion,PNPDeviceID").Where(x => Yazi(x, "PNPDeviceID").StartsWith("PCI", StringComparison.OrdinalIgnoreCase)).ToList();
        for (var n = 0; Nv()?.Oku(n) is { } g; n++)
        {
            yield return new("Model", g.Ad);
            yield return new("Kullanım", $"%{g.Kullanim}", g.Kullanim / 100.0);
            yield return new("Görüntü belleği", string.Format(Tr, "{0:0.0} / {1:0.0} GB", g.Dolu / Gb, g.Toplam / Gb), g.Toplam > 0 ? (double)g.Dolu / g.Toplam : 0);
            var fan = Isi() is { EkranFan: > 0 } i ? $", {i.EkranFan} dev/dk" : "";
            yield return new("Sıcaklık ve fan", g.Derece > 0 ? $"{g.Derece}°C{fan}" : "");
            yield return new("Hız", g.Mhz > 0 ? $"{g.Mhz} MHz, bellek {g.BellekMhz} MHz" : "");
            yield return new("Güç", g.MiliWatt > 0 ? string.Format(Tr, "{0:0.0} W", g.MiliWatt / 1000.0) : "");
            yield return new("Sürücü", g.Surucu);
            kartlar.RemoveAll(x => Yazi(x, "Name").Contains("NVIDIA", StringComparison.OrdinalIgnoreCase));
        }
        foreach (var x in kartlar)
        {
            yield return new(kartlar.Count == 1 && _nvml is null ? "Model" : "Diğer kart", Temiz(x["Name"]));
            yield return new("Sürücü", Yazi(x, "DriverVersion"));
        }
        if (_nvml is null && Sayaclar().Deger(Sayac.EkranKullanimi) is { } u) yield return new("Kullanım", Yuzde(u / 100), u / 100);
        foreach (var e in Ekranlar()) yield return e;
    }

    IEnumerable<BilgiSatiri> Bellek()
    {
        var (_, oran, dolu, toplam) = _olcer.Oku();
        yield return new("Kullanılan", string.Format(Tr, "{0:0.0} / {1:0.0} GB", dolu, toplam), oran);
        yield return new("Boş", string.Format(Tr, "{0:0.0} GB", toplam - dolu));
        if (PerformansBilgisi() is { } p)
        {
            yield return new("Önbellekte", string.Format(Tr, "{0:0.0} GB", p.Onbellek / Gb));
            yield return new("Ayrılan (disk dahil)", string.Format(Tr, "{0:0.0} / {1:0.0} GB", p.Ayrilan / Gb, p.AyrilanSinir / Gb), p.AyrilanSinir > 0 ? (double)p.Ayrilan / p.AyrilanSinir : 0);
        }
        var moduller = Sorgu("Win32_PhysicalMemory", "Capacity,Speed,ConfiguredClockSpeed,Manufacturer,PartNumber,SMBIOSMemoryType");
        var yuva = Sorgu("Win32_PhysicalMemoryArray", "MemoryDevices").Sum(x => Sayi(x, "MemoryDevices"));
        if (moduller.Count > 0) yield return new("Yuva", yuva >= moduller.Count ? $"{moduller.Count} / {yuva} dolu" : $"{moduller.Count} dolu");
        foreach (var (m, i) in moduller.Select((m, i) => (m, i + 1)))
        {
            var hiz = Sayi(m, "ConfiguredClockSpeed") is > 0 and var h ? h : Sayi(m, "Speed");
            var tur = Sayi(m, "SMBIOSMemoryType") switch { 24 => "DDR3 ", 26 => "DDR4 ", 30 => "LPDDR4 ", 34 => "DDR5 ", 35 => "LPDDR5 ", _ => "" };
            yield return new($"{i}. bellek", $"{Sayi(m, "Capacity") / Gb:0} GB {tur}{(hiz > 0 ? hiz + " MT/s " : "")}{Uretici(Yazi(m, "Manufacturer"))}".TrimEnd());
        }
    }

    IEnumerable<BilgiSatiri> Disk()
    {
        foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable && d.IsReady))
        {
            double bos = d.TotalFreeSpace, toplam = d.TotalSize;
            if (toplam <= 0) continue;
            var ad = d.Name.TrimEnd('\\') + (d.VolumeLabel is { Length: > 0 and <= 12 } e ? " " + e : "");
            yield return new(ad, $"{Boyut(bos)} boş / {Boyut(toplam)}", 1 - bos / toplam);
        }
        if (Sayaclar() is { } s && s.Deger(Sayac.DiskOkuma) is { } o && s.Deger(Sayac.DiskYazma) is { } y)
        {
            yield return new("Okuma", Boyut(o) + "/sn");
            yield return new("Yazma", Boyut(y) + "/sn");
            if (s.Deger(Sayac.DiskMesgul) is { } m) yield return new("Etkin süre", Yuzde(Math.Min(1, m / 100)), Math.Min(1, m / 100));
        }
        var diskler = Sorgu("MSFT_PhysicalDisk", "FriendlyName,MediaType,BusType,HealthStatus,Size", @"root\Microsoft\Windows\Storage");
        foreach (var d in diskler)
        {
            var tur = Sayi(d, "BusType") == 17 ? "NVMe SSD" : Sayi(d, "BusType") == 7 ? "USB" : Sayi(d, "MediaType") switch { 3 => "HDD", 4 => "SSD", _ => "" };
            var saglik = d["HealthStatus"] is null ? "" : Sayi(d, "HealthStatus") switch { 0 => "sağlıklı", 1 => "uyarı veriyor", 2 => "arızalı", _ => "" };
            yield return new(Temiz(d["FriendlyName"]), string.Join(", ", new[] { Boyut(Sayi(d, "Size")), tur, saglik }.Where(x => x.Length > 0)));
        }
        if (diskler.Count == 0)
            foreach (var d in Sorgu("Win32_DiskDrive", "Model,Size")) yield return new(Temiz(d["Model"]), Boyut(Sayi(d, "Size")));
    }

    IEnumerable<BilgiSatiri> Ag()
    {
        var hepsi = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Select(n => (Kart: n, Ip: n.GetIPProperties())).Where(x => x.Ip.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any))).ToList();
        if (hepsi.Count == 0) { yield return new("Bağlantı", "İnternet bağlantısı yok"); yield break; }
        foreach (var (n, ip) in hepsi)
        {
            var s = n.GetIPStatistics();
            var simdi = Environment.TickCount64;
            var (inen, giden) = (0.0, 0.0);
            if (_ag.TryGetValue(n.Id, out var o) && simdi > o.Zaman)
            {
                var sn = (simdi - o.Zaman) / 1000.0;
                (inen, giden) = (Math.Max(0, s.BytesReceived - o.Alinan) / sn, Math.Max(0, s.BytesSent - o.Giden) / sn);
            }
            _ag[n.Id] = (simdi, s.BytesReceived, s.BytesSent);
            var tur = n.NetworkInterfaceType switch { NetworkInterfaceType.Wireless80211 => "Wi-Fi", NetworkInterfaceType.Ethernet => "Kablolu", _ => n.Name };
            yield return new("Bağlantı", tur + (n.Speed is > 0 and < 100_000_000_000 ? $", {n.Speed / 1_000_000} Mbit/sn" : ""));
            yield return new("İndirme", Boyut(inen) + "/sn");
            yield return new("Yükleme", Boyut(giden) + "/sn");
            yield return new("Toplam", $"{Boyut(s.BytesReceived)} indi, {Boyut(s.BytesSent)} gitti");
            yield return new("IP adresi", ip.UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "");
            yield return new("Ağ geçidi", ip.GatewayAddresses.First(g => g.Address.AddressFamily == AddressFamily.InterNetwork).Address.ToString());
            yield return new("DNS", string.Join(", ", ip.DnsAddresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Take(2)));
            yield return new("Ağ kartı", n.Description);
        }
    }

    IEnumerable<BilgiSatiri> PilBilgisi()
    {
        var p = CihazServisi.PilOku();
        if (!p.Var) { yield return new("Pil", "Bu bilgisayarda pil yok"); yield break; }
        yield return new("Doluluk", $"%{p.Yuzde}", p.Yuzde / 100.0);
        Windows.Devices.Power.BatteryReport? r = null;
        try { r = Windows.Devices.Power.Battery.AggregateBattery.GetReport(); } catch (Exception e) when (e is COMException or TypeLoadException or InvalidOperationException) { }
        var mw = r?.ChargeRateInMilliwatts ?? 0;
        yield return new("Durum", mw > 0 ? string.Format(Tr, "Şarj oluyor, {0:0.0} W", mw / 1000.0) : mw < 0 ? string.Format(Tr, "Pilden çalışıyor, {0:0.0} W", -mw / 1000.0) : p.Prizde ? "Prizde" : "Pilden çalışıyor");
        if (!p.Prizde && Native.GetSystemPowerStatus(out var s) && s.LifeTime > 0) yield return new("Kalan süre", "Yaklaşık " + Sure(TimeSpan.FromSeconds(s.LifeTime)));
        if (r?.RemainingCapacityInMilliwattHours is { } kalan && r.FullChargeCapacityInMilliwattHours is > 0 and var tam)
        {
            yield return new("Enerji", string.Format(Tr, "{0:0.0} / {1:0.0} Wh", kalan / 1000.0, tam / 1000.0));
            if (r.DesignCapacityInMilliwattHours is > 0 and var ilk)
            {
                yield return new("Pil sağlığı", $"%{Math.Min(100, 100.0 * tam / ilk):0}", Math.Min(1, (double)tam / ilk));
                yield return new("Fabrika kapasitesi", string.Format(Tr, "{0:0.0} Wh", ilk / 1000.0));
            }
        }
        if (Sorgu("BatteryCycleCount", "CycleCount", @"root\wmi").FirstOrDefault() is { } d && Sayi(d, "CycleCount") is > 0 and var n) yield return new("Şarj döngüsü", n.ToString());
    }

    IEnumerable<BilgiSatiri> Pc()
    {
        using var b = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        yield return new("Bilgisayar", $"{Temiz(b?.GetValue("SystemManufacturer"))} {Temiz(b?.GetValue("SystemProductName"))}".Trim());
        yield return new("Ad", Environment.MachineName);
        yield return new("Anakart", $"{Temiz(b?.GetValue("BaseBoardManufacturer"))} {Temiz(b?.GetValue("BaseBoardProduct"))}".Trim());
        yield return new("BIOS", string.Join(", ", new[] { Temiz(b?.GetValue("BIOSVersion")), Temiz(b?.GetValue("BIOSReleaseDate")) }.Where(x => x.Length > 0)));
        using var w = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        var yapi = Environment.OSVersion.Version.Build;
        var ad = Temiz(w?.GetValue("ProductName"));
        if (yapi >= 22000) ad = ad.Replace("Windows 10", "Windows 11"); // Windows 11 bu kayıtta hâlâ 10 yazar.
        yield return new("Windows", $"{ad} {Temiz(w?.GetValue("DisplayVersion"))}".Trim());
        yield return new("Yapı", yapi + (w?.GetValue("UBR") is int u ? "." + u : ""));
        yield return new("Windows kurulumu", w?.GetValue("InstallDate") is int t && t > 0 ? DateTimeOffset.FromUnixTimeSeconds((uint)t).LocalDateTime.ToString("d MMMM yyyy", Tr) : "");
        yield return new("Son açılış", DateTime.Now.AddMilliseconds(-Environment.TickCount64).ToString("d MMMM HH:mm", Tr));
        yield return new("Güvenli önyükleme", Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", null) is int g ? g == 1 ? "Açık" : "Kapalı" : "");
    }

    static IEnumerable<BilgiSatiri> Ekranlar()
    {
        var n = 1;
        foreach (var m in Native.Monitorler())
        {
            var d = new DEVMODE { Boy = (ushort)Marshal.SizeOf<DEVMODE>() };
            if (EnumDisplaySettingsW(m.Ad, -1, ref d)) yield return new($"{n++}. ekran", $"{d.En} × {d.Yukseklik}{(d.Hz > 1 ? $", {d.Hz} Hz" : "")}, %{m.Olcek * 100:0} ölçek");
        }
    }

    // ---- Biçim ----

    static string Yuzde(double o) => $"%{o * 100:0}";
    static string Ghz(double mhz) => string.Format(Tr, "{0:0.00} GHz", mhz / 1000);
    static string Mb(long kb) => string.Format(Tr, "{0:0.#} MB", kb / 1024.0);
    static string Temiz(object? o) => string.Join(' ', (o as string ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));
    static string Uretici(string s) => Temiz(s) is { Length: > 0 } t && !t.Equals("Unknown", StringComparison.OrdinalIgnoreCase) && !t.All(Uri.IsHexDigit) ? t : "";
    static string Yazi(Dictionary<string, object?> k, string ad) => k.GetValueOrDefault(ad) as string ?? "";
    static long Sayi(Dictionary<string, object?>? k, string ad) => k?.GetValueOrDefault(ad) is IConvertible v ? Convert.ToInt64(v, CultureInfo.InvariantCulture) : 0;
    static string Boyut(double b) => Bicim.Boyut(b);
    static string Sure(TimeSpan t) => t.TotalDays >= 1 ? $"{(int)t.TotalDays} gün {t.Hours} sa" : t.TotalHours >= 1 ? $"{(int)t.TotalHours} sa {t.Minutes} dk" : $"{t.Minutes} dk";

    // ---- Kaynaklar ----

    /// <summary>Donanım değişmediği için her sorgu bir kez yapılır.</summary>
    List<Dictionary<string, object?>> Sorgu(string sinif, string alanlar, string ad = @"root\cimv2")
    {
        if (_sorgular.TryGetValue(sinif, out var hazir)) return hazir;
        var liste = new List<Dictionary<string, object?>>();
        try
        {
            using var a = new ManagementObjectSearcher(new ManagementScope(ad), new ObjectQuery($"SELECT {alanlar} FROM {sinif}"), new() { Timeout = TimeSpan.FromSeconds(10) });
            using var s = a.Get();
            foreach (var o in s) using (o) liste.Add(alanlar.Split(',').ToDictionary(x => x, x => (object?)o[x]));
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException or PlatformNotSupportedException or InvalidCastException) { Gunluk.Yaz($"{sinif} okunamadı: {e.Message}"); }
        return _sorgular[sinif] = liste;
    }

    Nvml? Nv()
    {
        if (!_nvmlDenendi) { _nvmlDenendi = true; _nvml = Nvml.Ac(); }
        return _nvml;
    }

    enum Sayac { IslemciHizi, DiskOkuma, DiskYazma, DiskMesgul, EkranKullanimi }

    SayacGrubu Sayaclar()
    {
        _sayaclar ??= new(@"\Processor Information(_Total)\% Processor Performance", @"\PhysicalDisk(_Total)\Disk Read Bytes/sec",
            @"\PhysicalDisk(_Total)\Disk Write Bytes/sec", @"\PhysicalDisk(_Total)\% Disk Time", @"\GPU Engine(*engtype_3D)\Utilization Percentage");
        _sayaclar.Topla();
        return _sayaclar;
    }

    /// <summary>Sayfa kapanınca ekran kartını uyanık tutan bağlantı ve sayaçlar bırakılır.</summary>
    public void Birak()
    {
        lock (_kilit)
        {
            _nvml?.Dispose(); _nvml = null; _nvmlDenendi = false;
            _sayaclar?.Dispose(); _sayaclar = null;
            _ag.Clear();
        }
    }

    public void Dispose() => Birak();

    (long Onbellek, long Ayrilan, long AyrilanSinir, uint Surec, uint IsParcacigi)? PerformansBilgisi()
    {
        var p = new PERFORMANCE_INFORMATION { Boy = (uint)Marshal.SizeOf<PERFORMANCE_INFORMATION>() };
        if (!K32GetPerformanceInfo(ref p, p.Boy)) return null;
        long s = p.Sayfa;
        return (p.Onbellek * s, p.Ayrilan * s, p.AyrilanSinir * s, p.Surec, p.IsParcacigi);
    }

    /// <summary>Windows performans sayaçları (PDH). Hız sayaçları ilk okumada değer vermez.</summary>
    sealed class SayacGrubu : IDisposable
    {
        readonly IntPtr _sorgu;
        readonly IntPtr[] _s;
        long _son;

        public SayacGrubu(params string[] yollar)
        {
            _s = new IntPtr[yollar.Length];
            if (PdhOpenQueryW(null, 0, out _sorgu) != 0) return;
            for (var i = 0; i < yollar.Length; i++) if (PdhAddEnglishCounterW(_sorgu, yollar[i], 0, out _s[i]) != 0) _s[i] = 0;
        }

        public void Topla()
        {
            if (_sorgu == 0 || (_son != 0 && Environment.TickCount64 - _son < 400)) return;
            _son = Environment.TickCount64;
            PdhCollectQueryData(_sorgu);
        }

        /// <summary>Yıldızlı sayaçta bütün örneklerin toplamı.</summary>
        public unsafe double? Deger(Sayac ad)
        {
            var c = _s[(int)ad];
            if (c == 0) return null;
            if (ad != Sayac.EkranKullanimi) return PdhGetFormattedCounterValue(c, 0x8200 /* %100 üstünü kesme: işlemci hızlanınca aşar */, 0, out var v) == 0 && v.Durum is 0 or 1 ? v.Deger : null;
            uint boy = 0;
            if (PdhGetFormattedCounterArrayW(c, 0x200, ref boy, out _, null) != 0x800007D2 || boy == 0) return null; // PDH_MORE_DATA
            var t = new byte[boy];
            fixed (byte* b = t)
            {
                if (PdhGetFormattedCounterArrayW(c, 0x200, ref boy, out var n, b) != 0) return null;
                var toplam = 0.0;
                for (var i = 0; i < n; i++) if (((OGE*)b)[i].Deger is { Durum: 0 or 1 } d) toplam += d.Deger;
                return Math.Clamp(toplam, 0, 100);
            }
        }

        public void Dispose() { if (_sorgu != 0) PdhCloseQuery(_sorgu); }

        [StructLayout(LayoutKind.Explicit, Size = 16)] struct DEGER { [FieldOffset(0)] public uint Durum; [FieldOffset(8)] public double Deger; }
        [StructLayout(LayoutKind.Sequential)] struct OGE { public IntPtr Ad; public DEGER Deger; }
        [DllImport("pdh", CharSet = CharSet.Unicode)] static extern uint PdhOpenQueryW(string? kaynak, IntPtr veri, out IntPtr sorgu);
        [DllImport("pdh", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr sorgu, string yol, IntPtr veri, out IntPtr sayac);
        [DllImport("pdh")] static extern uint PdhCollectQueryData(IntPtr sorgu);
        [DllImport("pdh")] static extern uint PdhGetFormattedCounterValue(IntPtr sayac, uint bicim, IntPtr tur, out DEGER deger);
        [DllImport("pdh")] static extern unsafe uint PdhGetFormattedCounterArrayW(IntPtr sayac, uint bicim, ref uint boy, out uint adet, byte* ogeler);
        [DllImport("pdh")] static extern uint PdhCloseQuery(IntPtr sorgu);
    }

    /// <summary>NVIDIA sürücüsüyle gelen nvml.dll (NVIDIA Management Library).</summary>
    sealed class Nvml : IDisposable
    {
        public readonly record struct Kart(string Ad, int Kullanim, long Dolu, long Toplam, int Derece, int Mhz, int BellekMhz, int MiliWatt, string Surucu);

        public static Nvml? Ac()
        {
            try { return nvmlInit_v2() == 0 ? new() : null; }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return null; }
        }

        public unsafe Kart? Oku(int sira)
        {
            if (nvmlDeviceGetHandleByIndex_v2((uint)sira, out var h) != 0) return null;
            var t = stackalloc byte[96];
            var ad = nvmlDeviceGetName(h, t, 96) == 0 ? Marshal.PtrToStringUTF8((IntPtr)t) ?? "" : "NVIDIA";
            var surucu = nvmlSystemGetDriverVersion(t, 80) == 0 ? Marshal.PtrToStringUTF8((IntPtr)t) ?? "" : "";
            nvmlDeviceGetUtilizationRates(h, out var u);
            nvmlDeviceGetMemoryInfo(h, out var b);
            nvmlDeviceGetTemperature(h, 0, out var derece);
            nvmlDeviceGetClockInfo(h, 0, out var mhz);
            nvmlDeviceGetClockInfo(h, 2, out var bellek);
            if (nvmlDeviceGetPowerUsage(h, out var guc) != 0) guc = 0;
            return new(ad, (int)Math.Min(100, u.Gpu), (long)b.Dolu, (long)b.Toplam, (int)derece, (int)mhz, (int)bellek, (int)guc, surucu);
        }

        public void Dispose() => nvmlShutdown();

        [StructLayout(LayoutKind.Sequential)] struct KULLANIM { public uint Gpu, Bellek; }
        [StructLayout(LayoutKind.Sequential)] struct BELLEK { public ulong Toplam, Bos, Dolu; }
        const string D = "nvml";
        [DllImport(D), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlInit_v2();
        [DllImport(D)] static extern int nvmlShutdown();
        [DllImport(D)] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr h);
        [DllImport(D)] static extern unsafe int nvmlDeviceGetName(IntPtr h, byte* s, uint n);
        [DllImport(D)] static extern unsafe int nvmlSystemGetDriverVersion(byte* s, uint n);
        [DllImport(D)] static extern int nvmlDeviceGetUtilizationRates(IntPtr h, out KULLANIM u);
        [DllImport(D)] static extern int nvmlDeviceGetMemoryInfo(IntPtr h, out BELLEK b);
        [DllImport(D)] static extern int nvmlDeviceGetTemperature(IntPtr h, int tur, out uint d);
        [DllImport(D)] static extern int nvmlDeviceGetClockInfo(IntPtr h, int tur, out uint mhz);
        [DllImport(D)] static extern int nvmlDeviceGetPowerUsage(IntPtr h, out uint mw);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PERFORMANCE_INFORMATION { public uint Boy; public nint Ayrilan, AyrilanSinir, AyrilanTepe, Fiziksel, Kullanilabilir, Onbellek, CekirdekToplam, CekirdekSayfali, CekirdekSayfasiz, Sayfa; public uint Tutamac, Surec, IsParcacigi; }
    [DllImport("kernel32")] static extern bool K32GetPerformanceInfo(ref PERFORMANCE_INFORMATION p, uint boy);

    [StructLayout(LayoutKind.Explicit, Size = 220, CharSet = CharSet.Unicode)]
    struct DEVMODE { [FieldOffset(68)] public ushort Boy; [FieldOffset(172)] public uint En; [FieldOffset(176)] public uint Yukseklik; [FieldOffset(184)] public uint Hz; }
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string ad, int no, ref DEVMODE d);
}
