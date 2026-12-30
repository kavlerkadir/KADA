using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kada.Core;
using Kada.Services;

namespace Kada.Views;

/// <summary>Sistem sayfası ve sık kullanılan uygulamalar.</summary>
public partial class AdaPenceresi
{
    const int SikSayisi = 12;
    static readonly (SistemBolumu B, string Ad)[] BolumAdlari = [(SistemBolumu.Islemci, "İşlemci"), (SistemBolumu.EkranKarti, "Ekran kartı"),
        (SistemBolumu.Bellek, "Bellek"), (SistemBolumu.Disk, "Disk"), (SistemBolumu.Ag, "Ağ"), (SistemBolumu.Pil, "Pil"), (SistemBolumu.Pc, "PC bilgileri")];

    SistemBolumu _bolum;
    bool _sistemMesgul, _sistemAcik, _sikMesgul;
    DateTime _sikZamani;

    // ---- Sistem ----

    /// <summary>Durum sayfasında satırı olmayan bölümlerin düğmeleri.</summary>
    void BolumleriKur()
    {
        foreach (var (b, ad) in BolumAdlari.Where(x => x.B is SistemBolumu.Disk or SistemBolumu.Ag or SistemBolumu.Pc))
        {
            var d = new Button { Content = ad, Style = (Style)Resources["Hap"], Height = 28 };
            d.Click += (_, _) => BolumAc(b);
            SistemBolumleri.Children.Add(d);
        }
        BolumSec(SistemBolumu.Genel);
    }

    void AyrintiTikla(object s, RoutedEventArgs e) =>
        BolumAc(ReferenceEquals(s, IslemciSatir) ? SistemBolumu.Islemci : ReferenceEquals(s, EkranKartiSatir) ? SistemBolumu.EkranKarti : ReferenceEquals(s, BellekSatir) ? SistemBolumu.Bellek : SistemBolumu.Pil);

    void SistemGeriTikla(object s, RoutedEventArgs e) => BolumAc(SistemBolumu.Genel);

    // Dosya listeleri adaya sığmadığı için ayrı pencerededir.
    void BakimTikla(object s, RoutedEventArgs e) { YaziyiBirak(false); Kapat(); _u.BakimAc(); }

    void BolumAc(SistemBolumu b) { BolumSec(b); Yenile(); _ = SistemOkuAsync(); }

    void BolumSec(SistemBolumu b)
    {
        _bolum = b;
        var genel = b == SistemBolumu.Genel;
        if (!genel) SistemBaslik.Text = BolumAdlari.First(x => x.B == b).Ad;
        SistemGenel.Visibility = genel ? Visibility.Visible : Visibility.Collapsed;
        SistemKaydir.Visibility = SistemGeri.Visibility = genel ? Visibility.Collapsed : Visibility.Visible;
        SistemKaydir.ScrollToTop();
        SatirlariYaz(genel ? [] : [new("Okunuyor…", "")]);
    }

    async Task SistemOkuAsync()
    {
        if (_onizleme) return;
        _sistemAcik = true;
        var bolum = _bolum;
        if (bolum == SistemBolumu.Genel)
        {
            var (islemci, bellek, dolu, toplam) = _olcer.Oku();
            SistemYaz(islemci, bellek, dolu, toplam, CihazServisi.PilOku(), _isi, _ekranKarti);
        }
        if (_sistemMesgul) return;
        _sistemMesgul = true;
        try
        {
            if (bolum == SistemBolumu.Genel) (_isi, _ekranKarti) = await Task.Run(_sistem.Ozet);
            else
            {
                var satirlar = await Task.Run(() => _sistem.Oku(bolum));
                if (bolum == _bolum) SatirlariYaz(satirlar);
            }
        }
        catch (Exception e) { Gunluk.Yaz("Sistem bilgisi", e); }
        finally { _sistemMesgul = false; }
        if (!_sistemAcik) _ = Task.Run(_sistem.Birak);
        else if (bolum != _bolum) _ = SistemOkuAsync(); // Okurken başka bölüme geçildi.
    }

    Sicaklik? _isi;
    double? _ekranKarti;

    void SistemBirak()
    {
        if (!_sistemAcik) return;
        _sistemAcik = false;
        if (!_sistemMesgul) _ = Task.Run(_sistem.Birak);
    }

    void SistemYaz(double islemci, double bellek, double dolu, double toplam, Pil pil, Sicaklik? isi, double? ekranKarti)
    {
        static string Derece(int? d) => d is > 0 ? $"   {d}°" : "";
        IslemciCubuk.Deger = islemci; IslemciDeger.Text = $"%{islemci * 100:0}{Derece(isi?.IslemciDerece)}";
        EkranKartiCubuk.Deger = ekranKarti ?? 0; EkranKartiDeger.Text = ((ekranKarti is { } g ? $"%{g * 100:0}" : "") + Derece(isi?.EkranDerece)) is { Length: > 0 } y ? y.Trim() : "–";
        BellekCubuk.Deger = bellek; BellekDeger.Text = string.Format(Tr, "{0:0.0} / {1:0} GB", dolu, toplam);
        var boy = pil.Var ? 30 : 0;
        if (PilSatiri.Height.Value != boy) { PilSatiri.Height = new(boy); if (_acik) Yenile(); }
        PilSatir.Visibility = PilOk.Visibility = PilAd.Visibility = PilCubuk.Visibility = PilDeger.Visibility = pil.Var ? Visibility.Visible : Visibility.Collapsed;
        PilCubuk.Deger = pil.Yuzde / 100.0; PilDeger.Text = $"%{pil.Yuzde}" + (pil.Prizde ? ", prizde" : "");
    }

