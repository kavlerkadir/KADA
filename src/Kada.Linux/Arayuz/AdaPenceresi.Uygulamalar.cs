using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Kada.Linux;

namespace Kada.Arayuz;

public sealed partial class AdaPenceresi
{
    readonly WrapPanel _pencereler = new(), _sik = new();
    readonly TextBlock _uygulamaNotu = Kur.Yazi(renk: Renkler.Soluk);
    Control _acikKaydir = null!;
    bool _sikSecili;
    string? _pencereImza;
    readonly Dictionary<nint, DateTime> _kapatilan = [];

    /// <summary>Sayfanın üstündeki iki seçenekli geçiş.</summary>
    static Border Secici(string a, string b, Action<bool> sec, out Action<bool> yaz)
    {
        var (x, y) = (new Dugme(Kur.Yazi(a).Yer(HorizontalAlignment.Center), () => sec(false), null, 13) { Height = 26 }, new Dugme(Kur.Yazi(b).Yer(HorizontalAlignment.Center), () => sec(true), null, 13) { Height = 26 });
        yaz = ikinci => { x.Zemin = ikinci ? Brushes.Transparent : Renkler.Uzerinde; y.Zemin = ikinci ? Renkler.Uzerinde : Brushes.Transparent; };
        return new Border { Height = 28, CornerRadius = new(14), Background = Renkler.Gece, Child = Kur.Esit(x, y) };
    }

    Action<bool> _uygulamaSecici = null!;
    Control UygulamaSayfasi()
    {
        var s = Secici("Açık", "Sık kullanılan", v => { _sikSecili = v; _ = UygulamaYenileAsync(); }, out _uygulamaSecici);
        _acikKaydir = Kur.Kaydir(_pencereler); _acikKaydir.MaxHeight = 200;
        return Kur.Dizi(Orientation.Vertical, 10, s, _acikKaydir, _sik, _uygulamaNotu);
    }

    static Control Resim(Bitmap? b, char yedek, double boy) => b is null ? new Simge(yedek, boy * 0.7) { Width = boy, Height = boy } : new Image { Source = b, Width = boy, Height = boy };

    async Task UygulamaYenileAsync()
    {
        _uygulamaSecici(_sikSecili);
        (_acikKaydir.IsVisible, _sik.IsVisible) = (!_sikSecili, _sikSecili);
        if (!_sikSecili) { _pencereImza = null; await PencereleriYenileAsync(); return; }
        var gizli = _u.Ayarlar.SikGizli;
        var liste = await Task.Run(() => _u.Uygulamalar.Sik(10, gizli).Select(u => (U: u, Yol: _u.Uygulamalar.SimgeYolu(u.Simge))).Select(x => (x.U, Resim: Resimler.Oku(x.Yol, 96))).ToList());
        _sik.Children.Clear();
        foreach (var (u, b) in liste)
        {
            var d = new Dugme(Kur.Dizi(Orientation.Vertical, 5, Resim(b, '\uE71D', 40), Kur.Yazi(u.Ad, 11).Yer(HorizontalAlignment.Center)).Yer(kenar: new(4, 0)), () => { Kapat(); _u.Uygulamalar.Ac(u); }, u.Ad, 14) { Width = 86, Height = 78 };
            _sik.Children.Add(Carpili(d, "Listeden çıkar", () => { _u.Ayarlar.SikGizli.Add(u.Kimlik); _u.Kaydet(); _ = UygulamaYenileAsync(); }));
        }
        _uygulamaNotu.Text = "Henüz uygulama yok"; _uygulamaNotu.IsVisible = liste.Count == 0;
        BoyAyarla();
    }

    /// <summary>Üzerine gelince sağ üstte çarpı çıkar.</summary>
    static Panel Carpili(Dugme d, string ad, Action tik)
    {
        var x = new Dugme(new Simge('\uE711', 8), tik, ad, 9) { Width = 18, Height = 18, Zemin = Renkler.Duz("#5A5A5E"), IsVisible = false };
        var p = new Panel { Background = Brushes.Transparent, Children = { d, x.Yer(HorizontalAlignment.Right, VerticalAlignment.Top, new(0, 2, 2, 0)) } };
        p.PointerEntered += (_, _) => x.IsVisible = true;
        p.PointerExited += (_, _) => x.IsVisible = false;
        return p;
    }

    async Task PencereleriYenileAsync()
    {
        if (_sikSecili) return;
        var liste = await Task.Run(_u.X11.Pencereler);
        var imza = string.Join("|", liste.Select(p => $"{p.No}{p.Baslik}{p.Etkin}"));
        if (imza == _pencereImza || _sikSecili) return;
        _pencereImza = imza;
        var hazir = await Task.Run(() => liste.Select(p => { var u = _u.Uygulamalar.PencereninUygulamasi(p.Sinif); return (P: p, Ad: u?.Ad ?? p.Sinif, B: Resimler.Oku(_u.Uygulamalar.SimgeYolu(u?.Simge), 96) ?? Resimler.Argb(p.Simge)); }).ToList());
        _pencereler.Children.Clear();
        foreach (var (p, ad, b) in hazir)
        {
            var d = new Dugme(Kur.Dizi(Orientation.Vertical, 5, Resim(b, '\uE774', 34), Kur.Yazi(ad, 11).Yer(HorizontalAlignment.Center)).Yer(kenar: new(4, 0)), () => { Kapat(); _u.X11.OneGetir(p.No); }, p.Baslik, 14) { Width = 86, Height = 72, Zemin = p.Etkin ? Renkler.Hap : Brushes.Transparent };
            _pencereler.Children.Add(Carpili(d, "Kapat (yanıt vermezse yeniden bas)", () => PencereKapat(p)));
        }
        _uygulamaNotu.Text = !_u.X11.Var ? "Pencereler bu oturumda okunamıyor" : liste.Count == 0 ? X11Servisi.Wayland ? "Wayland, açık pencereleri başka uygulamalara göstermiyor" : "Açık pencere yok" : X11Servisi.Wayland ? "Wayland'da yalnızca bazı pencereler listelenir" : "";
        _uygulamaNotu.IsVisible = _uygulamaNotu.Text.Length > 0;
        BoyAyarla();
    }

    /// <summary>İlk basış pencereyi düzgünce kapatır (kaydetme sorusu çıkabilir), on saniye içindeki ikinci basış işlemi sonlandırır.</summary>
    void PencereKapat(AcikPencere p)
    {
        if (_kapatilan.TryGetValue(p.No, out var an) && DateTime.UtcNow - an < TimeSpan.FromSeconds(10) && p.Surec > 0)
        {
            try { using var s = Process.GetProcessById(p.Surec); s.Kill(); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        else { _kapatilan[p.No] = DateTime.UtcNow; _u.X11.Kapat(p.No); }
    }
}
