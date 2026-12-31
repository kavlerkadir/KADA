using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using Kada.Core;
using Microsoft.Win32;

namespace Kada.Services;

/// <summary>Kimlik: Başlat menüsündeki uygulama kimliği, exe yolu ya da steam:// adresi.</summary>
public sealed record SikUygulama(string Ad, string Kimlik, string Baslat, BitmapSource? Simge);

/// <summary>
/// En çok kullanılan uygulamalar. Kada kendi kaydını tutmaz; Windows'un Başlat menüsü için zaten tuttuğu sayaçları okur.
/// </summary>
public static class SikServisi
{
    const string Kayit = @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count";

    /// <summary>Kabuk nesneleri kendi iş parçacığını ister.</summary>
    static Task<T> KabuktaCalistir<T>(Func<T> is_)
    {
        var t = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var i = new Thread(() => { try { t.SetResult(is_()); } catch (Exception e) { t.SetException(e); } }) { IsBackground = true, Name = "Kada kabuk" };
        i.SetApartmentState(ApartmentState.STA);
        i.Start();
        return t.Task;
    }

    public static Task<List<SikUygulama>> OkuAsync(int enCok, IReadOnlyCollection<string> gizli) => KabuktaCalistir(() => Oku(enCok, gizli));

    static List<SikUygulama> Oku(int enCok, IReadOnlyCollection<string> gizli)
    {
        var simdi = DateTime.UtcNow;
        using var k = Registry.CurrentUser.OpenSubKey(Kayit);
        if (k is null) return [];
        var sirali = k.GetValueNames()
            .Select(ad => (Ad: Kullanim.AdCoz(ad), Deger: Kullanim.Coz(k.GetValue(ad) as byte[])))
            .Where(x => x.Deger is not null).Select(x => (x.Ad, Puan: x.Deger!.Value.Puan(simdi)))
            .Where(x => x.Puan >= 1).OrderByDescending(x => x.Puan);
        var menu = BaslatMenusu();
        var liste = new List<SikUygulama>();
        foreach (var (ad, _) in sirali)
        {
            if ((menu.TryGetValue(ad, out var menudeki) ? new SikUygulama(menudeki, ad, @"shell:AppsFolder\" + ad, null) : Dosyadan(ad)) is not { } u) continue;
            if (u.Ad.Equals("KADA", StringComparison.Ordinal) || gizli.Contains(u.Kimlik, StringComparer.OrdinalIgnoreCase)) continue;
            if (liste.Any(x => x.Ad.Equals(u.Ad, StringComparison.CurrentCultureIgnoreCase) || x.Kimlik.Equals(u.Kimlik, StringComparison.OrdinalIgnoreCase))) continue;
            var yol = menudeki is null ? Yol(ad) : null;
            liste.Add(u with { Simge = Simge(u, yol ?? Yol(ad)) });
            if (liste.Count >= enCok) break;
        }
        return liste;
    }

    static readonly HashSet<string> Yazilan = [];

    /// <summary>
    /// Kabuğun verdiği simge genel ya da boşsa uygulamanın kendi exe'sine, Başlat menüsü ve masaüstü kısayollarına,
    /// kaldırma listesine ve Steam'in simge klasörüne bakılır.
    /// </summary>
    static BitmapSource? Simge(SikUygulama u, string? yol)
    {
        try
        {
            var kabuk = u.Baslat.StartsWith("shell:", StringComparison.Ordinal) ? PencereServisi.KabukSimgesi(u.Baslat) : null;
            if (kabuk is not null && (u.Kimlik.Contains('!') || !PencereServisi.GenelSimge(u.Baslat))) return kabuk;
            if (yol is not null && File.Exists(yol) && PencereServisi.KendiSimgesi(yol) is { } kendi) return kendi;
            foreach (var (dosya, sira) in SimgeYerleri(u, yol))
                if (PencereServisi.YerdenSimge(Environment.ExpandEnvironmentVariables(dosya), sira) is { } s) return s;
            if (u.Kimlik.StartsWith("steam:", StringComparison.Ordinal) && SteamResmi(u.Kimlik[6..]) is { } r) return r;
            lock (Yazilan) if (Yazilan.Add(u.Kimlik)) Gunluk.Yaz($"Simge bulunamadı: {u.Ad} ({u.Kimlik})");
            return kabuk ?? (yol is null ? null : PencereServisi.KabukSimgesi(yol) ?? PencereServisi.DosyaSimgesi(yol));
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException or Win32Exception or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            lock (Yazilan) if (Yazilan.Add(u.Kimlik)) Gunluk.Yaz($"Simge okunamadı: {u.Ad} ({u.Kimlik})", e);
            return null;
        }
    }

    static IEnumerable<(string Dosya, int Sira)> SimgeYerleri(SikUygulama u, string? yol)
    {
        var hepsi = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 4 };
        var ust = new EnumerationOptions { IgnoreInaccessible = true };
        foreach (var (klasor, secenek) in new[] { (Environment.SpecialFolder.Programs, hepsi), (Environment.SpecialFolder.CommonPrograms, hepsi), (Environment.SpecialFolder.DesktopDirectory, ust), (Environment.SpecialFolder.CommonDesktopDirectory, ust) })
        {
            var k = Environment.GetFolderPath(klasor);
            if (k.Length == 0 || !Directory.Exists(k)) continue;
            foreach (var d in Directory.EnumerateFiles(k, "*", secenek).Where(d => Path.GetFileNameWithoutExtension(d).Equals(u.Ad, StringComparison.CurrentCultureIgnoreCase)))
                foreach (var y in KisayolSimgesi(d)) yield return y;
        }
        foreach (var kok in new[] { Registry.CurrentUser, Registry.LocalMachine })
            foreach (var alt in new[] { @"Software\Microsoft\Windows\CurrentVersion\Uninstall", @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
            {
                using var liste = kok.OpenSubKey(alt);
                foreach (var ad in liste?.GetSubKeyNames() ?? [])
                {
                    using var k = liste!.OpenSubKey(ad);
                    var klasor = (k?.GetValue("InstallLocation") as string)?.Trim('"').TrimEnd('\\');
                    var bu = ad.Equals("Steam App " + u.Kimlik.Replace("steam:", ""), StringComparison.OrdinalIgnoreCase)
                        || u.Ad.Equals(k?.GetValue("DisplayName") as string, StringComparison.CurrentCultureIgnoreCase)
                        || (yol is not null && klasor is { Length: > 3 } && yol.StartsWith(klasor + "\\", StringComparison.OrdinalIgnoreCase));
                    if (bu && Kullanim.SimgeYeri(k?.GetValue("DisplayIcon") as string) is { } y) yield return y;
                }
            }
    }

    static IEnumerable<(string Dosya, int Sira)> KisayolSimgesi(string dosya)
    {
        if (dosya.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
        {
            var satirlar = File.ReadAllLines(dosya);
            string? Deger(string ad) => satirlar.FirstOrDefault(s => s.StartsWith(ad + "=", StringComparison.OrdinalIgnoreCase))?[(ad.Length + 1)..];
            if (Deger("IconFile") is { Length: > 0 } f) yield return (f, int.TryParse(Deger("IconIndex"), out var n) ? n : 0);
        }
        else if (dosya.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && Type.GetTypeFromProgID("WScript.Shell") is { } tur)
        {
            dynamic kabuk = Activator.CreateInstance(tur)!;
            dynamic k = kabuk.CreateShortcut(dosya);
            if (Kullanim.SimgeYeri((string)k.IconLocation) is { } y) yield return y;
            if ((string)k.TargetPath is { Length: > 0 } hedef) yield return (hedef, 0);
        }
    }

    /// <summary>Steam'in kitaplık listesinde gösterdiği küçük oyun simgesi.</summary>
    static BitmapSource? SteamResmi(string no)
    {
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is not string steam) return null;
        var k = Path.Combine(steam.Replace('/', '\\'), "appcache", "librarycache");
        // Yeni sürümlerde simge, oyunun klasöründe 40 haneli adla durur; diğer resimlerin adı sözcüktür.
        var d = Directory.Exists(Path.Combine(k, no)) ? Directory.EnumerateFiles(Path.Combine(k, no), "*.jpg").FirstOrDefault(x => Path.GetFileNameWithoutExtension(x) is { Length: 40 } a && a.All(char.IsAsciiHexDigit)) : null;
        d ??= Path.Combine(k, no + "_icon.jpg");
        if (!File.Exists(d)) return null;
        var b = new BitmapImage();
        b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.UriSource = new(d); b.EndInit(); b.Freeze();
        return b;
    }

    /// <summary>Başlat menüsündeki uygulamalar: kimlik ve görünen ad.</summary>
    /// <summary>Başlat menüsünde adı verilenlerden biriyle başlayan ilk uygulama; sıra önceliktir.</summary>
    public static Task<SikUygulama?> BulAsync(IReadOnlyList<string> adlar) => KabuktaCalistir(() =>
    {
        var menu = BaslatMenusu();
        return adlar.Select(a => menu.FirstOrDefault(x => x.Value.StartsWith(a, StringComparison.OrdinalIgnoreCase))).Where(x => x.Key is not null)
            .Select(x => new SikUygulama(x.Value, x.Key, @"shell:AppsFolder\" + x.Key, null)).FirstOrDefault();
    });

    static Dictionary<string, string> BaslatMenusu()
    {
        var sonuc = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (Type.GetTypeFromProgID("Shell.Application") is not { } tur) return sonuc;
            dynamic kabuk = Activator.CreateInstance(tur)!;
            dynamic? klasor = kabuk.NameSpace("shell:AppsFolder");
            if (klasor is null) return sonuc;
            foreach (dynamic o in klasor.Items()) sonuc[(string)o.Path] = (string)o.Name;
        }
        catch (Exception e) when (e is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or NotImplementedException) { Gunluk.Yaz("Başlat menüsü okunamadı", e); }
        return sonuc;
    }

    /// <summary>Başlat menüsünde olmayanlar; çoğu oyundur.</summary>
    static SikUygulama? Dosyadan(string ad)
    {
        if (!Kullanim.Listelenir(ad) || Yol(ad) is not { } yol || !File.Exists(yol)) return null;
        if (yol.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) return null;
        // Steam oyunu exe'den değil Steam üzerinden açılır; yoksa oyun kapanıp Steam'i arar.
        if (Kullanim.SteamOyunu(yol) is { } s && Steam(s.Kitaplik, s.Klasor) is { } oyun)
            return new(oyun.Ad, "steam:" + oyun.No, "steam://rungameid/" + oyun.No, null);
        var bilgi = FileVersionInfo.GetVersionInfo(yol);
        var gorunen = new[] { bilgi.FileDescription, bilgi.ProductName, Path.GetFileNameWithoutExtension(yol) }.First(x => !string.IsNullOrWhiteSpace(x))!.Trim();
        return new(gorunen, yol, yol, null);
    }

    static (string No, string Ad)? Steam(string kitaplik, string klasor)
    {
        try
        {
            foreach (var d in Directory.EnumerateFiles(kitaplik, "appmanifest_*.acf"))
            {
                var m = File.ReadAllText(d);
                if (!klasor.Equals(Kullanim.SteamDegeri(m, "installdir"), StringComparison.OrdinalIgnoreCase)) continue;
                if (Kullanim.SteamDegeri(m, "appid") is { Length: > 0 } no && no.All(char.IsAsciiDigit)) return (no, Kullanim.SteamDegeri(m, "name") ?? klasor);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>"{klasör kimliği}\Uygulama\a.exe" biçimini gerçek yola çevirir.</summary>
    static string? Yol(string ad)
    {
        if (!ad.StartsWith('{')) return Path.IsPathFullyQualified(ad) ? ad : null;
        var son = ad.IndexOf('}');
        if (son < 0 || !Guid.TryParse(ad[..(son + 1)], out var g) || SHGetKnownFolderPath(ref g, 0, 0, out var p) != 0) return null;
        try { return Marshal.PtrToStringUni(p) + ad[(son + 1)..]; } finally { Marshal.FreeCoTaskMem(p); }
    }

    public static bool Ac(SikUygulama u)
    {
        try
        {
            var b = u.Baslat.StartsWith("shell:", StringComparison.Ordinal)
                ? new ProcessStartInfo("explorer.exe") { ArgumentList = { u.Baslat } }
                : new ProcessStartInfo(u.Baslat) { UseShellExecute = true, WorkingDirectory = Path.IsPathFullyQualified(u.Baslat) ? Path.GetDirectoryName(u.Baslat) : "" };
            Process.Start(b)?.Dispose();
            return true;
        }
        catch (Win32Exception e) { Gunluk.Yaz($"Uygulama açılamadı: {u.Ad}", e); return e.NativeErrorCode == 1223; } // 1223: kullanıcı izin penceresini kapattı.
    }

    [DllImport("shell32")] static extern int SHGetKnownFolderPath(ref Guid g, uint b, IntPtr h, out IntPtr yol);
}
