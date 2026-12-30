using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Kada.Core;
using Kada.Services;

namespace Kada.Views;

/// <summary>Yapay zekâ sayfası: soru ve cevap adanın içinde kalır.</summary>
public partial class AdaPenceresi
{
    bool _yzSoruyor;
    /// <summary>Cevap ada kapalıyken geldi; sonraki açılışta bu sayfa gösterilir.</summary>
    bool _yzOkunmadi;
    string _yzCevap = "";

    void YzKur()
    {
        YzDurumYaz();
        YzDugmeleriYaz();
    }

    void YzAcildi()
    {
        _yzOkunmadi = false;
        if (!_yzSoruyor) YzDurumYaz();
    }

    /// <summary>Hizmet seçilmediyse üç seçenek, seçildiyse ve anahtarı yoksa "Anahtar ekle" düğmesi görünür.</summary>
    void YzDurumYaz()
    {
        var b = _u.Sohbet.Bilgi;
        YzIpucu.Text = b is null ? "Ne sormak istersin?" : $"{b.Yonelme} ne sormak istersin?";
        YzNotu.Text = b is null ? "Hangisini kullanacaksın?" : _u.Sohbet.Hazir ? "Enter ile sor, cevap burada çıkar" : $"{b.Ad} API anahtarını bir kez ekle";
        foreach (var d in YzSecim.Children.OfType<Button>().Where(d => d != YzKurDugme).ToList()) YzSecim.Children.Remove(d);
        if (b is null)
            foreach (var s in SaglayiciBilgisi.Hepsi)
            {
                var d = new Button { Content = s.Ad, Style = (Style)FindResource("Hap"), Margin = new(8, 0, 0, 0) };
                d.Click += (_, _) => { _u.Ayarlar.YapayZeka = s.Kimlik.ToString(); _u.Kaydet(); YzDurumYaz(); if (!_u.Sohbet.Hazir) YzKurTikla(this, new()); };
                YzSecim.Children.Add(d);
            }
        YzKurDugme.Visibility = b is not null && !_u.Sohbet.Hazir ? Visibility.Visible : Visibility.Collapsed;
    }

