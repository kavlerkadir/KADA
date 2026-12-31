using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Kada.Views;

/// <summary>Sekmeler: üstte altı ana sekme, birden çok sayfası olanların altında sayfa seçici.</summary>
public partial class AdaPenceresi
{
    sealed record Ana(Button Dugme, params (Sekme S, string Ad)[] Sayfalar);

    Ana[]? _analar;
    Ana[] Analar => _analar ??=
    [
        new(SekmeKontrol, (Sekme.Kontrol, "Kontrol")),
        new(SekmeMuzik, (Sekme.Muzik, "Müzik")),
        new(SekmeUygulama, (Sekme.Uygulama, "Açık olanlar"), (Sekme.Sik, "Sık kullanılanlar")),
        new(SekmePano, (Sekme.Pano, "Kopyalananlar"), (Sekme.Raf, "Dosya rafı")),
        new(SekmePc, (Sekme.Sistem, "Durum"), (Sekme.Mod, "Mod"), (Sekme.Klavye, "Klavye ışığı")),
        new(SekmeYz, (Sekme.YapayZeka, "Yapay zekâ"))
    ];

    FrameworkElement SayfaBul(Sekme s) => s switch
    {
        Sekme.Kontrol => SayfaKontrol, Sekme.Muzik => SayfaMuzik, Sekme.Uygulama => SayfaUygulama, Sekme.Sik => SayfaSik, Sekme.Pano => SayfaPano,
        Sekme.Raf => SayfaRaf, Sekme.Sistem => SayfaSistem, Sekme.Mod => SayfaMod, Sekme.Klavye => SayfaKlavye, _ => SayfaYz
    };

    /// <summary>Her ana sekmede en son bakılan sayfa.</summary>
    readonly Dictionary<Ana, Sekme> _sonSayfa = [];
    bool _hazir; // Donanım tanınana kadar mod ve klavye sayfaları gösterilmez.
    Ana? _yazilanAna;

    bool SayfaVar(Sekme s) => s switch { Sekme.Mod or Sekme.Klavye => _hazir, _ => true };
    Ana AnaBul(Sekme s) => Analar.First(a => a.Sayfalar.Any(x => x.S == s));
    /// <summary>Ayrıntıya girilince seçicinin yerini geri düğmesi alır.</summary>
    bool SeciciVar => AnaBul(_sekme).Sayfalar.Count(x => SayfaVar(x.S)) > 1 && !(_sekme == Sekme.Sistem && _bolum != Services.SistemBolumu.Genel);

    void SekmeTikla(object s, RoutedEventArgs e)
    {
        var a = Analar.First(x => ReferenceEquals(x.Dugme, s));
        // Açık olan sekmeye yeniden basınca ilk sayfasına dönülür.
        var hedef = AnaBul(_sekme) == a ? a.Sayfalar[0].S : _sonSayfa.GetValueOrDefault(a, a.Sayfalar[0].S);
        SayfaSec(hedef);
    }

    void SayfaSec(Sekme s)
    {
        _sekme = s;
        SayfaHazirla();
        Yenile();
        if (_sekme == Sekme.YapayZeka) YaziyaGec(YzKutusu);
        else if (_sabit) Keyboard.ClearFocus();
        else YaziyiBirak(true);
    }

    void SayfaHazirla()
    {
        ListeKapat();
        switch (_sekme)
        {
            case Sekme.Kontrol: _kontrolTik = 0; _diger = false; CikislariGizle(); KontrolYaz(); break;
            case Sekme.Muzik: SirayiKapat(); _ = SarkiSesiOkuAsync(); SirayiYenile(); break;
            case Sekme.Pano: PanoYaz(); break;
            case Sekme.Raf: _ = RafYenileAsync(); break;
            case Sekme.Klavye: if (KlavyeBasit.Visibility == Visibility.Visible) _ = IsikYazAsync(); else KlavyeYaz(); break;
            case Sekme.Mod: _modTik = 0; break;
            case Sekme.Uygulama: _ = PencereleriOkuAsync(); break;
            case Sekme.Sik: _ = SikOkuAsync(); break;
            case Sekme.Sistem: BolumSec(Services.SistemBolumu.Genel); break;
            case Sekme.YapayZeka: YzAcildi(); break;
        }
    }

    void CikislariGizle() { SesCikislari.Visibility = Visibility.Collapsed; KontrolAlt.Visibility = Visibility.Visible; }

    void SekmeYaz()
    {
        var ana = AnaBul(_sekme);
        _sonSayfa[ana] = _sekme;
        foreach (var a in Analar)
        {
            a.Dugme.ToolTip ??= AutomationProperties.GetName(a.Dugme);
            a.Dugme.Tag = a == ana ? "secili" : null;
            foreach (var (s, _) in a.Sayfalar) SayfaBul(s).Visibility = s == _sekme ? Visibility.Visible : Visibility.Collapsed;
        }
        SayfaSecici.Visibility = SeciciVar ? Visibility.Visible : Visibility.Collapsed;
        if (_yazilanAna != ana) SeciciKur(ana);
        foreach (Button d in SayfaDugmeleri.Children)
        {
            var secili = d.DataContext is Sekme s && s == _sekme;
            d.Background = new SolidColorBrush(Color.FromArgb((byte)(secili ? 0x40 : 0), 255, 255, 255));
            d.FontWeight = secili ? FontWeights.SemiBold : FontWeights.Normal;
        }
        if (_sekme == Sekme.Muzik) MuzikYaz();
        SaatYaz(); SesYaz();
    }

    void SeciciKur(Ana ana)
    {
        _yazilanAna = ana;
        SayfaDugmeleri.Children.Clear();
        foreach (var (s, ad) in ana.Sayfalar.Where(x => SayfaVar(x.S)))
        {
            var d = new Button { Content = ad, DataContext = s, Tag = "13", FontSize = 12 };
            d.Click += (_, _) => { if (_sekme != s) SayfaSec(s); };
            SayfaDugmeleri.Children.Add(d);
        }
    }
}
