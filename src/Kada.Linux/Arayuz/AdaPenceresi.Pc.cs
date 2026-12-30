using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kada.Core;
using Kada.Linux;
using GucModu = Kada.Linux.GucModu;

namespace Kada.Arayuz;

public sealed partial class AdaPenceresi
{
    readonly StackPanel _pcOzet = new() { Spacing = 0 }, _pcAyrinti = new() { Spacing = 0, IsVisible = false }, _pcMod = new() { Spacing = 10, IsVisible = false };
    readonly Dictionary<SistemBolumu, (Cubuk Cubuk, TextBlock Deger)> _olcum = [];
    readonly Dictionary<GucModu, Dugme> _modlar = [];
    readonly TextBlock _modNotu = Kur.Yazi(renk: Renkler.Soluk);
    Action<bool> _pcSecici = null!;
    Dugme _pilHap = null!;
    SistemBolumu? _bolum;
    bool _modSecili, _olcuyor;

    Control PcSayfasi()
    {
        var s = Secici("Durum", DonanimServisi.KlavyeEnParlak > 0 ? "Mod ve klavye" : "Güç modu", v => { _modSecili = v; _bolum = null; PcAcildi(); }, out _pcSecici);
        void Satir(SistemBolumu b, string ad)
        {
            var (c, d) = (new Cubuk { Salt = true, Kalinlik = 5, Dolgu = Renkler.Vurgu }, Kur.Yazi("–"));
            _olcum[b] = (c, d);
            _pcOzet.Children.Add(new Dugme(Kur.Ust(Kur.Yazi(ad).Yer(kenar: new(8, 0, 0, 0)), c.Yer(kenar: new(100, 0, 122, 0)), d.Yer(HorizontalAlignment.Right, kenar: new(0, 0, 26, 0)), new Simge('\uE76C', 9) { Renk = Renkler.Soluk }.Yer(HorizontalAlignment.Right, kenar: new(0, 0, 8, 0))), () => BolumAc(b), null, 10) { Height = 30 });
        }
        Satir(SistemBolumu.Islemci, "İşlemci"); Satir(SistemBolumu.EkranKarti, "Ekran kartı"); Satir(SistemBolumu.Bellek, "Bellek");
        _pilHap = Kur.Hap("Pil", () => BolumAc(SistemBolumu.Pil));
        _pcOzet.Children.Add(Kur.Dizi(Orientation.Horizontal, 8, Kur.Hap("Disk", () => BolumAc(SistemBolumu.Disk)), Kur.Hap("Ağ", () => BolumAc(SistemBolumu.Ag)), _pilHap, Kur.Hap("PC bilgileri", () => BolumAc(SistemBolumu.Pc))).Yer(kenar: new(0, 8, 0, 0)));

        Dugme Mod(GucModu m, char k, string ad) => _modlar[m] = new(Kur.Dizi(Orientation.Vertical, 6, new Simge(k, 22), Kur.Yazi(ad).Yer(HorizontalAlignment.Center)).Yer(HorizontalAlignment.Center), () => _ = ModSecAsync(m)) { Height = 86, Zemin = Renkler.Hap };
        _pcMod.Children.AddRange([Kur.Esit(Mod(GucModu.Tasarruf, '\uE83E', "Tasarruf"), Mod(GucModu.Dengeli, '\uE9E9', "Dengeli"), Mod(GucModu.Performans, '\uE945', "Performans")), _modNotu.Yer(HorizontalAlignment.Center), _klavyeIsigi]);
        return Kur.Dizi(Orientation.Vertical, 10, s, _pcOzet, _pcAyrinti, _pcMod);
    }

    void PcAcildi()
    {
        _pcSecici(_modSecili);
        (_pcOzet.IsVisible, _pcAyrinti.IsVisible, _pcMod.IsVisible) = (!_modSecili && _bolum is null, !_modSecili && _bolum is not null, _modSecili);
        _pilHap.IsVisible = DonanimServisi.PilKlasoru is not null;
        BoyAyarla();
        if (_modSecili) _ = ModYazAsync(); else _ = PcOlcAsync();
    }

