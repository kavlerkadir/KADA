using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Kada.Core;
using Kada.Services;

namespace Kada.Arayuz;

public sealed partial class AdaPenceresi
{
    readonly TextBox _soru = Kur.Kutu("Ne sormak istersin?", 40);
    readonly StackPanel _sohbet = new() { Spacing = 8 };
    readonly TextBlock _yzNotu = Kur.Yazi(renk: Renkler.Soluk);
    readonly StackPanel _yzSecim = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    ScrollViewer _sohbetKaydir = null!;
    Dugme _yzSag = null!, _yzKopyala = null!;
    bool _soruyor, _yzOkunmadi;
    string _cevap = "";

    Control YzSayfasi()
    {
        _soru.MaxLength = 4000;
        _soru.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _ = SorAsync(); } };
        var kutu = new Border { Height = 34, CornerRadius = new(17), Background = Renkler.Hap, Child = Kur.Ust(_soru, Kur.Ikon('\uE724', () => _ = SorAsync(), "Gönder", 14).Yer(HorizontalAlignment.Right, kenar: new(0, 0, 3, 0))) };
        _sohbetKaydir = Kur.Kaydir(_sohbet); _sohbetKaydir.MaxHeight = 210;
        _yzKopyala = Kur.Hap("Kopyala", async () => { if (Clipboard is { } p) { await p.SetTextAsync(_cevap); _yzNotu.Text = "Kopyalandı"; } });
        _yzSag = Kur.Hap("", () =>
        {
            if (!_u.Sohbet.Hazir) { Kapat(); _u.AyarlariAc(true); }
            else if (_soruyor) _u.Sohbet.Durdur();
            else { _u.Sohbet.Yeni(); _sohbet.Children.Clear(); _cevap = ""; YzYaz(); }
        });
        foreach (var b in SaglayiciBilgisi.Hepsi)
            _yzSecim.Children.Add(Kur.Hap(b.Ad, () => { _u.Ayarlar.YapayZeka = b.Kimlik.ToString(); _u.Kaydet(); YzYaz(); if (!_u.Sohbet.Hazir) { Kapat(); _u.AyarlariAc(true); } }));
        return Kur.Dizi(Orientation.Vertical, 10, kutu, _sohbetKaydir, new Grid { Height = 28, Children = { _yzNotu, Kur.Dizi(Orientation.Horizontal, 8, _yzSecim, _yzKopyala, _yzSag).Yer(HorizontalAlignment.Right) } });
    }

    void YzAcildi()
    {
        _yzOkunmadi = false;
        YzYaz();
        if (IsActive) _soru.Focus();
    }

    void YzYaz(string? not = null)
    {
        var (b, hazir) = (_u.Sohbet.Bilgi, _u.Sohbet.Hazir);
        _soru.PlaceholderText = b is null ? "Ne sormak istersin?" : $"{b.Yonelme} ne sormak istersin?";
        _sohbetKaydir.IsVisible = _sohbet.Children.Count > 0;
        _yzNotu.Text = not ?? (b is null ? "Hangisini kullanacaksın?" : !hazir ? $"{b.Ad} API anahtarını bir kez ekle" : _soruyor ? "Düşünüyor…" : _sohbet.Children.Count == 0 ? "Enter ile sor, cevap burada çıkar" : "");
        _yzSecim.IsVisible = b is null;
        _yzSag.Yaz(!hazir ? "Anahtar ekle" : _soruyor ? "Durdur" : "Yeni sohbet");
        _yzSag.IsVisible = b is not null && (!hazir || _sohbet.Children.Count > 0);
        _yzKopyala.IsVisible = _cevap.Length > 0;
        BoyAyarla();
    }

    SelectableTextBlock Balon(string yazi, bool kullanici)
    {
        var t = new SelectableTextBlock { Text = yazi, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, FontSize = 13 };
        _sohbet.Children.Add(new Border { Child = t, Background = kullanici ? Renkler.Vurgu : Brushes.Transparent, CornerRadius = new(14), Padding = kullanici ? new(12, 6) : new(2, 0), HorizontalAlignment = kullanici ? HorizontalAlignment.Right : HorizontalAlignment.Stretch, Margin = kullanici ? new(60, 0, 0, 0) : default });
        return t;
    }

    async Task SorAsync()
    {
        var soru = _soru.Text?.Trim() ?? "";
        if (soru.Length == 0 || _soruyor) return;
        if (!_u.Sohbet.Hazir) { YzYaz(); return; } // Yazılan soru kutuda kalır.
        var ad = _u.Sohbet.Bilgi!.Ad;
        _soruyor = true; _soru.Text = ""; _cevap = "";
        Balon(soru, true);
        var cevap = Balon("", false);
        YzYaz();
        Dispatcher.UIThread.Post(_sohbetKaydir.ScrollToEnd, DispatcherPriority.Background);
        var akis = await _u.Sohbet.SorAsync(soru, a => Dispatcher.UIThread.Post(() => { cevap.Text = a.Yazi; if (_soruyor) YzYaz(a.Araniyor ? "Web'de arıyor…" : "Yazıyor…"); }));
        _soruyor = false;
        if (cevap.Parent is not Border kutu || !_sohbet.Children.Contains(kutu)) return;
        if (akis.Hata == YzHata.Yok) { _cevap = akis.Yazi; cevap.Text = _cevap; KaynaklariYaz(kutu, akis.Kaynaklar); }
        else
        {
            cevap.Foreground = Renkler.Soluk;
            cevap.Text = _u.Sohbet.HataYazisi(akis.Hata);
            if (string.IsNullOrEmpty(_soru.Text)) _soru.Text = soru;
        }
        if (!Acik) { _yzOkunmadi = true; Bildir('\uE8BD', akis.Hata == YzHata.Yok ? $"{ad} cevap verdi" : $"{ad} cevap veremedi", saniye: 4); }
        YzYaz();
    }

    /// <summary>Web'den alınan bilginin kaynağı, tıklanabilir bağlantı olarak cevabın altında durur.</summary>
    static void KaynaklariYaz(Border balon, IReadOnlyList<Kaynak> kaynaklar)
    {
        if (kaynaklar.Count == 0 || balon.Child is not { } yazi) return;
        balon.Child = null;
        var p = Kur.Dizi(Orientation.Vertical, 3, yazi);
        foreach (var k in kaynaklar.Take(6)) p.Children.Add(new Dugme(Kur.Yazi(k.Baslik, 11.5, renk: Renkler.Duz("#6CB4FF")), () => Linux.Komut.Ac(k.Adres), k.Adres, 4) { HorizontalAlignment = HorizontalAlignment.Left });
        balon.Child = p;
    }
}
