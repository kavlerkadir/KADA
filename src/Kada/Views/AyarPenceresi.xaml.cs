using System.Windows;
using System.Windows.Controls;
using Kada.Core;
using Kada.Services;

namespace Kada.Views;

public partial class AyarPenceresi : Window
{
    sealed record Secenek(string Ad, string? Deger) { public override string ToString() => Ad; }

    readonly Uygulama _u;
    readonly bool _hazir;

    public AyarPenceresi(Uygulama u)
    {
        _u = u;
        InitializeComponent();
        var a = u.Ayarlar;

        MonitorSecimi.Items.Add(new Secenek("Ana ekran", null));
        var sira = 1;
        foreach (var m in Native.Monitorler())
            MonitorSecimi.Items.Add(new Secenek($"{sira++}. ekran, {m.Alan.Sag - m.Alan.Sol} × {m.Alan.Alt - m.Alan.Ust}", m.Ad));
        Sec(MonitorSecimi, a.Monitor);
        foreach (var r in new Secenek[] { new("Albüm kapağından", Ayarlar.Otomatik), new("Mavi", "#0A84FF"), new("Yeşil", "#30D158"), new("Turuncu", "#FF9F0A"), new("Pembe", "#FF375F"), new("Mor", "#BF5AF2"), new("Beyaz", "#FFFFFF") })
            RenkSecimi.Items.Add(r);
        Sec(RenkSecimi, a.Renk);
        foreach (var k in Ayarlar.Kisayollar) KisayolSecimi.Items.Add(new Secenek(k, k));
        Sec(KisayolSecimi, a.Kisayol);

        foreach (var k in Ayarlar.MikrofonKisayollari) MikrofonSecimi.Items.Add(new Secenek(k, k));
        Sec(MikrofonSecimi, a.MikrofonKisayolu);

        OlcekKaydirici.Value = a.Olcek;
        BoslukKaydirici.Value = a.UstBosluk;
        KoyulukKaydirici.Value = a.CamKoyulugu;
        GizliUygulamalar.Text = string.Join(", ", a.GizlenecekUygulamalar);
        Baslangic.IsChecked = Uygulama.BaslangictaAcilir;
        Surum.Text = $"KADA {typeof(Uygulama).Assembly.GetName().Version?.ToString(3)}. Kaldırmak için Windows Ayarları > Uygulamalar bölümünü kullan.";

        Bagla(Cam, a.Cam, v => a.Cam = v);
        Bagla(Saklan, a.Saklan, v => a.Saklan = v);
        Bagla(CikintiKutu, a.Cikinti, v => a.Cikinti = v);
        Bagla(YtTarayici, a.YtTarayici, v => { a.YtTarayici = v; HesapYaz(); });
        HesapDugme.Click += async (_, _) =>
        {
            HesapDugme.IsEnabled = false;
            try { if (u.YtMuzik.HesapVar) await u.YtMuzik.HesaptanCikAsync(); else await u.HesabaBaglanAsync(); }
            catch (Exception e) { Gunluk.Yaz("YouTube hesabı", e); }
            YtTarayici.IsChecked = a.YtTarayici;
            HesapYaz();
        };
        HesapYaz();
        MuzikKur();
        SarkiTuslariKur();
        YzKur();
        RenkleriKur();
        Bagla(Uzerine, a.UzerineGelinceAc, v => a.UzerineGelinceAc = v);
        Bagla(TamEkranGizle, a.TamEkrandaGizle, v => a.TamEkrandaGizle = v);
        Bagla(Muzik, a.MuzikGoster, v => a.MuzikGoster = v);
        Bagla(Ses, a.SesGoster, v => a.SesGoster = v);
        Bagla(PilKutu, a.PilGoster, v => a.PilGoster = v);
        Bagla(Cihaz, a.CihazGoster, v => a.CihazGoster = v);
        Bagla(Pano, a.PanoTut, v => a.PanoTut = v);
        Bagla(Gizlilik, a.GizlilikGoster, v => a.GizlilikGoster = v);
        Etiketler();
        MonitorSecimi.SelectionChanged += (_, _) => Degistir(() => a.Monitor = Secili(MonitorSecimi));
        RenkSecimi.SelectionChanged += (_, _) => Degistir(() => a.Renk = Secili(RenkSecimi) ?? Ayarlar.Otomatik);
        KisayolSecimi.SelectionChanged += (_, _) => Degistir(() => a.Kisayol = Secili(KisayolSecimi)!);
        MikrofonSecimi.SelectionChanged += (_, _) => Degistir(() => a.MikrofonKisayolu = Secili(MikrofonSecimi)!);
        OlcekKaydirici.ValueChanged += (_, _) => Degistir(() => a.Olcek = Math.Round(OlcekKaydirici.Value, 2));
        BoslukKaydirici.ValueChanged += (_, _) => Degistir(() => a.UstBosluk = BoslukKaydirici.Value);
        KoyulukKaydirici.ValueChanged += (_, _) => Degistir(() => a.CamKoyulugu = Math.Round(KoyulukKaydirici.Value, 2));
        Ortala.Click += (_, _) => Degistir(() => a.YatayKonum = 0.5);
        GizliUygulamalar.LostFocus += (_, _) => Degistir(() => a.GizlenecekUygulamalar = Ayarlar.UygulamaListesi(GizliUygulamalar.Text));
        Closing += (_, _) => Degistir(() => a.GizlenecekUygulamalar = Ayarlar.UygulamaListesi(GizliUygulamalar.Text));
        Baslangic.Click += (_, _) => { Uygulama.BaslangictaAcilir = Baslangic.IsChecked == true; Baslangic.IsChecked = Uygulama.BaslangictaAcilir; };
        KisayolDurumu();
        _hazir = true;
    }