    void BolumAc(SistemBolumu b) { _bolum = b; _pcAyrinti.Children.Clear(); PcAcildi(); }

    async Task PcOlcAsync()
    {
        if (_olcuyor || _modSecili) return;
        _olcuyor = true;
        try
        {
            await _u.Sistem.OlcAsync();
            var s = _u.Sistem;
            void Yaz(SistemBolumu b, double? o, string? d) { _olcum[b].Cubuk.Oran = o ?? 0; _olcum[b].Deger.Text = d ?? "–"; }
            Yaz(SistemBolumu.Islemci, s.Islemci, s.Islemci is { } i ? $"%{i * 100:0}" : null);
            Yaz(SistemBolumu.EkranKarti, s.EkranKarti, s.EkranKarti is { } e ? $"%{e * 100:0}" : null);
            var gb = 1024.0 * 1024 * 1024;
            Yaz(SistemBolumu.Bellek, s.Bellek.Toplam > 0 ? (double)s.Bellek.Dolu / s.Bellek.Toplam : null, $"{s.Bellek.Dolu / gb:0.0} / {s.Bellek.Toplam / gb:0} GB".Replace('.', ','));
            if (_bolum is { } bolum) AyrintiYaz(bolum, await s.AyrintiAsync(bolum));
        }
        finally { _olcuyor = false; }
    }

    void AyrintiYaz(SistemBolumu b, List<BilgiSatiri> satirlar)
    {
        if (_bolum != b) return;
        var boy = _pcAyrinti.Children.Count;
        _pcAyrinti.Children.Clear();
        var ad = b switch { SistemBolumu.Islemci => "İşlemci", SistemBolumu.EkranKarti => "Ekran kartı", SistemBolumu.Bellek => "Bellek", SistemBolumu.Disk => "Disk", SistemBolumu.Ag => "Ağ", SistemBolumu.Pil => "Pil", _ => "PC bilgileri" };
        _pcAyrinti.Children.Add(new Dugme(Kur.Dizi(Orientation.Horizontal, 5, new Simge('\uE76B', 11), Kur.Yazi(ad, kalin: true)).Yer(kenar: new(8, 0, 12, 0)), () => { _bolum = null; PcAcildi(); }, null, 14) { Height = 28, Zemin = Renkler.Hap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, 6) });
        foreach (var r in satirlar)
        {
            var g = new Grid { Height = 26, ColumnDefinitions = new("130,*,Auto"), ColumnSpacing = 10 };
            var (sol, sag) = (Kur.Yazi(r.Ad, renk: Renkler.Soluk), Kur.Yazi(r.Deger).Yer(HorizontalAlignment.Right));
            g.Children.Add(sol);
            if (r.Oran is { } o) { var c = new Cubuk { Salt = true, Kalinlik = 5, Dolgu = Renkler.Vurgu, Oran = o }; Grid.SetColumn(c, 1); g.Children.Add(c); Grid.SetColumn(sag, 2); }
            else { Grid.SetColumn(sag, 1); Grid.SetColumnSpan(sag, 2); }
            g.Children.Add(sag);
            _pcAyrinti.Children.Add(g);
        }
        if (_pcAyrinti.Children.Count != boy) BoyAyarla();
    }

    async Task ModYazAsync()
    {
        KlavyeIsigiYaz();
        await _u.Donanim.ModYenileAsync();
        foreach (var (m, d) in _modlar) { d.IsEnabled = _u.Donanim.Modlar.Contains(m); d.Zemin = _u.Donanim.Mod == m ? Renkler.Vurgu : Renkler.Hap; }
        _modNotu.Text = _u.Donanim.Mod is null ? "Bu bilgisayarda güç modu hizmeti (power-profiles-daemon) yok" : !_u.Donanim.Modlar.Contains(GucModu.Performans) ? "Bu bilgisayar performans modunu desteklemiyor" : "Sistemin güç modunu değiştirir";
    }

    async Task ModSecAsync(GucModu m)
    {
        var oldu = await _u.Donanim.ModYazAsync(m);
        await ModYazAsync();
        if (!oldu) _modNotu.Text = "Mod değiştirilemedi";
    }
}
