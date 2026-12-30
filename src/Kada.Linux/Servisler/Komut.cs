using System.ComponentModel;
using System.Diagnostics;

namespace Kada.Linux;

public static class Komut
{
    public static bool Var(string ad) => Bul(ad) is not null;
    public static string? Bul(string ad) => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':').Where(k => k.Length > 0).Select(k => Path.Combine(k, ad)).FirstOrDefault(File.Exists);

    static ProcessStartInfo Bilgi(string ad, string[] a)
    {
        var b = new ProcessStartInfo(ad) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var x in a) b.ArgumentList.Add(x);
        b.Environment["LC_ALL"] = "C.UTF-8";
        return b;
    }

    /// <summary>Kısa süren bir komutun çıktısı; komut yoksa, hata verirse ya da takılırsa null.</summary>
    public static async Task<string?> OkuAsync(string ad, params string[] a)
    {
        try
        {
            using var p = Process.Start(Bilgi(ad, a));
            if (p is null) return null;
            _ = p.StandardError.ReadToEndAsync();
            using var sure = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                var cikti = await p.StandardOutput.ReadToEndAsync(sure.Token);
                await p.WaitForExitAsync(sure.Token);
                return p.ExitCode == 0 ? cikti : null;
            }
            catch (OperationCanceledException) { p.Kill(); return null; }
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException) { return null; }
    }

    /// <summary>Sürekli yazan bir komutu satır satır dinler; KADA kapanınca o da kapanır.</summary>
    public static Process? Dinle(Action<string> satir, string ad, params string[] a)
    {
        try
        {
            var p = Process.Start(Bilgi(ad, a));
            if (p is null) return null;
            p.OutputDataReceived += (_, e) => { if (e.Data is { } s) satir(s); };
            p.ErrorDataReceived += (_, _) => { };
            p.BeginOutputReadLine(); p.BeginErrorReadLine();
            return p;
        }
        catch (Win32Exception) { return null; }
    }

    /// <summary>Başka bir programı Kada'dan bağımsız başlatır; çıktısı Kada'nın penceresine karışmaz.</summary>
    public static bool Baslat(string ad, params string[] a)
    {
        try
        {
            var b = new ProcessStartInfo("setsid") { UseShellExecute = false };
            foreach (var x in (string[])["-f", ad, .. a]) b.ArgumentList.Add(x);
            using var p = Process.Start(b);
            return p is not null;
        }
        catch (Win32Exception e) { Gunluk.Yaz($"Başlatılamadı: {ad} {e.NativeErrorCode}"); return false; }
    }

    public static bool Ac(string adresYaDaYol) => Baslat("xdg-open", adresYaDaYol);
}
