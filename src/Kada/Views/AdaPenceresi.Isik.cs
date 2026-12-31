using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Kada.Core;
using Kada.Services;
using Microsoft.Win32;

namespace Kada.Views;

/// <summary>Excalibur olmayan bilgisayarda klavye ışığı. Sayfa her bilgisayarda vardır; ışığa ulaşılamıyorsa nedenini ve en yakın yolu gösterir.</summary>
public partial class AdaPenceresi
{
    enum IsikYolu { Yok, Asus, Ite, Marka }

    static readonly string[] UreticiUygulamalari = ["OMEN Gaming Hub", "Lenovo Vantage", "Legion", "NitroSense", "PredatorSense", "Alienware Command Center", "MSI Center", "Dragon Center",
        "Armoury Crate", "MyASUS", "Monster Control Center", "Control Center", "Gaming Center", "GIGABYTE Control Center", "Samsung Settings", "SteelSeries GG", "Razer Synapse", "iCUE", "Logitech G HUB"];

    IsikYolu _isikYolu;
    SikUygulama? _ureticiUygulamasi;
    bool _windowsIsik, _isikMesgul, _onizlemeIsik;

    int IsikEnParlak => _isikYolu switch { IsikYolu.Asus => AsusPaketi.EnParlak, IsikYolu.Ite => ItePaketi.EnParlak, IsikYolu.Marka => _u.Guc.Marka!.EnParlak, _ => 0 };
    bool IsikRenkli => _isikYolu == IsikYolu.Ite || _isikYolu == IsikYolu.Marka && _u.Guc.Marka!.Renkli;

    double IsikBoy => 110 + (_isikYolu == IsikYolu.Yok ? 0 : 72 + (IsikRenkli ? 38 : 0)) + (IsikDugmeleri.Visibility == Visibility.Visible ? 34 : 0);

    static string[] KademeAdlari(int enParlak) => enParlak switch
    {
        1 => ["Kapalı", "Açık"],
        2 => ["Kapalı", "Az", "Tam"],
        3 => ["Kapalı", "Az", "Orta", "Tam"],
        _ => ["Kapalı", "Az", "Orta", "Çok", "Tam"]
    };

    async Task IsikHazirlaAsync()
    {
        _windowsIsik = await HizliAyarServisi.IsikliAygitVarAsync();
        _ureticiUygulamasi = await SikServisi.BulAsync(UreticiUygulamalari);
        SystemEvents.PowerModeChanged += UykudanDondu;
        IsikKur();
    }

    void IsikKur()
    {
        _isikYolu = _u.Guc.Asus.Isik ? IsikYolu.Asus : _u.Guc.Ite.Var || _onizlemeIsik ? IsikYolu.Ite : _u.Guc.Marka is { EnParlak: > 0 } ? IsikYolu.Marka : IsikYolu.Yok;
        KlavyeBasit.Visibility = Visibility.Visible; KlavyeAyrinti.Visibility = Visibility.Collapsed;
        KlavyeKademeleri.Children.Clear();
        IsikRenkleri.Children.Clear();
        if (_isikYolu != IsikYolu.Yok)
            foreach (var (ad, i) in KademeAdlari(IsikEnParlak).Select((a, i) => (a, i)))
            {
                var d = new Button { Content = ad, Tag = "16", Height = 62, Margin = new(4, 0, 4, 0), DataContext = i };
                AutomationProperties.SetName(d, "Klavye ışığı: " + ad);
                d.Click += (_, _) => _ = IsikSecAsync(i, _u.Ayarlar.IsikRengi);
                KlavyeKademeleri.Children.Add(d);
            }
        if (IsikRenkli)
            foreach (var (ad, renk) in KlavyeRenkleri)
            {
                var r = renk[1..];
                var d = new Button { Width = 28, Height = 28, Tag = "14", Margin = new(0, 0, 5, 0), Padding = new(4), ToolTip = ad, DataContext = r,
                    Content = new Ellipse { Width = 18, Height = 18, Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(renk)) } };
                AutomationProperties.SetName(d, "Klavye rengi: " + ad);
                d.Click += (_, _) => _ = IsikSecAsync(_u.Ayarlar.IsikKademesi is > 0 and var k ? Math.Min(k, IsikEnParlak) : IsikEnParlak, r);
                IsikRenkleri.Children.Add(d);
            }
        IsikRenkleri.Visibility = IsikRenkli ? Visibility.Visible : Visibility.Collapsed;
        var yok = _isikYolu == IsikYolu.Yok;
        KlavyeIzin.Visibility = yok && _u.Guc.IzinGerek ? Visibility.Visible : Visibility.Collapsed;
        KlavyeUretici.Visibility = yok && _ureticiUygulamasi is not null ? Visibility.Visible : Visibility.Collapsed;
        KlavyeUretici.Content = _ureticiUygulamasi?.Ad;
        KlavyeWindows.Visibility = yok && _windowsIsik ? Visibility.Visible : Visibility.Collapsed;
        IsikDugmeleri.Visibility = IsikDugmeleri.Children.Cast<Button>().Any(d => d.Visibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
        KlavyeBasitNotu.Text = IsikNotu();
        _ = IsikYazAsync();
    }

