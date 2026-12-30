using System.Text;

namespace Kada.Core;

public enum YzHata { Yok, Anahtar, Limit, Hesap, Ret, Diger }

public sealed record Kaynak(string Baslik, string Adres);

/// <summary>Yapay zekâdan parça parça gelen cevap.</summary>
public sealed class Cevap
{
    readonly StringBuilder _yazi = new();
    readonly List<Kaynak> _kaynaklar = [];

    public string Yazi => _yazi.ToString().Replace("**", "").Trim();
    /// <summary>Web araması yapıldıysa cevabın dayandığı sayfalar; cevabın altında bağlantı olarak gösterilir.</summary>
    public IReadOnlyList<Kaynak> Kaynaklar => _kaynaklar;
    public bool Bitti { get; private set; }
    public bool Araniyor { get; private set; }
    public YzHata Hata { get; private set; }
    /// <summary>Yalnızca günlüğe yazılır.</summary>
    public string Aciklama { get; private set; } = "";

    public void YeniParca() { Araniyor = false; if (_yazi.Length > 0) _yazi.Append("\n\n"); }
    public void Ekle(string yazi) { Araniyor = false; _yazi.Append(yazi); }
    public void Ara() => Araniyor = true;
    public void KaynakEkle(string? baslik, string? adres)
    {
        if (!Uri.TryCreate(adres, UriKind.Absolute, out var u) || u.Scheme is not ("https" or "http") || _kaynaklar.Any(k => k.Adres == u.AbsoluteUri)) return;
        _kaynaklar.Add(new(string.IsNullOrWhiteSpace(baslik) ? u.Host : baslik.Trim(), u.AbsoluteUri));
    }
    public void Bitir() => (Bitti, Araniyor) = (true, false);
    public void HataVer(YzHata hata, string aciklama) => (Bitti, Araniyor, Hata, Aciklama) = (true, false, hata, aciklama);
}
