using System.ComponentModel;
using System.Diagnostics;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Security;
using Kada.Core;
using Microsoft.Win32;

namespace Kada.Services;

/// <summary>Boyut null ise ölçülemedi. Yerler, "Göster" düğmesinin açabileceği klasörlerdir.</summary>
public sealed record GereksizSatiri(string Ad, string Aciklama, long? Boyut, bool Guvenli, string? Yer);
public sealed record AcilisSatiri(string Ad, string Sirket, bool Acik, bool HerkesIcin, AcilisOneri Oneri, string Neden, string? Dosya);
public sealed record KlasorSatiri(string Yol, string Ad, KlasorTuru Tur, long Boyut);
public sealed record DosyaSatiri(string Yol, long Boyut, DateTime Tarih);
public sealed record DiskSonucu(IReadOnlyList<KlasorSatiri> Klasorler, IReadOnlyList<DosyaSatiri> Dosyalar, IReadOnlyList<DosyaSatiri> Indirilenler, int IndirilenSayisi, long IndirilenBoyutu, int Okunamayan);
public sealed record BakimSonucu(IReadOnlyList<GereksizSatiri> Gereksiz, IReadOnlyList<AcilisSatiri> Acilis, DiskSonucu Disk);

/// <summary>
/// Bakım taraması. Yalnızca okur: silen, taşıyan ya da ayar yazan hiçbir çağrı yoktur. Bağlantı klasörlerine girmez,
/// buluttaki dosyaları indirmez, süreçlere dokunmaz.
/// </summary>
public static class BakimServisi
{
    static readonly EnumerationOptions Hepsi = new() { AttributesToSkip = 0, IgnoreInaccessible = false, ReturnSpecialDirectories = false };
    /// <summary>Buluttaki (indirilmemiş) dosya: yer kaplamaz, açılırsa iner.</summary>
    const FileAttributes Bulutta = FileAttributes.Offline | (FileAttributes)0x400000 | (FileAttributes)0x40000;
    static readonly string[] OyunSurecleri = ["cs2", "csgo", "VALORANT-Win64-Shipping", "League of Legends", "FortniteClient-Win64-Shipping", "r5apex", "r5apex_dx12", "RainbowSix", "PUBG", "TslGame", "GTA5", "RocketLeague", "Overwatch", "dota2", "RustClient", "EscapeFromTarkov"];

    readonly record struct Oge(string Ad, bool Klasor, long Boyut, DateTime Olusma, DateTime Degisme, FileAttributes Nitelik);

    static string Ozel(Environment.SpecialFolder k) => Environment.GetFolderPath(k);
    static string Yerel => Ozel(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>Yalnızca süreç adlarına bakılır; oyunun sürecine erişim istenmez.</summary>
    public static bool OyunAcik()
    {
        var var_ = false;
        foreach (var p in Process.GetProcesses())
            using (p) var_ |= OyunSurecleri.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase);
        return var_;
    }

