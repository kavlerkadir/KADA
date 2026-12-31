using Kada.Core;

namespace Kada.Services;

/// <summary>
/// Kendi sırasına dışarıdan şarkı eklenemeyen oynatıcılar için KADA'nın tuttuğu sıra (Deezer, Apple Music, tarayıcıdaki YouTube Music).
/// Çalan şarkının bittiğini medya bilgisinden anlar; sonrakini açmak çağırana kalır.
/// </summary>
public sealed class SarkiSirasi
{
    public const int EnFazlaGoster = 5, EnFazla = 100;
    readonly List<SarkiSonucu> _liste = [];
    string? _parca;
    bool _sonunda;

    public IReadOnlyList<SarkiSonucu> Liste => _liste;
    public bool Bos => _liste.Count == 0;

    public bool Ekle(SarkiSonucu s) { if (_liste.Count >= EnFazla) return false; _liste.Add(s); return true; }
    public void Sil(SarkiSonucu s) => _liste.Remove(s);
    public void Bosalt() { _liste.Clear(); _parca = null; _sonunda = false; }

    public SarkiSonucu? Sonraki()
    {
        if (Bos) return null;
        var s = _liste[0];
        _liste.RemoveAt(0);
        _sonunda = false;
        return s;
    }

    /// <summary>Seçilen şarkıya kadar olanlar atlanır.</summary>
    public SarkiSonucu? Atla(SarkiSonucu s)
    {
        var i = _liste.IndexOf(s);
        if (i < 0) return null;
        _liste.RemoveRange(0, i);
        return Sonraki();
    }

    /// <summary>Saniyede bir ve her medya değişiminde çağrılır. Şarkı sonuna gelip durduysa, başa döndüyse ya da yerine başkası geldiyse bir kez true döner.</summary>
    public bool Bitti(string? parca, bool caliyor, TimeSpan konum, TimeSpan sure)
    {
        var bitti = _sonunda && (parca != _parca || !caliyor || konum < TimeSpan.FromSeconds(3) && sure > TimeSpan.FromSeconds(10));
        _parca = parca;
        // Son saniyelerde elle durdurulan şarkı bitmiş sayılmasın diye pay küçük tutulur.
        _sonunda = !bitti && caliyor && sure > TimeSpan.Zero && sure - konum <= TimeSpan.FromSeconds(1.6);
        return bitti;
    }
}
