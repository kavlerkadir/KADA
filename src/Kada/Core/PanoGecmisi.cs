namespace Kada.Core;

public enum PanoTuru { Metin, Resim, Dosya }

/// <summary>Anahtar, aynı içeriğin ikinci kez listeye girmesini önler. Icerik türe göre string, resim ya da string[] olur.</summary>
public sealed record PanoOgesi(PanoTuru Tur, string Anahtar, string Ozet, object Icerik, object? Kucuk = null);

/// <summary>Son kopyalananlar. Bellekte durur; yalnızca sürüklenen resim geçici dosyaya yazılır.</summary>
public sealed class PanoGecmisi
{
    /// <summary>Resimler bellekte çok yer kapladığı için daha azı tutulur.</summary>
    public const int EnCok = 20, EnCokResim = 5, EnUzunMetin = 200_000;
    readonly List<PanoOgesi> _liste = [];

    public IReadOnlyList<PanoOgesi> Ogeler => _liste;

    public void Ekle(PanoOgesi o)
    {
        _liste.RemoveAll(x => x.Anahtar == o.Anahtar);
        _liste.Insert(0, o);
        if (_liste.Count(x => x.Tur == PanoTuru.Resim) > EnCokResim) _liste.RemoveAt(_liste.FindLastIndex(x => x.Tur == PanoTuru.Resim));
        if (_liste.Count > EnCok) _liste.RemoveAt(EnCok);
    }

    public void Temizle() => _liste.Clear();

    public static PanoOgesi? Metin(string? m) => string.IsNullOrWhiteSpace(m) || m.Length > EnUzunMetin ? null
        : new(PanoTuru.Metin, "m:" + m, string.Join(' ', m[..Math.Min(m.Length, 400)].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), m);

    public static bool ResimDosyasi(string yol) =>
        Path.GetExtension(yol).ToLowerInvariant() is ".jpg" or ".jpeg" or ".jfif" or ".png" or ".bmp" or ".gif" or ".webp" or ".tif" or ".tiff" or ".heic";

    public static PanoOgesi? Dosyalar(string[]? d) => d is not { Length: > 0 } ? null
        : new(PanoTuru.Dosya, "d:" + string.Join('|', d), Path.GetFileName(d[0].TrimEnd('\\')) is { Length: > 0 } ad ? d.Length == 1 ? ad : $"{ad} ve {d.Length - 1} dosya daha" : d[0], d);
}