    public static Task<BakimSonucu> TaraAsync(IProgress<string> durum, CancellationToken iptal)
    {
        var t = new TaskCompletionSource<BakimSonucu>(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(() =>
        {
            try
            {
                durum.Report("Gereksiz dosyalara bakılıyor…");
                var gereksiz = Gereksiz(iptal);
                durum.Report("Açılış programlarına bakılıyor…");
                var acilis = Acilis();
                t.SetResult(new(gereksiz, acilis, Disk(durum, iptal)));
            }
            catch (OperationCanceledException) { t.SetCanceled(iptal); }
            catch (Exception e) { t.SetException(e); }
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "KADA bakım" }.Start();
        return t.Task;
    }

    /// <summary>Klasörün içi; okunamazsa null.</summary>
    static List<Oge>? Oku(string yol)
    {
        try
        {
            return [.. new FileSystemEnumerable<Oge>(yol, (ref FileSystemEntry e) =>
                new(e.FileName.ToString(), e.IsDirectory, e.IsDirectory ? 0 : e.Length, e.CreationTimeUtc.UtcDateTime, e.LastWriteTimeUtc.UtcDateTime, e.Attributes), Hepsi)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or ArgumentException) { return null; }
    }

    static bool Girilir(Oge o) => o.Klasor && (o.Nitelik & FileAttributes.ReparsePoint) == 0;

    /// <summary>Klasörün toplamı. Hiçbir şey okunamazsa null.</summary>
    static long? Topla(string kok, CancellationToken iptal, Func<Oge, bool>? sec = null)
    {
        long toplam = 0;
        var okundu = false;
        var yigin = new Stack<string>([kok]);
        while (yigin.TryPop(out var y))
        {
            iptal.ThrowIfCancellationRequested();
            if (Oku(y) is not { } ogeler) continue;
            okundu = true;
            foreach (var o in ogeler)
                if (Girilir(o)) yigin.Push(Path.Join(y, o.Ad));
                else if (!o.Klasor && (o.Nitelik & Bulutta) == 0 && (sec is null || sec(o))) toplam += o.Boyut;
        }
        return okundu ? toplam : null;
    }

    // ---- Gereksiz dosyalar ----

    static List<GereksizSatiri> Gereksiz(CancellationToken iptal)
    {
        var simdi = DateTime.UtcNow;
        var liste = new List<GereksizSatiri>();
        void Ekle(string ad, string aciklama, bool guvenli, IEnumerable<string> yerler, Func<Oge, bool>? sec = null)
        {
            var var_ = yerler.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (var_.Count == 0) return;
            var boy = var_.Select(y => (Yer: y, Boyut: Topla(y, iptal, sec))).ToList();
            var toplam = boy.Any(b => b.Boyut.HasValue) ? boy.Sum(b => b.Boyut ?? 0) : (long?)null;
            if (toplam == 0) return;
            liste.Add(new(ad, aciklama, toplam, guvenli, boy.MaxBy(b => b.Boyut ?? 0).Yer));
        }

        Ekle("Eski geçici dosyalar", "Programların bıraktığı, 7 günden eski dosyalar", true, [Path.GetTempPath()], o => Bakim.Eski(o.Olusma, o.Degisme, simdi, Bakim.GeciciYasi));
        foreach (var (ad, yerler) in TarayiciOnbellekleri()) Ekle(ad + " önbelleği", "Site resimleri ve dosyaları. Şifreler ve oturumlar bunun içinde değil", true, yerler);
        var ortak = Ozel(Environment.SpecialFolder.CommonApplicationData);
        Ekle("Çökme raporları", "Kapanan programların hata kayıtları", true, [Path.Join(Yerel, "CrashDumps"), .. new[] { Yerel, ortak }.SelectMany(k => new[] { "ReportArchive", "ReportQueue" }.Select(a => Path.Join(k, @"Microsoft\Windows\WER", a)))]);
        if (CopKutusu() is > 0 and var cop) liste.Add(new("Geri dönüşüm kutusu", "Sildiğin dosyalar. Boşaltılırsa geri gelmez", cop, false, "shell:RecycleBinFolder"));
        var kullanici = Ozel(Environment.SpecialFolder.UserProfile);
        Ekle("Oyunların ekran kartı önbelleği", "Silinirse oyunlar yeniden hazırlar, ilk açılışta takılabilir", false,
            [Path.Join(Yerel, "D3DSCache"), Path.Join(Yerel, @"NVIDIA\DXCache"), Path.Join(Yerel, @"NVIDIA\GLCache"), Path.Join(kullanici, @"AppData\LocalLow\NVIDIA\PerDriverVersion\DXCache"), Path.Join(Yerel, @"AMD\DxCache"), Path.Join(kullanici, @"AppData\LocalLow\Intel\ShaderCache")]);
        var windows = Ozel(Environment.SpecialFolder.Windows);
        var eski = Path.Join(Path.GetPathRoot(windows), "Windows.old");
        Ekle("Windows güncelleme artıkları", "Windows'un kendi temizlik sayfasından silinir", false, [Path.Join(windows, @"SoftwareDistribution\Download")]);
        if (Directory.Exists(eski)) liste.Add(new("Eski Windows sürümü", "Silinirse önceki sürüme dönülemez. Windows'un kendi sayfasından silinir", null, false, "ms-settings:storagesense"));
        return liste;
    }

    static IEnumerable<(string Ad, IEnumerable<string> Yerler)> TarayiciOnbellekleri()
    {
        string[] alt = ["Cache", "Code Cache", "GPUCache"];
        foreach (var (ad, kok) in new[] { ("Chrome", @"Google\Chrome\User Data"), ("Edge", @"Microsoft\Edge\User Data"), ("Brave", @"BraveSoftware\Brave-Browser\User Data"), ("Opera", @"Opera Software\Opera Stable"), ("Opera GX", @"Opera Software\Opera GX Stable") })
        {
            var k = Path.Join(Yerel, kok);
            if (Directory.Exists(k)) yield return (ad, AltKlasorler(k).Where(p => Path.GetFileName(p) is "Default" || Path.GetFileName(p).StartsWith("Profile ", StringComparison.Ordinal)).Prepend(k).SelectMany(p => alt.Select(a => Path.Join(p, a))));
        }
        var f = Path.Join(Yerel, @"Mozilla\Firefox\Profiles");
        if (Directory.Exists(f)) yield return ("Firefox", AltKlasorler(f).Select(p => Path.Join(p, "cache2")));
    }

    static IEnumerable<string> AltKlasorler(string k) => (Oku(k) ?? []).Where(Girilir).Select(o => Path.Join(k, o.Ad));

    static long? CopKutusu()
    {
        var b = new CopBilgisi { Boy = Marshal.SizeOf<CopBilgisi>() };
        return SHQueryRecycleBinW(null, ref b) == 0 ? b.Boyut : null;
    }

    // ---- Açılış programları ----

    const string RunAnahtari = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string OnayAnahtari = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    static List<AcilisSatiri> Acilis()
    {
        var liste = new List<AcilisSatiri>();
        void Kaynak(string ad, Action oku)
        {
            try { oku(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { Gunluk.Yaz("Bakım, açılış: " + ad, e); }
        }
        Kaynak("HKCU", () => Kayittan(liste, RegistryHive.CurrentUser, RegistryView.Registry64, "Run"));
        Kaynak("HKLM", () => Kayittan(liste, RegistryHive.LocalMachine, RegistryView.Registry64, "Run"));
        Kaynak("HKLM32", () => Kayittan(liste, RegistryHive.LocalMachine, RegistryView.Registry32, "Run32"));
        Kaynak("klasör", () => Klasorden(liste, Environment.SpecialFolder.Startup, Registry.CurrentUser, false));
        Kaynak("ortak klasör", () => Klasorden(liste, Environment.SpecialFolder.CommonStartup, Registry.LocalMachine, true));
        Kaynak("mağaza", () => Magazadan(liste));
        return [.. liste.OrderByDescending(a => a.Acik).ThenBy(a => a.Oneri).ThenBy(a => a.Ad, StringComparer.CurrentCultureIgnoreCase)];
    }

    static void Kayittan(List<AcilisSatiri> liste, RegistryHive kovan, RegistryView gorunum, string onayAdi)
    {
        using var kok = RegistryKey.OpenBaseKey(kovan, gorunum);
        using var k = kok.OpenSubKey(RunAnahtari);
        // Onay kaydı 32 bit programlar için de 64 bit görünümde durur.
        using var kok64 = RegistryKey.OpenBaseKey(kovan, RegistryView.Registry64);
        using var onay = kok64.OpenSubKey(OnayAnahtari + onayAdi);
        foreach (var ad in k?.GetValueNames() ?? [])
            if (k!.GetValue(ad) is string { Length: > 0 } komut)
                liste.Add(Satir(ad, Environment.ExpandEnvironmentVariables(komut), Bakim.AcilisAcik(onay?.GetValue(ad) as byte[]), kovan == RegistryHive.LocalMachine));
    }

    static void Klasorden(List<AcilisSatiri> liste, Environment.SpecialFolder klasor, RegistryKey kok, bool herkes)
    {
        var yol = Ozel(klasor);
        if (yol.Length == 0 || !Directory.Exists(yol)) return;
        using var onay = kok.OpenSubKey(OnayAnahtari + "StartupFolder");
        foreach (var d in Directory.EnumerateFiles(yol))
        {
            var ad = Path.GetFileName(d);
            if (ad.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            liste.Add(Satir(Path.GetFileNameWithoutExtension(d), Hedef(d) is { Length: > 0 } h ? $"\"{h}\"" : $"\"{d}\"", Bakim.AcilisAcik(onay?.GetValue(ad) as byte[]), herkes));
        }
    }

    static string? Hedef(string dosya)
    {
        if (!dosya.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || Type.GetTypeFromProgID("WScript.Shell") is not { } tur) return null;
        try { dynamic kabuk = Activator.CreateInstance(tur)!; return (string)kabuk.CreateShortcut(dosya).TargetPath; }
        catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return null; }
    }

    static void Magazadan(List<AcilisSatiri> liste)
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData");
        foreach (var paket in k?.GetSubKeyNames() ?? [])
        {
            using var p = k!.OpenSubKey(paket);
            foreach (var gorev in p?.GetSubKeyNames() ?? [])
            {
                using var g = p!.OpenSubKey(gorev);
                if (g?.GetValue("State") is not int durum || g.GetValue("UserEnabledStartupOnce") is null && durum is not (1 or 2 or 4)) continue;
                var ad = paket.Split('_')[0]; // Yayinci.UygulamaAdi
                var nokta = ad.IndexOf('.');
                var (oneri, neden) = Bakim.AcilisOnerisi(ad, gorev);
                liste.Add(new(nokta > 0 ? ad[(nokta + 1)..] : ad, "Mağaza uygulaması", Bakim.MagazaAcik(durum), false, oneri, neden, null));
            }
        }
    }

    static AcilisSatiri Satir(string ad, string komut, bool acik, bool herkes)
    {
        var yol = Bakim.KomutYolu(komut);
        var (oneri, neden) = Bakim.AcilisOnerisi(ad, komut);
        var sirket = "";
        try
        {
            if (!Path.IsPathFullyQualified(yol)) { } // rundll32 gibi: yol bilinmiyor, dosya hakkında bir şey söylenmez.
            else if (!File.Exists(yol)) { if (oneri != AcilisOneri.Kilitli) (oneri, neden) = (AcilisOneri.Kapatabilirsin, "Programın dosyası artık yok"); }
            else
            {
                var b = FileVersionInfo.GetVersionInfo(yol);
                sirket = b.CompanyName?.Trim() ?? "";
                if (b.FileDescription?.Trim() is { Length: > 0 and <= 48 } a && oneri == AcilisOneri.Bilinmiyor) ad = a;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return new(ad, sirket, acik, herkes, oneri, neden, Path.IsPathFullyQualified(yol) && File.Exists(yol) ? yol : null);
    }

    // ---- Diski dolduranlar ----

    static DiskSonucu Disk(IProgress<string> durum, CancellationToken iptal)
    {
        var simdi = DateTime.UtcNow;
        var toplamlar = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var dosyalar = new List<DosyaSatiri>();
        var eskiler = new List<DosyaSatiri>();
        var indirilen = Indirilenler().TrimEnd('\\');
        int sayi = 0, okunamayan = 0;
        long sonHaber = 0;
        foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            // Her klasör, ait olduğu satırla (birim) birlikte taşınır; kapsayıcıların altında yeni satır başlar.
            var kok = d.Name.TrimEnd('\\');
            var yigin = new Stack<(string Yol, string Birim, bool Bolunur)>([(kok, kok, true)]);
            while (yigin.TryPop(out var y))
            {
                iptal.ThrowIfCancellationRequested();
                if (Environment.TickCount64 - sonHaber > 250) { sonHaber = Environment.TickCount64; durum.Report($"{kok} diski taranıyor, {sayi.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"))} dosya…"); }
                if (Oku(y.Yol.Length == 2 ? y.Yol + "\\" : y.Yol) is not { } ogeler) { okunamayan++; continue; }
                var tur = KlasorHaritasi.Tur(y.Birim);
                long buradaki = 0;
                foreach (var o in ogeler)
                {
                    var yol = Path.Join(y.Yol + "\\", o.Ad);
                    if (o.Klasor)
                    {
                        if (!Girilir(o) || KlasorHaritasi.Atla(y.Yol, o.Ad)) continue;
                        yigin.Push(y.Bolunur ? (yol, yol, KlasorHaritasi.Kapsayici(yol)) : (yol, y.Birim, false));
                        continue;
                    }
                    sayi++;
                    if ((o.Nitelik & Bulutta) != 0) continue;
                    buradaki += o.Boyut;
                    var indirilende = yol.StartsWith(indirilen + "\\", StringComparison.OrdinalIgnoreCase);
                    if (indirilende && Bakim.Eski(o.Olusma, o.Degisme, simdi, Bakim.IndirilenYasi)) eskiler.Add(new(yol, o.Boyut, o.Degisme.ToLocalTime()));
                    // Oyun ve program dosyaları tek tek önerilmez; pagefile gibi sistem dosyaları da listelenmez.
                    if (o.Boyut >= Bakim.BuyukDosya && tur == KlasorTuru.Klasor && (o.Nitelik & FileAttributes.System) == 0) dosyalar.Add(new(yol, o.Boyut, o.Degisme.ToLocalTime()));
                }
                // Kök ve kapsayıcılardaki başıboş dosyalar klasör satırı olmaz, büyükleri dosya listesinde görünür.
                if (!y.Bolunur) toplamlar[y.Birim] = toplamlar.GetValueOrDefault(y.Birim) + buradaki;
            }
        }
        var klasorler = toplamlar.Where(t => t.Value >= Bakim.BuyukKlasor).OrderByDescending(t => t.Value).Take(40)
            .Select(t => new KlasorSatiri(t.Key, Path.GetFileName(t.Key), KlasorHaritasi.Tur(t.Key), t.Value)).ToList();
        Gunluk.Yaz($"Bakım taraması: {sayi} dosya, {okunamayan} klasör okunamadı, {klasorler.Count} büyük klasör, {dosyalar.Count} büyük dosya");
        return new(klasorler, [.. dosyalar.OrderByDescending(x => x.Boyut).Take(50)], [.. eskiler.OrderByDescending(x => x.Boyut).Take(30)], eskiler.Count, eskiler.Sum(x => x.Boyut), okunamayan);
    }

    static string Indirilenler()
    {
        var g = new Guid("374DE290-123F-4565-9164-39C4925E467B");
        if (SHGetKnownFolderPath(ref g, 0, 0, out var p) != 0) return Path.Join(Ozel(Environment.SpecialFolder.UserProfile), "Downloads");
        try { return Marshal.PtrToStringUni(p)!; } finally { Marshal.FreeCoTaskMem(p); }
    }

    /// <summary>Dosyayı ya da klasörü Dosya Gezgini'nde gösterir; dosyayı çalıştırmaz.</summary>
    public static void Goster(string yer)
    {
        try
        {
            var windows = Path.Join(Ozel(Environment.SpecialFolder.Windows), "explorer.exe");
            if (yer.StartsWith("ms-settings:", StringComparison.Ordinal)) Process.Start(new ProcessStartInfo(yer) { UseShellExecute = true })?.Dispose();
            else if (yer.StartsWith("shell:", StringComparison.Ordinal) || Directory.Exists(yer)) Process.Start(new ProcessStartInfo(windows, $"\"{yer}\""))?.Dispose();
            else Process.Start(new ProcessStartInfo(windows, $"/select,\"{yer}\""))?.Dispose();
        }
        catch (Win32Exception e) { Gunluk.Yaz("Bakım, gösterilemedi", e); }
    }

    [StructLayout(LayoutKind.Sequential)] struct CopBilgisi { public int Boy; public long Boyut, Sayi; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBinW(string? kok, ref CopBilgisi b);
    [DllImport("shell32")] static extern int SHGetKnownFolderPath(ref Guid g, uint b, IntPtr h, out IntPtr yol);
}
