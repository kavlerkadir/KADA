using System.Buffers.Binary;

namespace Kada.Core;

/// <summary>Windows'un Başlat menüsü için tuttuğu uygulama kullanım kaydı (UserAssist).</summary>
public readonly record struct Kullanim(int Acilis, TimeSpan Odak, DateTime? Son)
{
    /// <summary>Kayıt adları ROT13 ile yazılır.</summary>
    public static string AdCoz(string ad) => string.Create(ad.Length, ad, (s, k) =>
    {
        for (var i = 0; i < k.Length; i++)
            s[i] = k[i] switch { >= 'a' and <= 'z' => (char)('a' + (k[i] - 'a' + 13) % 26), >= 'A' and <= 'Z' => (char)('A' + (k[i] - 'A' + 13) % 26), var c => c };
    });

    public static Kullanim? Coz(byte[]? v)
    {
        if (v is not { Length: 72 }) return null;
        var son = BinaryPrimitives.ReadInt64LittleEndian(v.AsSpan(60));
        return new(Math.Max(0, BinaryPrimitives.ReadInt32LittleEndian(v.AsSpan(4))),
            TimeSpan.FromMilliseconds(BinaryPrimitives.ReadUInt32LittleEndian(v.AsSpan(12))),
            son > 0 && son < DateTime.MaxValue.ToFileTimeUtc() ? DateTime.FromFileTimeUtc(son) : null);
    }

    /// <summary>Başında geçirilen süre ve açılış sayısı; uzun süredir açılmayan uygulama geriye düşer.</summary>
    public double Puan(DateTime utc)
    {
        var gun = Son is { } s ? Math.Max(0, (utc - s).TotalDays) : 30;
        return (Odak.TotalMinutes + 3.0 * Acilis) * Math.Pow(0.5, gun / 30);
    }

    static readonly string[] Yardimcilar = ["unins", "setup", "install", "kurulum", "kaldir", "update", "crash", "redist", "vcredist", "easyanticheat", "beservice"];

    /// <summary>Kurulum, kaldırma ve güncelleme programları listeye alınmaz.</summary>
    public static bool Listelenir(string yol)
    {
        var ad = yol[(yol.LastIndexOfAny(['\\', '/']) + 1)..];
        return ad.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !Yardimcilar.Any(y => ad.Contains(y, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Steam oyununun kurulu olduğu klasörden (…\steamapps\common\Oyun\…) kitaplık ve oyun klasörünü ayırır.</summary>
    public static (string Kitaplik, string Klasor)? SteamOyunu(string yol)
    {
        const string ara = @"\steamapps\common\";
        var i = yol.IndexOf(ara, StringComparison.OrdinalIgnoreCase);
        if (i < 0) return null;
        var kalan = yol[(i + ara.Length)..];
        var son = kalan.IndexOf('\\');
        return son <= 0 ? null : (yol[..(i + 10)], kalan[..son]);
    }

    /// <summary>Windows'un <c>"C:\Uygulama\a.exe",-101</c> biçimindeki simge yerini ayırır.</summary>
    public static (string Dosya, int Sira)? SimgeYeri(string? yer)
    {
        if (string.IsNullOrWhiteSpace(yer)) return null;
        yer = yer.Trim();
        var sira = 0;
        var i = yer.LastIndexOf(',');
        if (i >= 0 && int.TryParse(yer.AsSpan(i + 1), out var n)) (yer, sira) = (yer[..i], n);
        yer = yer.Trim().Trim('"');
        return yer.Length == 0 ? null : (yer, sira);
    }

    /// <summary>Steam'in appmanifest dosyasından tek satırlık bir değeri okur.</summary>
    public static string? SteamDegeri(string metin, string ad)
    {
        var m = System.Text.RegularExpressions.Regex.Match(metin, $"^\\s*\"{ad}\"\\s+\"([^\"]*)\"", System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }
}
