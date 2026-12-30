using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Kada.Core;
using static Kada.Linux.DonanimServisi;

namespace Kada.Linux;

public enum SistemBolumu { Genel, Islemci, EkranKarti, Bellek, Disk, Ag, Pil, Pc }
public sealed record BilgiSatiri(string Ad, string Deger, double? Oran = null);

/// <summary>/proc ve /sys üzerinden okunan bilgisayar bilgileri. Yalnızca ada açıkken okunur.</summary>
public sealed class SistemServisi
{
    static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    (long Bos, long Toplam) _onceki;
    (long Gelen, long Giden, long An) _ag;
    double _gelen, _giden;
    (double? Kullanim, List<BilgiSatiri> Satirlar) _ekran = (null, []);
    long _ekranAn;

    public double? Islemci { get; private set; }
    public double? EkranKarti => _ekran.Kullanim;
    public (long Dolu, long Toplam) Bellek { get; private set; }

    static Dictionary<string, string> Anahtarli(string yol)
    {
        try { return File.ReadLines(yol).Select(s => s.Split(':', 2)).Where(p => p.Length == 2).DistinctBy(p => p[0].Trim()).ToDictionary(p => p[0].Trim(), p => p[1].Trim()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    static long Kb(Dictionary<string, string> d, string ad) => d.TryGetValue(ad, out var s) && long.TryParse(s.Split(' ')[0], out var v) ? v * 1024 : 0;

    public async Task OlcAsync()
    {
        await Task.Run(() =>
        {
            var s = (Oku("/proc/stat") ?? "").Split('\n')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(x => long.TryParse(x, out var v) ? v : 0).ToArray();
            if (s.Length >= 8)
            {
                var (bos, toplam) = (s[3] + s[4], s[..8].Sum());
                if (_onceki.Toplam > 0 && toplam > _onceki.Toplam) Islemci = Math.Clamp(1 - (double)(bos - _onceki.Bos) / (toplam - _onceki.Toplam), 0, 1);
                _onceki = (bos, toplam);
            }
            var m = Anahtarli("/proc/meminfo");
            Bellek = (Kb(m, "MemTotal") - Kb(m, "MemAvailable"), Kb(m, "MemTotal"));
            var (g, c, an) = (0L, 0L, Stopwatch.GetTimestamp());
            foreach (var a in Anahtarli("/proc/net/dev"))
            {
                if (a.Key == "lo" || !Directory.Exists($"/sys/class/net/{a.Key}/device")) continue; // Sanal kartlar aynı trafiği ikinci kez sayar.
                var p = a.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (p.Length > 8) { g += long.Parse(p[0]); c += long.Parse(p[8]); }
            }
            if (_ag.An > 0) { var sn = Stopwatch.GetElapsedTime(_ag.An, an).TotalSeconds; (_gelen, _giden) = (Math.Max(0, g - _ag.Gelen) / sn, Math.Max(0, c - _ag.Giden) / sn); }
            _ag = (g, c, an);
        });
        // Ekran kartı aracı her ölçümde değil, birkaç saniyede bir çalışır.
        if (_ekranAn == 0 || Stopwatch.GetElapsedTime(_ekranAn) > TimeSpan.FromSeconds(3)) { _ekranAn = Stopwatch.GetTimestamp(); _ekran = await EkranOkuAsync(); }
    }

    static async Task<(double?, List<BilgiSatiri>)> EkranOkuAsync()
    {
        // NVIDIA kartı uyuyorsa sorgulamak onu uyandırır ve pili tüketir.
        var nv = Directory.Exists("/proc/driver/nvidia/gpus") ? Directory.GetDirectories("/proc/driver/nvidia/gpus").Select(y => $"/sys/bus/pci/devices/{Path.GetFileName(y)}/power/runtime_status").FirstOrDefault() : null;
        if (nv is not null)
        {
            if (Oku(nv) == "suspended") return (null, [new("Durum", "Uyku modunda (kullanılmıyor)")]);
            var c = await Komut.OkuAsync("nvidia-smi", "--query-gpu=name,utilization.gpu,memory.used,memory.total,temperature.gpu,clocks.gr,power.draw,driver_version", "--format=csv,noheader,nounits");
            if (c?.Split('\n')[0].Split(", ") is { Length: 8 } p && double.TryParse(p[1], CultureInfo.InvariantCulture, out var k))
            {
                var (dolu, toplam) = (Sayi(p[2]) * 1048576, Sayi(p[3]) * 1048576);
                return (k / 100, [new("Model", p[0]), new("Kullanım", $"%{k:0}", k / 100), new("Bellek", $"{Bicim.Boyut(dolu)} / {Bicim.Boyut(toplam)}", toplam > 0 ? dolu / toplam : null), new("Sıcaklık", $"{p[4]} °C"), new("Hız", $"{p[5]} MHz"), new("Güç", $"{Sayi(p[6]).ToString("0.#", Tr)} W"), new("Sürücü", p[7])]);
            }
        }
        foreach (var k in Directory.Exists("/sys/class/drm") ? Directory.GetDirectories("/sys/class/drm", "card?").Order() : Enumerable.Empty<string>())
        {
            var a = k + "/device";
            var ad = await KartAdi(a);
            var satir = new List<BilgiSatiri> { new("Model", ad) };
            var yuzde = OkuSayi(a + "/gpu_busy_percent");
            if (yuzde is { } y) satir.Add(new("Kullanım", $"%{y}", y / 100.0));
            if (OkuSayi(a + "/mem_info_vram_used") is { } d && OkuSayi(a + "/mem_info_vram_total") is > 0 and var t) satir.Add(new("Bellek", $"{Bicim.Boyut(d)} / {Bicim.Boyut(t)}", (double)d / t));
            if (Directory.Exists(a + "/hwmon") && Directory.GetDirectories(a + "/hwmon").Select(h => OkuSayi(h + "/temp1_input")).FirstOrDefault() is { } isi) satir.Add(new("Sıcaklık", $"{isi / 1000} °C"));
            if ((OkuSayi(k + "/gt_cur_freq_mhz") ?? OkuSayi(k + "/gt/gt0/rps_cur_freq_mhz")) is { } hz) satir.Add(new("Hız", $"{hz} MHz"));
            if (File.Exists(a + "/driver/module/version") || Directory.Exists(a + "/driver")) satir.Add(new("Sürücü", Path.GetFileName(new DirectoryInfo(a + "/driver").ResolveLinkTarget(true)?.FullName ?? "") ?? ""));
            return (yuzde / 100.0, satir);
        }
        return (null, []);
    }

    static double Sayi(string s) => double.TryParse(s, CultureInfo.InvariantCulture, out var v) ? v : 0;
    static readonly Dictionary<string, string> KartAdlari = [];

    static async Task<string> KartAdi(string aygit)
    {
        if (KartAdlari.TryGetValue(aygit, out var ad)) return ad;
        var yuva = Path.GetFileName(new DirectoryInfo(aygit).ResolveLinkTarget(true)?.FullName ?? "");
        var c = yuva is { Length: > 0 } ? await Komut.OkuAsync("lspci", "-s", yuva) : null;
        ad = c?.Split(": ", 2) is { Length: 2 } p ? p[1].Trim() : Oku(aygit + "/vendor") switch { "0x8086" => "Intel", "0x1002" => "AMD", "0x10de" => "NVIDIA", _ => "Ekran kartı" };
        return KartAdlari[aygit] = ad;
    }

    static double? IslemciIsi()
    {
        if (!Directory.Exists("/sys/class/hwmon")) return null;
        foreach (var h in Directory.GetDirectories("/sys/class/hwmon"))
            if (Oku(h + "/name") is "coretemp" or "k10temp" or "zenpower" or "cpu_thermal" && OkuSayi(h + "/temp1_input") is { } t) return t / 1000.0;
        return null;
    }

    public Task<List<BilgiSatiri>> AyrintiAsync(SistemBolumu b) => Task.Run<List<BilgiSatiri>>(() =>
    {
        switch (b)
        {
            case SistemBolumu.Islemci:
                var c = Anahtarli("/proc/cpuinfo");
                var l = new List<BilgiSatiri> { new("Model", c.GetValueOrDefault("model name") ?? c.GetValueOrDefault("Model") ?? "Bilinmiyor") };
                if (Islemci is { } i) l.Add(new("Kullanım", $"%{i * 100:0}", i));
                if (IslemciIsi() is { } s) l.Add(new("Sıcaklık", $"{s:0} °C"));
                if (OkuSayi("/sys/devices/system/cpu/cpu0/cpufreq/scaling_cur_freq") is { } f) l.Add(new("Hız", $"{(f / 1e6).ToString("0.00", Tr)} GHz"));
                l.Add(new("Çekirdek", c.TryGetValue("cpu cores", out var ck) ? $"{ck} çekirdek, {Environment.ProcessorCount} iş parçacığı" : $"{Environment.ProcessorCount} iş parçacığı"));
                if (Oku("/proc/loadavg")?.Split(' ') is [var y1, var y5, ..]) l.Add(new("Yük (1 ve 5 dk)", $"{y1} ve {y5}"));
                return l;
            case SistemBolumu.EkranKarti: return _ekran.Satirlar.Count > 0 ? _ekran.Satirlar : [new("Ekran kartı", "Bilgi okunamıyor")];
            case SistemBolumu.Bellek:
                var m = Anahtarli("/proc/meminfo");
                var (dolu, toplam) = Bellek;
                var bl = new List<BilgiSatiri> { new("Kullanım", $"{Bicim.Boyut(dolu)} / {Bicim.Boyut(toplam)}", toplam > 0 ? (double)dolu / toplam : null), new("Boş", Bicim.Boyut(toplam - dolu)), new("Önbellek", Bicim.Boyut(Kb(m, "Cached"))) };
                if (Kb(m, "SwapTotal") is > 0 and var st) bl.Add(new("Takas", $"{Bicim.Boyut(st - Kb(m, "SwapFree"))} / {Bicim.Boyut(st)}", 1 - (double)Kb(m, "SwapFree") / st));
                return bl;
            case SistemBolumu.Disk:
                return [.. DriveInfo.GetDrives().Where(d => d.IsReady && d.TotalSize > 0 && d.DriveFormat is not ("squashfs" or "tmpfs" or "devtmpfs" or "efivarfs" or "overlay" or "fuse.portal" or "iso9660" or "vfat" or "autofs") && !d.Name.StartsWith("/snap") && !d.Name.StartsWith("/var/lib") && !d.Name.StartsWith("/boot") || d.Name == "/")
                    .DistinctBy(d => (d.TotalSize, d.AvailableFreeSpace)).Take(5).Select(d => new BilgiSatiri(d.Name == "/" ? "Sistem" : Path.GetFileName(d.Name.TrimEnd('/')), $"{Bicim.Boyut(d.AvailableFreeSpace)} boş / {Bicim.Boyut(d.TotalSize)}", 1 - (double)d.AvailableFreeSpace / d.TotalSize))];
            case SistemBolumu.Ag:
                var al = new List<BilgiSatiri> { new("İndirme", Bicim.Boyut(_gelen) + "/sn"), new("Yükleme", Bicim.Boyut(_giden) + "/sn") };
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && Directory.Exists($"/sys/class/net/{n.Name}/device")))
                    foreach (var a in n.GetIPProperties().UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)) al.Add(new(n.Name, a.Address.ToString()));
                return al;
            case SistemBolumu.Pil:
                if (Pil() is not { } p) return [];
                var pl = new List<BilgiSatiri> { new("Doluluk", $"%{p.Yuzde}", p.Yuzde / 100.0), new("Durum", Oku(PilKlasoru + "/status") switch { "Charging" => "Şarj oluyor", "Discharging" => "Pilde", "Full" => "Dolu", _ => "Prizde" }) };
                long? D(string e, string q) => OkuSayi($"{PilKlasoru}/{e}") ?? OkuSayi($"{PilKlasoru}/{q}");
                if (D("energy_full", "charge_full") is { } td && D("energy_full_design", "charge_full_design") is > 0 and var tas) pl.Add(new("Sağlık", $"%{Math.Min(100, 100.0 * td / tas):0}"));
                if (OkuSayi(PilKlasoru + "/cycle_count") is > 0 and var dongu) pl.Add(new("Şarj döngüsü", dongu.ToString()));
                return pl;
            default:
                var os = (Oku("/etc/os-release") ?? "").Split('\n').FirstOrDefault(x => x.StartsWith("PRETTY_NAME="))?[12..].Trim('"') ?? "Linux";
                var (uretici, urun) = (Oku("/sys/class/dmi/id/sys_vendor"), Oku("/sys/class/dmi/id/product_name"));
                var acik = TimeSpan.FromSeconds(Sayi((Oku("/proc/uptime") ?? "0").Split(' ')[0]));
                return [new("Bilgisayar", $"{uretici} {urun}".Trim() is { Length: > 0 } u ? u : "Bilinmiyor"), new("Sistem", os), new("Çekirdek", Oku("/proc/sys/kernel/osrelease") ?? ""),
                    new("Masaüstü", $"{Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "Bilinmiyor"} ({(X11Servisi.Wayland ? "Wayland" : "X11")})"),
                    new("Açık kalma süresi", acik.TotalDays >= 1 ? $"{(int)acik.TotalDays} gün {acik.Hours} sa" : acik.TotalHours >= 1 ? $"{acik.Hours} sa {acik.Minutes} dk" : $"{acik.Minutes} dk")];
        }
    });
}
