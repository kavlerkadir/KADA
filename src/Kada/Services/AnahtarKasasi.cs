using System.Security.Cryptography;
using System.Text;

namespace Kada.Services;

/// <summary>API anahtarlarını Windows'un kullanıcıya özel şifrelemesiyle (DPAPI) saklar; dosya başka hesapta ya da bilgisayarda açılmaz.</summary>
public static class AnahtarKasasi
{
    static readonly Dictionary<string, string?> Bellek = [];
    static string Dosya(string s) => Path.Combine(Gunluk.Klasor, s.ToLowerInvariant() + ".anahtar");
    public const string Spotify = "Spotify";

    public static string? Oku(Saglayici s) => Oku(s.ToString());
    public static void Yaz(Saglayici s, string? anahtar) => Yaz(s.ToString(), anahtar);

    public static string? Oku(string s)
    {
        if (Bellek.TryGetValue(s, out var a)) return a;
        try { if (File.Exists(Dosya(s))) a = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Dosya(s)), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is CryptographicException or IOException or UnauthorizedAccessException) { Gunluk.Yaz($"{s} anahtarı okunamadı", e); }
        return Bellek[s] = a;
    }

    public static void Yaz(string s, string? anahtar)
    {
        var a = Bellek[s] = string.IsNullOrWhiteSpace(anahtar) ? null : anahtar.Trim();
        if (a is null) { File.Delete(Dosya(s)); return; }
        Directory.CreateDirectory(Gunluk.Klasor);
        File.WriteAllBytes(Dosya(s), ProtectedData.Protect(Encoding.UTF8.GetBytes(a), null, DataProtectionScope.CurrentUser));
    }
}