    void SatirlariYaz(IReadOnlyList<BilgiSatiri> satirlar)
    {
        // Aynı satırlar yerinde yenilenir; her saniye yeniden kurulmaz.
        var cocuklar = SistemListesi.Children;
        if (cocuklar.Count != satirlar.Count || satirlar.Where((s, i) => ((Grid)cocuklar[i]).Tag is not (string ad, bool cubuk) || ad != s.Ad || cubuk != s.Oran.HasValue).Any())
        {
            cocuklar.Clear();
            foreach (var s in satirlar) cocuklar.Add(SatirKur(s));
            if (_acik && _bolum != SistemBolumu.Genel) Yenile(); // Kada, satır sayısına göre boylanır.
        }
        for (var i = 0; i < satirlar.Count; i++)
        {
            var g = (Grid)cocuklar[i];
            var deger = (TextBlock)g.Children[1];
            if (deger.Text != satirlar[i].Deger) { deger.Text = satirlar[i].Deger; deger.ToolTip = satirlar[i].Deger.Length > 36 ? satirlar[i].Deger : null; }
            if (satirlar[i].Oran is { } o) ((Cubuk)g.Children[2]).Deger = o;
        }
    }

    static Grid SatirKur(BilgiSatiri s)
    {
        var g = new Grid { Height = 26, Tag = (s.Ad, s.Oran.HasValue) };
        g.ColumnDefinitions.Add(new() { Width = s.Deger.Length > 0 ? new(140) : new(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new());
        g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var ad = new TextBlock { Text = s.Ad, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(0, 0, 8, 0), ToolTip = s.Ad.Length > 20 ? s.Ad : null };
        ad.SetResourceReference(TextBlock.ForegroundProperty, "Soluk");
        var deger = new TextBlock { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis };
        g.Children.Add(ad); g.Children.Add(deger);
        if (s.Oran is null) { Grid.SetColumn(deger, 1); Grid.SetColumnSpan(deger, 2); return g; }
        Grid.SetColumn(deger, 2);
        var c = new Cubuk { Height = 18, Margin = new(0, 0, 14, 0) };
        c.SetResourceReference(Cubuk.DolguProperty, "Vurgu");
        Grid.SetColumn(c, 1);
        g.Children.Add(c);
        return g;
    }

    // ---- Sık kullanılanlar ----

    async Task SikOkuAsync(bool zorla = false)
    {
        if (_sikMesgul || _onizleme || (!zorla && DateTime.UtcNow - _sikZamani < TimeSpan.FromMinutes(1))) return;
        _sikMesgul = true;
        if (SikListesi.Children.Count == 0) SikNotu.Text = "Hazırlanıyor…";
        try
        {
            SikYaz(await SikServisi.OkuAsync(SikSayisi, [.. _u.Ayarlar.SikGizli]));
            _sikZamani = DateTime.UtcNow;
        }
        catch (Exception e) { Gunluk.Yaz("Sık kullanılanlar", e); SikNotu.Text = "Liste okunamadı"; }
        finally { _sikMesgul = false; }
    }

    void SikYaz(IReadOnlyList<SikUygulama> liste)
    {
        SikListesi.Children.Clear();
        SikNotu.Text = liste.Count == 0 ? "Windows henüz kullanım kaydı tutmamış" : "Aç: tıkla    Listeden çıkar: sağ tık";
        SikGeriAl.Visibility = _u.Ayarlar.SikGizli.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var u in liste)
        {
            var p = new StackPanel { Width = 66 };
            p.Children.Add(u.Simge is null ? new Simge { Text = "\uE774", FontSize = 26 } : new Image { Source = u.Simge, Width = 32, Height = 32 });
            p.Children.Add(new TextBlock { Text = u.Ad, FontSize = 11, Margin = new(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var d = new Button { Content = p, Width = 74, Height = 68, Tag = "14", ToolTip = u.Ad };
            System.Windows.Automation.AutomationProperties.SetName(d, u.Ad);
            d.Click += (_, _) =>
            {
                YaziyiBirak(false); // Yeni açılan pencere önde kalsın.
                Kapat();
                if (!SikServisi.Ac(u)) Bildir(new("\uE783", u.Ad + " açılamadı", "", 4, Kirmizi));
            };
            d.MouseRightButtonUp += (_, e) => { e.Handled = true; _u.Ayarlar.SikGizli.Add(u.Kimlik); _u.Kaydet(); _ = SikOkuAsync(true); };
            SikListesi.Children.Add(d);
        }
    }

    void SikGeriAlTikla(object s, RoutedEventArgs e) { _u.Ayarlar.SikGizli.Clear(); _u.Kaydet(); _ = SikOkuAsync(true); }
}