    void YzKurTikla(object s, RoutedEventArgs e) { Kapat(); _u.AyarlariAc(true); }
    void YzTus(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; _ = YzSorAsync(); } }
    void YzGonderTikla(object s, RoutedEventArgs e) => _ = YzSorAsync();

    async Task YzSorAsync()
    {
        var soru = YzKutusu.Text.Trim();
        if (soru.Length == 0 || _yzSoruyor) return;
        if (!_u.Sohbet.Hazir) { YzDurumYaz(); return; } // Yazılan soru kutuda kalır.
        var ad = _u.Sohbet.Bilgi!.Ad;
        _yzSoruyor = true;
        YzKutusu.Clear();
        var balon = YzBalon(soru, true);
        var yazi = YzBalon("", false);
        _yzCevap = "";
        YzDurumYazisi.Text = "Düşünüyor…";
        YzDugmeleriYaz(); Yenile();
        YzKaydirSoruya(balon);
        var cevap = await _u.Sohbet.SorAsync(soru, a =>
        {
            yazi.Text = a.Yazi;
            YzDurumYazisi.Text = a.Araniyor ? "Web'de arıyor…" : "Yazıyor…";
            YzKaydirSoruya(balon);
        });
        if (!YzSohbeti.Children.Contains((Border)balon.Parent)) return; // Bu arada yeni sohbet açıldı.
        _yzSoruyor = false;
        YzDurumYazisi.Text = "";
        if (cevap.Hata == YzHata.Yok) { yazi.Text = _yzCevap = cevap.Yazi; YzKaynaklar(yazi, cevap.Kaynaklar); }
        else
        {
            yazi.SetResourceReference(TextBlock.ForegroundProperty, "Soluk");
            yazi.Text = _u.Sohbet.HataYazisi(cevap.Hata);
            if (YzKutusu.Text.Length == 0) YzKutusu.Text = soru;
        }
        YzDurumYaz();
        YzDugmeleriYaz();
        YzKaydirSoruya(balon);
        if (_acik && _sekme == Sekme.YapayZeka) return;
        _yzOkunmadi = true;
        if (!_gizli) Bildir(new("\uE8BD", _yzCevap.Length > 0 ? $"{ad} cevap verdi" : $"{ad} cevap veremedi", "", 4, Turuncu));
    }

    /// <summary>Web'den alınan bilginin kaynağı, tıklanabilir bağlantı olarak cevabın altında durur.</summary>
    static void YzKaynaklar(TextBlock t, IReadOnlyList<Kaynak> kaynaklar)
    {
        if (kaynaklar.Count == 0) return;
        t.Inlines.Add(new LineBreak());
        foreach (var k in kaynaklar.Take(6))
        {
            t.Inlines.Add(new LineBreak());
            var h = new Hyperlink(new Run(k.Baslik.Length > 60 ? k.Baslik[..60] + "…" : k.Baslik)) { FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(0x6C, 0xB4, 0xFF)), ToolTip = k.Adres };
            h.Click += (_, _) => HizliAyarServisi.Ac(k.Adres);
            t.Inlines.Add(h);
        }
    }

    TextBlock YzBalon(string yazi, bool soru)
    {
        var t = new TextBlock { Text = yazi, TextWrapping = TextWrapping.Wrap, LineHeight = 19 };
        var kutu = new Border { Child = t, CornerRadius = new(14), Margin = new(0, 0, 0, 8), MaxWidth = soru ? 340 : 436, HorizontalAlignment = soru ? HorizontalAlignment.Right : HorizontalAlignment.Left };
        if (soru) { kutu.Padding = new(12, 6, 12, 7); kutu.Background = new SolidColorBrush(Color.FromArgb(0x2E, 255, 255, 255)); }
        else kutu.Padding = new(2, 0, 2, 0);
        YzSohbeti.Children.Add(kutu);
        return t;
    }

    /// <summary>Son soru üstte kalır; uzun cevap başından okunur.</summary>
    void YzKaydirSoruya(TextBlock soru)
    {
        if (soru.Parent is not Border b || !YzSohbeti.Children.Contains(b)) return;
        YzKaydir.UpdateLayout();
        YzKaydir.ScrollToVerticalOffset(b.TranslatePoint(default, YzSohbeti).Y);
    }

    void YzDugmeleriYaz()
    {
        var sohbet = YzSohbeti.Children.Count > 0;
        YzSohbetAlani.Visibility = sohbet ? Visibility.Visible : Visibility.Collapsed;
        YzBosSatiri.Visibility = sohbet ? Visibility.Collapsed : Visibility.Visible;
        YzKopyala.Visibility = _yzCevap.Length > 0 || _onizleme ? Visibility.Visible : Visibility.Collapsed;
        YzYeni.Content = _yzSoruyor ? "Durdur" : "Yeni sohbet";
        YzGonder.IsEnabled = !_yzSoruyor;
    }

    void YzYeniTikla(object s, RoutedEventArgs e)
    {
        _u.Sohbet.Yeni();
        YzSohbeti.Children.Clear();
        _yzSoruyor = false; _yzCevap = ""; YzDurumYazisi.Text = "";
        YzDugmeleriYaz(); Yenile();
        YzAcildi();
        YaziyaGec(YzKutusu);
    }

    void YzKopyalaTikla(object s, RoutedEventArgs e)
    {
        try { Clipboard.SetDataObject(_yzCevap, true); YzDurumYazisi.Text = "Kopyalandı"; }
        catch (System.Runtime.InteropServices.COMException) { YzDurumYazisi.Text = "Kopyalanamadı"; } // Panoyu o an başka uygulama tutuyor.
    }
}
