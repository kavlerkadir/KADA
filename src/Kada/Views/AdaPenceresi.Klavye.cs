using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Kada.Core;
using Kada.Services;

namespace Kada.Views;

/// <summary>Klavye sayfası: Excalibur Control Center'daki ışık ayarlarının tamamı.</summary>
public partial class AdaPenceresi
{
    static readonly (string Ad, string Renk)[] KlavyeRenkleri = [("Beyaz", "#FFFFFF"), ("Kırmızı", "#FF0000"), ("Turuncu", "#FF5000"), ("Sarı", "#FFC800"),
        ("Yeşil", "#00FF00"), ("Turkuaz", "#00FFC8"), ("Mavi", "#0000FF"), ("Mor", "#7800FF"), ("Pembe", "#FF0078")];

    KlavyeModeli _klavye;
    /// <summary>Rengi değişecek bölge; null hepsi.</summary>
    IsikBolgesi? _bolge;

    KlavyeProfili Isik => _u.Ayarlar.KlavyeProfilleri[_u.Ayarlar.KlavyeProfil];

    void KlavyeKur()
    {
        for (var i = 0; i < KlavyeProfili.Adlar.Length; i++)
        {
            var sira = i;
            KlavyeProfilleri.Children.Add(Secenek(KlavyeProfili.Adlar[i], "Işık profili", i, () => { _u.Ayarlar.KlavyeProfil = sira; _u.Ayarlar.KlavyeAcik = true; }));
        }
        foreach (var (ad, etki) in new[] { ("Sabit", IsikEtkisi.Sabit), ("Nefes", IsikEtkisi.Nefes), ("Renkli döngü", IsikEtkisi.Dongu), ("Dinamik ışık", IsikEtkisi.Dinamik) })
            KlavyeEtkileri.Children.Add(Secenek(ad, "Efekt", etki, () => { Isik.Etki = etki; IsigiAc(); }));
        foreach (var (ad, renk) in KlavyeRenkleri)
        {
            var d = new Button { Width = 28, Height = 28, Tag = "14", Margin = new(0, 0, 5, 0), Padding = new(4), ToolTip = ad, DataContext = renk,
                Content = new System.Windows.Shapes.Ellipse { Width = 18, Height = 18, Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(renk)) } };
            AutomationProperties.SetName(d, "Klavye rengi: " + ad);
            d.Click += (_, _) => { Isik.RenkYaz(_bolge, renk); IsigiAc(); _ = IsikUygulaAsync(); };
            KlavyeRenk.Children.Add(d);
        }
        KlavyeParlaklik.Secildi += o => { Isik.Parlaklik = Math.Round(o, 2); _u.Ayarlar.KlavyeAcik = true; _ = IsikUygulaAsync(); };
    }

    Button Secenek(string ad, string tur, object deger, Action sec)
    {
        var d = new Button { Content = ad, Style = (Style)Resources["Hap"], Height = 28, Margin = new(0, 0, 6, 0), DataContext = deger };
        AutomationProperties.SetName(d, $"{tur}: {ad}");
        d.Click += (_, _) => { sec(); _ = IsikUygulaAsync(); };
        return d;
    }

    /// <summary>Işık kapalı ya da sönükken yapılan seçim görünsün.</summary>
    void IsigiAc() { _u.Ayarlar.KlavyeAcik = true; if (Isik.Parlaklik < 0.05) Isik.Parlaklik = 1; }

    /// <summary>Model belli olunca bölgeleri kurar; ilk seferde Control Center'daki profilleri alır.</summary>
    void KlavyeHazirla(KlavyeModeli m)
    {
        _klavye = m; _bolge = null;
        var a = _u.Ayarlar;
        if (a.KlavyeProfilleri.Count == 0)
        {
            var (profiller, secili, acik) = ExcaliburKoprusu.KlavyeOku();
            a.KlavyeProfilleri = [.. profiller.Select((p, i) => p ?? KlavyeProfili.Varsayilan(i, m.UcBolge))];
            (a.KlavyeProfil, a.KlavyeAcik) = (secili, acik);
            // Önceki sürümde Kada'dan seçilmiş renk kaybolmasın.
            if (a.KlavyeRengi != "#FFFFFF")
            {
                var p = a.KlavyeProfilleri[3];
                p.Etki = IsikEtkisi.Sabit; p.RenkYaz(null, a.KlavyeRengi); p.Parlaklik = a.KlavyeParlakligi;
                (a.KlavyeProfil, a.KlavyeAcik) = (3, true);
            }
            a.Duzelt();
            _u.Kaydet();
        }
        KlavyeBolgeleri.Children.Clear();
        List<(string, IsikBolgesi?)> bolgeler = [("Hepsi", null)];
        if (m.UcBolge) bolgeler.AddRange([("Bölge A", IsikBolgesi.A), ("Bölge B", IsikBolgesi.B), ("Bölge C", IsikBolgesi.C)]);
        else if (m.Govde) bolgeler.Add(("Klavye", IsikBolgesi.Klavye));
        if (m.Govde) bolgeler.Add(("Gövde", IsikBolgesi.Govde));
        foreach (var (ad, b) in bolgeler)
        {
            var ic = new StackPanel { Orientation = Orientation.Horizontal };
            if (b is not null) ic.Children.Add(new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Margin = new(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            ic.Children.Add(new TextBlock { Text = ad });
            var d = new Button { Content = ic, Style = (Style)Resources["Hap"], Height = 28, Margin = new(0, 0, 6, 0), DataContext = b };
            AutomationProperties.SetName(d, "Işık bölgesi: " + ad);
            d.Click += (_, _) => { _bolge = b; KlavyeYaz(); };
            KlavyeBolgeleri.Children.Add(d);
        }
        KlavyeBolgeleri.Visibility = bolgeler.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        KlavyeMakro.Visibility = _onizleme || ExcaliburKoprusu.ControlCenterKurulu ? Visibility.Visible : Visibility.Collapsed;
        KlavyeYaz();
    }

    void KlavyeYaz()
    {
        if (_u.Ayarlar.KlavyeProfilleri.Count == 0) return;
        var p = Isik;
        var acik = _u.Ayarlar.KlavyeAcik;
        static void Isaretle(Panel panel, Func<object?, bool> secili)
        {
            foreach (Button d in panel.Children)
                d.Background = new SolidColorBrush(Color.FromArgb((byte)(secili(d.DataContext) ? 0x66 : panel.Name == nameof(KlavyeRenk) ? 0 : 0x1F), 255, 255, 255));
        }
        Isaretle(KlavyeProfilleri, x => x is int i && i == _u.Ayarlar.KlavyeProfil);
        Isaretle(KlavyeEtkileri, x => x is IsikEtkisi e && e == p.Etki);
        Isaretle(KlavyeBolgeleri, x => Equals(x, _bolge));
        var renkli = p.Etki is IsikEtkisi.Sabit or IsikEtkisi.Nefes;
        var renk = p.Renk(_bolge ?? IsikBolgesi.A);
        var ayni = _bolge is not null || ((!_klavye.UcBolge || (p.A == p.B && p.B == p.C)) && (!_klavye.Govde || p.A == p.Govde));
        Isaretle(KlavyeRenk, x => renkli && ayni && x is string r && r.Equals(renk, StringComparison.OrdinalIgnoreCase));
        foreach (Button d in KlavyeBolgeleri.Children)
            if (d is { DataContext: IsikBolgesi b, Content: StackPanel { Children: [System.Windows.Shapes.Ellipse nokta, ..] } })
                nokta.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(p.Renk(b)));
        KlavyeParlaklik.Deger = acik ? p.Parlaklik : 0;
        KlavyeYuzde.Text = acik ? $"%{p.Parlaklik * 100:0}" : "Kapalı";
        KlavyeAcKapa.Content = acik ? "Işığı kapat" : "Işığı aç";
    }

    async Task IsikUygulaAsync()
    {
        KlavyeYaz();
        _u.Kaydet();
        KlavyeNotu.Text = await _u.Guc.IsikAsync(Isik, _u.Ayarlar.KlavyeAcik) ? "" : "Işık değiştirilemedi";
    }

    void KlavyeAcKapaTikla(object s, RoutedEventArgs e)
    {
        if (_u.Ayarlar.KlavyeAcik) _u.Ayarlar.KlavyeAcik = false; else IsigiAc();
        _ = IsikUygulaAsync();
    }

    void KlavyeSifirla(object s, RoutedEventArgs e)
    {
        _u.Ayarlar.KlavyeProfilleri[_u.Ayarlar.KlavyeProfil] = KlavyeProfili.Varsayilan(_u.Ayarlar.KlavyeProfil, _klavye.UcBolge);
        _u.Ayarlar.KlavyeAcik = true;
        _ = IsikUygulaAsync();
    }

    void KlavyeBaskaRenk(object s, RoutedEventArgs e)
    {
        Kapat(); // Renk penceresinin üstünde durmasın.
        using var d = new System.Windows.Forms.ColorDialog { FullOpen = true };
        if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        Isik.RenkYaz(_bolge, $"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}");
        IsigiAc();
        _ = IsikUygulaAsync();
    }

    void KlavyeMakroTikla(object s, RoutedEventArgs e)
    {
        Kapat();
        try { ExcaliburKoprusu.ControlCenterAc(); }
        catch (Win32Exception ex) { Gunluk.Yaz("Control Center açılamadı", ex); Bildir(new("\uE783", "Control Center açılamadı", "", 3, Kirmizi)); }
    }
}