    static readonly (string Ad, string Renk)[] AdaRenkleriListesi = [("Siyah", "#000000"), ("Gri", "#3A3A3C"), ("Lacivert", "#14284B"), ("Mavi", "#1E4FA3"), ("Turkuaz", "#0B5C66"),
        ("Yeşil", "#14532D"), ("Mor", "#4A2378"), ("Bordo", "#6B1530"), ("Kahve", "#4A2F1B")];

    void RenkleriKur()
    {
        AdaRenkleri.Children.Clear();
        var secili = _u.Ayarlar.AdaRengi;
        void Ekle(string ad, string renk, Action tikla)
        {
            var kutu = new Border { Width = 30, Height = 30, CornerRadius = new(15), Margin = new(0, 0, 8, 0), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = ad,
                BorderThickness = new(secili.Equals(renk, StringComparison.OrdinalIgnoreCase) ? 3 : 1), Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(renk)! };
            kutu.SetResourceReference(Border.BorderBrushProperty, secili.Equals(renk, StringComparison.OrdinalIgnoreCase) ? SystemColors.AccentColorBrushKey : SystemColors.GrayTextBrushKey);
            System.Windows.Automation.AutomationProperties.SetName(kutu, "KADA rengi: " + ad);
            kutu.MouseLeftButtonUp += (_, _) => tikla();
            AdaRenkleri.Children.Add(kutu);
        }
        void Yaz(string renk) { Degistir(() => _u.Ayarlar.AdaRengi = renk); RenkleriKur(); }
        foreach (var (ad, renk) in AdaRenkleriListesi) Ekle(ad, renk, () => Yaz(renk));
        if (!AdaRenkleriListesi.Any(x => x.Renk.Equals(secili, StringComparison.OrdinalIgnoreCase))) Ekle("Seçtiğin renk", secili, () => { });
        var baska = new Button { Content = "Başka renk" };
        baska.Click += (_, _) =>
        {
            using var d = new System.Windows.Forms.ColorDialog { FullOpen = true };
            if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) Yaz($"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}");
        };
        AdaRenkleri.Children.Add(baska);
    }

    /// <summary>Üç hizmetin her biri kendi anahtarını ve modelini saklar; seçim değişince alttaki alanlar ona göre dolar.</summary>
    void YzKur()
    {
        var yaziliyor = false;
        Saglayici? S() => SaglayiciBilgisi.Coz(_u.Ayarlar.YapayZeka);
        void Yaz(string? not = null)
        {
            var b = _u.Sohbet.Bilgi;
            YzAyrinti.Visibility = b is null ? Visibility.Collapsed : Visibility.Visible;
            if (b is null) return;
            var kayitli = AnahtarKasasi.Oku(b.Kimlik) is not null;
            AnahtarNotu.Text = not ?? (kayitli ? $"{b.Ad} API anahtarın kayıtlı, sekme hazır." : $"{b.Ad} API anahtarını yapıştır.");
            AnahtarKaydet.Content = kayitli && AnahtarKutusu.Password.Length == 0 ? "Sil" : "Kaydet";
            GeminiNotu.Visibility = b.Kimlik == Saglayici.Gemini ? Visibility.Visible : Visibility.Collapsed;
        }
        void HizmetYaz()
        {
            if (_u.Sohbet.Bilgi is { } b)
            {
                yaziliyor = true;
                ModelSecimi.Items.Clear();
                foreach (var (ad, kimlik) in b.Modeller) ModelSecimi.Items.Add(new Secenek(ad, kimlik));
                Sec(ModelSecimi, _u.Ayarlar.YzModelleri.GetValueOrDefault(b.Kimlik.ToString()) ?? b.VarsayilanModel);
                yaziliyor = false;
            }
            AnahtarKutusu.Clear();
            Yaz();
        }
        foreach (var b in SaglayiciBilgisi.Hepsi) YzSecimi.Items.Add(new Secenek(b.Ad, b.Kimlik.ToString()));
        if (S() is { } secili) Sec(YzSecimi, secili.ToString());
        YzSecimi.SelectionChanged += (_, _) => { Degistir(() => _u.Ayarlar.YapayZeka = Secili(YzSecimi)); HizmetYaz(); };
        AnahtarKutusu.PasswordChanged += (_, _) => Yaz();
        AnahtarKutusu.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter && AnahtarKutusu.Password.Length > 0) { e.Handled = true; AnahtarKaydet.RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); } };
        AnahtarKaydet.Click += (_, _) =>
        {
            if (S() is not { } s || AnahtarKutusu.Password.Length == 0 && AnahtarKasasi.Oku(s) is null) return;
            try { AnahtarKasasi.Yaz(s, AnahtarKutusu.Password); }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException) { Gunluk.Yaz("API anahtarı", e); Yaz("Anahtar kaydedilemedi."); return; }
            AnahtarKutusu.Clear();
            Yaz();
        };
        AnahtarBaglantisi.Click += (_, _) => { if (_u.Sohbet.Bilgi is { } b) HizliAyarServisi.Ac(b.AnahtarAdresi); };
        ModelSecimi.SelectionChanged += (_, _) => { if (!yaziliyor && S() is { } s && Secili(ModelSecimi) is { } m) Degistir(() => _u.Ayarlar.YzModelleri[s.ToString()] = m); };
        HizmetYaz();
    }

    public void YapayZekayaKaydir() { if (YzAyrinti.IsVisible) AnahtarKutusu.Focus(); YzBolumu.BringIntoView(); }

    internal void HesapYaz()
    {
        var var_ = _u.YtMuzik.HesapVar;
        HesapNotu.Text = var_ ? "Hesabın bağlı. Premium varsa şarkılar reklamsız çalar." : "Hesap bağlı değil. Premium hesabınla gir ki şarkılar reklamsız çalsın.";
        HesapDugme.Content = var_ ? "Hesaptan çık" : "YouTube hesabına bağlan";
        HesapDugme.IsEnabled = _u.Ayarlar.YtTarayici == false;
    }

    public void MuzigeKaydir() => MuzikBolumu.BringIntoView();

    CancellationTokenSource? _spotifyGirisi;

    void MuzikKur()
    {
        void Yaz(string? not = null)
        {
            var m = _u.Muzik;
            MuzikNotu.Text = m?.Not ?? "Seçince şarkı araman o uygulamaya göre çalışır.";
            YtAyrinti.Visibility = m?.Kimlik == MuzikUygulamasi.YouTubeMusic ? Visibility.Visible : Visibility.Collapsed;
            SpotifyAyrinti.Visibility = m?.Kimlik == MuzikUygulamasi.Spotify ? Visibility.Visible : Visibility.Collapsed;
            var bagli = _u.Spotify.Bagli;
            SpotifyKurulum.Visibility = bagli ? Visibility.Collapsed : Visibility.Visible;
            SpotifyDurum.Text = not ?? (bagli ? "Spotify bağlı. Sonuçlar KADA'da çıkar, seçtiğin şarkı Spotify'da hemen çalar." : "İstersen bir kez bağla: sonuçlar KADA'da çıkar ve seçtiğin şarkı Spotify'da hemen çalar.");
            SpotifyDugme.Content = _spotifyGirisi is not null ? "Vazgeç" : bagli ? "Bağlantıyı kaldır" : "Spotify'a bağlan";
            SpotifyDugme.IsEnabled = bagli || _spotifyGirisi is not null || SpotifyCevap.UygulamaKimligi(SpotifyKimlik.Text.Trim());
        }
        if (_u.Muzik is null) MuzikSecimi.Items.Add(new Secenek("Seç", null));
        foreach (var b in MuzikBilgisi.Hepsi) MuzikSecimi.Items.Add(new Secenek(b.Ad, b.Kimlik.ToString()));
        Sec(MuzikSecimi, _u.Muzik?.Kimlik.ToString());
        MuzikSecimi.SelectionChanged += (_, _) => { Degistir(() => _u.Ayarlar.MuzikUygulamasi = Secili(MuzikSecimi)); Yaz(); };
        SpotifyDonus.Text = SpotifyServisi.Donus;
        SpotifyKopyala.Click += (_, _) => { try { Clipboard.SetText(SpotifyServisi.Donus); } catch (System.Runtime.InteropServices.COMException) { SpotifyDonus.SelectAll(); } };
        SpotifySayfasi.Click += (_, _) => HizliAyarServisi.Ac(SpotifyServisi.UygulamaSayfasi);
        SpotifyKimlik.Text = _u.Ayarlar.SpotifyKimligi ?? "";
        SpotifyKimlik.TextChanged += (_, _) => Yaz();
        SpotifyDugme.Click += async (_, _) =>
        {
            if (_spotifyGirisi is { } g) { g.Cancel(); return; }
            if (_u.Spotify.Bagli) { _u.Spotify.Cik(); Yaz(); return; }
            Degistir(() => _u.Ayarlar.SpotifyKimligi = SpotifyKimlik.Text.Trim());
            using var iptal = _spotifyGirisi = new(TimeSpan.FromMinutes(5));
            Yaz("Tarayıcında açılan Spotify sayfasında izin ver.");
            string? not = null;
            try { not = await _u.Spotify.BaglanAsync(iptal.Token) ? null : "Spotify bağlanmadı."; }
            catch (OperationCanceledException) { }
            catch (SpotifyHatasi e) { Gunluk.Yaz($"Spotify girişi: {e.Message}"); not = e.Tur == SpotifyHata.Baglanti ? e.Yazi : "Bağlanamadı. Client ID'yi ve Redirect URI'yi kontrol et."; }
            _spotifyGirisi = null;
            Yaz(not);
        };
        Closed += (_, _) => _spotifyGirisi?.Cancel();
        Yaz();
    }

    // ---- Şarkı kısayolları ----

    (SarkiIsi Is, Button Dugme)? _beklenen;

    void SarkiTuslariKur()
    {
        var a = _u.Ayarlar;
        foreach (var x in SarkiKisayollari.Adimlar) AdimSecimi.Items.Add(new Secenek($"%{x}", $"{x}"));
        Sec(AdimSecimi, $"{a.SarkiAdimi}");
        AdimSecimi.SelectionChanged += (_, _) => Degistir(() => a.SarkiAdimi = int.Parse(Secili(AdimSecimi)!));
        foreach (var (i, ad) in SarkiKisayollari.Hepsi)
        {
            var g = new Grid { Margin = new(0, 0, 0, 6) };
            g.ColumnDefinitions.Add(new()); g.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new() { Width = new(170) }); g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            void Koy(UIElement e, int s) { Grid.SetColumn(e, s); g.Children.Add(e); }
            Koy(new TextBlock { Text = ad, VerticalAlignment = VerticalAlignment.Center }, 0);
            if (SarkiKisayollari.SeviyeNo(i) is { } n)
            {
                var c = new ComboBox { Width = 90, Margin = new(0, 0, 8, 0) };
                System.Windows.Automation.AutomationProperties.SetName(c, ad + " ses düzeyi");
                foreach (var y in Enumerable.Range(0, 21).Select(x => x * 5).Append(a.SarkiSeviyeleri[n]).Distinct().Order()) c.Items.Add(new Secenek($"%{y}", $"{y}"));
                Sec(c, $"{a.SarkiSeviyeleri[n]}");
                c.SelectionChanged += (_, _) => Degistir(() => a.SarkiSeviyeleri[n] = int.Parse(Secili(c)!));
                Koy(c, 1);
            }
            var d = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Tag = i };
            System.Windows.Automation.AutomationProperties.SetName(d, ad + " kısayolu");
            d.Click += (_, _) => { var ayni = _beklenen?.Is == i; BeklemeyiBitir(); if (ayni) return; _beklenen = (i, d); _u.TuslariBeklet(true); d.Content = "Tuşa bas…"; SarkiTusNotu.Text = "Kullanmak istediğin tuşa bas. Vazgeçmek için Esc."; };
            Koy(d, 2);
            var sil = new Button { Content = "Sil", Margin = new(8, 0, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(sil, ad + " kısayolunu sil");
            sil.Click += (_, _) => { BeklemeyiBitir(); Degistir(() => a.SarkiTusuAta(i, null)); };
            Koy(sil, 3);
            SarkiTuslari.Children.Add(g);
        }
        Deactivated += (_, _) => BeklemeyiBitir();
        Closed += (_, _) => BeklemeyiBitir();
        SarkiTuslariYaz();
    }

    void BeklemeyiBitir()
    {
        if (_beklenen is null) return;
        _beklenen = null;
        _u.TuslariBeklet(false);
        SarkiTuslariYaz();
    }

    void SarkiTuslariYaz()
    {
        if (_beklenen is not null) return;
        foreach (var g in SarkiTuslari.Children.OfType<Grid>())
            if (g.Children.OfType<Button>().First(b => b.Tag is SarkiIsi) is { Tag: SarkiIsi i } d)
            {
                d.Content = _u.Ayarlar.SarkiTuslari.GetValueOrDefault(i.ToString()) ?? "Tuş ata";
                g.Children.OfType<Button>().Last().IsEnabled = _u.Ayarlar.SarkiTuslari.ContainsKey(i.ToString());
            }
        var alinmayan = _u.AlinamayanTuslar.Select(i => _u.Ayarlar.SarkiTuslari.GetValueOrDefault(i.ToString())).OfType<string>().ToList();
        SarkiTusNotu.Text = alinmayan.Count > 0 ? $"{string.Join(", ", alinmayan)} tuşunu başka bir uygulama kullanıyor, farklı bir tane seç." : "";
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (_beklenen is not { } b) { base.OnPreviewKeyDown(e); return; }
        e.Handled = true;
        var tus = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
        if (tus == System.Windows.Input.Key.Escape) { BeklemeyiBitir(); return; }
        if (Kisayol.TusAdi(tus.ToString()) is not { } ad) return; // Ctrl, Alt gibi yardımcı tuşlar tek başına beklenir.
        var m = System.Windows.Input.Keyboard.Modifiers;
        bool Var(System.Windows.Input.ModifierKeys k) => (m & k) != 0;
        var k = new Kisayol(Var(System.Windows.Input.ModifierKeys.Control), Var(System.Windows.Input.ModifierKeys.Alt), Var(System.Windows.Input.ModifierKeys.Shift), false, ad);
        if (k.Engel() is { } engel) { SarkiTusNotu.Text = engel; return; }
        if (k.ToString() == _u.Ayarlar.Kisayol || k.ToString() == _u.Ayarlar.MikrofonKisayolu) { SarkiTusNotu.Text = $"{k} zaten KADA'nın başka bir işinde."; return; }
        _beklenen = null;
        _u.Ayarlar.SarkiTusuAta(b.Is, k.ToString());
        _u.TuslariBeklet(false);
        Degistir(() => { });
    }

    static string? Secili(ComboBox c) => (c.SelectedItem as Secenek)?.Deger;
    static void Sec(ComboBox c, string? deger) => c.SelectedItem = c.Items.Cast<Secenek>().FirstOrDefault(s => s.Deger == deger) ?? c.Items[0];
    void Bagla(CheckBox c, bool deger, Action<bool> yaz) { c.IsChecked = deger; c.Click += (_, _) => Degistir(() => yaz(c.IsChecked == true)); }

    void Degistir(Action a)
    {
        if (!_hazir) return;
        a();
        Etiketler();
        _u.AyarDegisti();
        KisayolDurumu();
    }

    void Etiketler()
    {
        OlcekEtiket.Text = $"Boyut: %{OlcekKaydirici.Value * 100:0}";
        BoslukEtiket.Text = $"Üst boşluk: {BoslukKaydirici.Value:0}";
        KoyulukEtiket.Text = $"Cam koyuluğu: %{KoyulukKaydirici.Value * 100:0}";
        KoyulukKaydirici.IsEnabled = Cam.IsChecked == true;
        CamNotu.Visibility = Cam.IsChecked == true && !_u.BulaniklikVar ? Visibility.Visible : Visibility.Collapsed;
    }

    void KisayolDurumu()
    {
        KisayolUyari.Visibility = _u.KisayolCalisiyor ? Visibility.Collapsed : Visibility.Visible;
        MikrofonUyari.Visibility = _u.MikrofonKisayoluCalisiyor ? Visibility.Collapsed : Visibility.Visible;
        SarkiTuslariYaz();
    }

    internal void Onizle(string yol) { UpdateLayout(); AdaPenceresi.GoruntuKaydet(this, ActualWidth, ActualHeight, yol); }
}