    string IsikNotu() => _isikYolu switch
    {
        IsikYolu.Asus => "ASUS klavye ışığı",
        IsikYolu.Ite => "Klavyenin tamamı tek renk yanar. Efektler için klavyenin kendi Fn tuşlarını kullanabilirsin.",
        IsikYolu.Marka when _u.Guc.Marka is { } m => $"{m.Ad} klavye ışığı",
        _ when _u.Guc.IzinGerek => "Bu klavyenin ışığı için bir kez Windows izni gerekiyor. Model tanınmazsa donanıma dokunulmaz.",
        _ when _windowsIsik => "Bu ışığı Windows'un kendi ışık sayfası yönetiyor.",
        _ when _ureticiUygulamasi is { } u => $"Bu klavyenin ışığını yalnızca üreticinin uygulaması ({u.Ad}) ya da Fn tuşu değiştirebiliyor.",
        _ => "Bu klavyenin ışığına Windows'tan ulaşılamıyor. Işığı varsa Fn ile üstünde klavye ya da ışık simgesi olan tuşa bas."
    };

    async Task IsikSecAsync(int kademe, string renk)
    {
        if (_isikMesgul) return;
        _isikMesgul = true;
        try
        {
            if (!await IsikGonderAsync(kademe, renk)) { KlavyeBasitNotu.Text = "Klavye ışığı değiştirilemedi"; return; }
            (_u.Ayarlar.IsikKademesi, _u.Ayarlar.IsikRengi) = (kademe, renk);
            _u.Kaydet();
            KlavyeBasitNotu.Text = IsikNotu();
        }
        finally { _isikMesgul = false; }
        await IsikYazAsync();
    }

    Task<bool> IsikGonderAsync(int kademe, string renk)
    {
        var r = Renk.Coz(renk) ?? Renk.Beyaz;
        return _isikYolu switch
        {
            IsikYolu.Asus => Task.Run(() => _u.Guc.Asus.IsikYaz(kademe)),
            IsikYolu.Ite => Task.Run(() => _u.Guc.Ite.Yaz(kademe, r)),
            IsikYolu.Marka => _u.Guc.MarkaIsikAsync(kademe, r),
            _ => Task.FromResult(false)
        };
    }

    async Task IsikYazAsync()
    {
        if (_isikYolu == IsikYolu.Yok) return;
        var secili = _isikYolu switch { IsikYolu.Asus => await Task.Run(_u.Guc.Asus.IsikOku), IsikYolu.Marka => _u.Guc.Marka!.Kademe ?? _u.Ayarlar.IsikKademesi, _ => _u.Ayarlar.IsikKademesi };
        foreach (Button d in KlavyeKademeleri.Children)
        {
            var bu = d.DataContext is int i && i == secili;
            d.Background = new SolidColorBrush(Color.FromArgb((byte)(bu ? 0xE6 : 0x1F), 255, 255, 255));
            d.Foreground = bu ? Brushes.Black : Brushes.White;
        }
        foreach (Button d in IsikRenkleri.Children)
            d.Background = new SolidColorBrush(Color.FromArgb((byte)(_u.Ayarlar.IsikKademesi is > 0 && d.DataContext is string r && r == _u.Ayarlar.IsikRengi ? 0x66 : 0), 255, 255, 255));
    }

    /// <summary>Klavye, bilgisayar kapanınca ya da uyuyunca rengini unutabilir. Kullanıcı hiç seçmediyse dokunulmaz.</summary>
    async Task IsikGeriYukleAsync()
    {
        if (!IsikRenkli || _u.Ayarlar.IsikKademesi is not { } k || k > IsikEnParlak) return;
        if (!await IsikGonderAsync(k, _u.Ayarlar.IsikRengi)) Gunluk.Yaz("Klavye ışığı geri yüklenemedi");
        await IsikYazAsync();
    }

    void UykudanDondu(object s, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume) return;
        Dispatcher.BeginInvoke(async () => { await Task.Delay(3000); await IsikGeriYukleAsync(); });
    }

    void KlavyeUreticiTikla(object s, RoutedEventArgs e) { if (_ureticiUygulamasi is { } u) { Kapat(); SikServisi.Ac(u); } }
    void KlavyeWindowsTikla(object s, RoutedEventArgs e) { Kapat(); HizliAyarServisi.Ac("ms-settings:personalization-lighting", "ms-settings:personalization"); }
}
