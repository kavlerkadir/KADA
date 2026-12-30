using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kada.Core;
using Kada.Linux;
using Kada.Services;

namespace Kada.Arayuz;

public sealed class AyarPenceresi : Window
{
    readonly Control _yzBolumu;
    TextBox? _anahtarKutusu;
    readonly Control _muzikBolumu;
    public void MuzigeKaydir() => Avalonia.Threading.Dispatcher.UIThread.Post(() => _muzikBolumu.BringIntoView(new(0, 0, 100, 500)), Avalonia.Threading.DispatcherPriority.Background);
    public void YapayZekayaKaydir() => Avalonia.Threading.Dispatcher.UIThread.Post(() => { _yzBolumu.BringIntoView(new(0, 0, 100, 600)); _anahtarKutusu?.Focus(); }, Avalonia.Threading.DispatcherPriority.Background);

    public AyarPenceresi(Uygulama u, AdaPenceresi ada)
    {
        (Title, Width, Height, MinWidth, MinHeight, Icon, FontFamily) = ("KADA ayarları", 480, 720, 400, 400, Uygulama.Simge(), "Inter");
        Background = Renkler.Duz("#1C1C1E");
        var a = u.Ayarlar;
        var p = new StackPanel { Margin = new(24, 16, 24, 24), Spacing = 8 };
        Content = new ScrollViewer { Content = p };
        void Degistir(Action x) { x(); u.Kaydet(); ada.AyarlarDegisti(); }
        void Baslik(string s) => p.Children.Add(new TextBlock { Text = s, FontSize = 15, FontWeight = FontWeight.SemiBold, Margin = new(0, 14, 0, 2) });
        void Not(string s) => p.Children.Add(new TextBlock { Text = s, FontSize = 12, Foreground = Renkler.Soluk, TextWrapping = TextWrapping.Wrap });
        void Secim(string ad, bool deger, Action<bool> yaz) { var c = new CheckBox { Content = ad, IsChecked = deger }; c.IsCheckedChanged += (_, _) => Degistir(() => yaz(c.IsChecked == true)); p.Children.Add(c); }
        void Liste(string ad, IReadOnlyList<(string Ad, string Deger)> s, string secili, Action<string> yaz)
        {
            var c = new ComboBox { ItemsSource = s.Select(x => x.Ad).ToList(), SelectedIndex = Math.Max(0, s.ToList().FindIndex(x => x.Deger == secili)), HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(c, ad);
            c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) Degistir(() => yaz(s[c.SelectedIndex].Deger)); };
            var g = new Grid { ColumnDefinitions = new("150,*"), Children = { new TextBlock { Text = ad, VerticalAlignment = VerticalAlignment.Center }, c } };
            Grid.SetColumn(c, 1); p.Children.Add(g);
        }

        Baslik("Açılış");
        var bas = new CheckBox { Content = "Bilgisayar açılınca KADA da açılsın", IsChecked = Baslangic.Acik };
        bas.IsCheckedChanged += (_, _) => { try { Baslangic.Ayarla(bas.IsChecked == true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Gunluk.Yaz("Başlangıç", e); } };
        p.Children.Add(bas);
        Liste("Adayı açan kısayol", [.. Ayarlar.Kisayollar.Select(k => (k, k))], a.Kisayol, v => a.Kisayol = v);
        Liste("Mikrofon kısayolu", [.. Ayarlar.MikrofonKisayollari.Select(k => (k, k))], a.MikrofonKisayolu, v => a.MikrofonKisayolu = v);
        if (X11Servisi.Wayland) Not("Wayland'da kısayolu uygulamalar kendisi alamaz. Sistem ayarlarındaki klavye kısayollarına \"kada --ac\" komutunu ekle; adayı açıp kapatır.");

        Baslik("Görünüm");
        Liste("Renk", [("Siyah", "#000000"), ("Gece mavisi", "#0B1530"), ("Mor", "#1E1033"), ("Bordo", "#2A0D16"), ("Koyu yeşil", "#0C2318"), ("Gri", "#232326")], a.AdaRengi, v => a.AdaRengi = v);
        var ekranlar = Screens.All.Select(s => (s.DisplayName ?? "Ekran", s.DisplayName ?? "")).ToList();
        if (ekranlar.Count > 1) Liste("Ekran", [("Ana ekran", ""), .. ekranlar], a.Monitor ?? "", v => a.Monitor = v.Length > 0 ? v : null);
        Liste("Yer", [("Solda", "0.2"), ("Ortada", "0.5"), ("Sağda", "0.8")], a.YatayKonum < 0.35 ? "0.2" : a.YatayKonum > 0.65 ? "0.8" : "0.5", v => a.YatayKonum = double.Parse(v, System.Globalization.CultureInfo.InvariantCulture));
        Secim("Gizliyken küçük çıkıntıyı göster", a.Cikinti, v => a.Cikinti = v);
        Secim("Zemin hafif saydam olsun", a.Cam, v => a.Cam = v);
        Secim("Tam ekran oyun ve videolarda tümüyle gizlen", a.TamEkrandaGizle, v => a.TamEkrandaGizle = v);

        Baslik("Bildirimler");
        Secim("Şarkı değişince göster", a.MuzikGoster, v => a.MuzikGoster = v);
        Secim("Ses değişince göster", a.SesGoster, v => a.SesGoster = v);
        Secim("Şarj ve pil uyarılarını göster", a.PilGoster, v => a.PilGoster = v);
        Secim("Mikrofon kullanılınca uyar", a.GizlilikGoster, v => a.GizlilikGoster = v);

        Baslik("Pano");
        Secim("Kopyaladıklarımı adada tut", a.PanoTut, v => a.PanoTut = v);
        Not("Geçmiş yalnızca bellekte durur, kapanınca silinir. Parola yöneticilerinin gizli işaretlediği içerik alınmaz.");

        Baslik("Müzik uygulaması");
        _muzikBolumu = p.Children[^1];
        var muzikNotu = new TextBlock { FontSize = 12, Foreground = Renkler.Soluk, TextWrapping = TextWrapping.Wrap };
        var spotify = SpotifyKur(u, Degistir);
        void MuzikYaz() { muzikNotu.Text = u.Muzik?.Kimlik == MuzikUygulamasi.YouTubeMusic ? "Sonuçlar KADA'da çıkar, seçtiğin şarkı tarayıcında açılır." : u.Muzik?.Not ?? "Seçince şarkı araman o uygulamaya göre çalışır."; spotify.IsVisible = u.Muzik?.Kimlik == MuzikUygulamasi.Spotify; }
        var muzikler = MuzikBilgisi.Hepsi.Select(b => (b.Ad, b.Kimlik.ToString())).ToList();
        if (u.Muzik is null) muzikler.Insert(0, ("Seç", ""));
        Liste("Kullandığın", muzikler, a.MuzikUygulamasi ?? "", v => { a.MuzikUygulamasi = v.Length > 0 ? v : null; MuzikYaz(); });
        p.Children.Add(muzikNotu); p.Children.Add(spotify);
        MuzikYaz();

        Baslik("Şarkı kısayolları");
        Not("Yalnızca çalan şarkının sesini değiştirir, genel ses ve oyunun sesi aynı kalır. Şarkı tarayıcıda çalıyorsa tarayıcının tamamının sesi değişir.");
        if (X11Servisi.Wayland) Not("Wayland'da tuşu uygulama alamaz. Sistem ayarlarındaki klavye kısayollarına şu komutları ekle:\nkada --sarki-kis\nkada --sarki-ac\nkada --sarki-seviye 20\nkada --sarki-durdur\nkada --sarki-sonraki\nkada --sarki-onceki");
        else { Not("Atadığın tuş başka uygulamalara gitmez, oyunda kullanmadığın bir tuş seç."); p.Children.Add(TuslariKur(u, ada, Degistir)); }
        Liste("Her basışta", [.. SarkiKisayollari.Adimlar.Select(x => ($"%{x}", $"{x}"))], $"{a.SarkiAdimi}", v => a.SarkiAdimi = int.Parse(v));

        Baslik("Yapay zekâ");
        var yz = p.Children[^1]; _yzBolumu = yz;
        var ayrinti = new StackPanel { Spacing = 8 };
        void AyrintiKur()
        {
            ayrinti.Children.Clear();
            if (u.Sohbet.Bilgi is not { } b) return;
            var durum = new TextBlock { TextWrapping = TextWrapping.Wrap };
            var kutu = new TextBox { PasswordChar = '•', PlaceholderText = "API anahtarı" };
            _anahtarKutusu = kutu;
            AutomationProperties.SetName(kutu, $"{b.Ad} API anahtarı");
            var kaydet = new Button { Content = "Kaydet", Margin = new(8, 0, 0, 0) };
            void Yaz() { var v = AnahtarKasasi.Oku(b.Kimlik) is not null; durum.Text = v ? $"{b.Ad} API anahtarın kayıtlı, sekme hazır." : $"{b.Ad} API anahtarını yapıştır."; kaydet.Content = v && string.IsNullOrEmpty(kutu.Text) ? "Sil" : "Kaydet"; }
            kutu.TextChanged += (_, _) => Yaz();
            void Kaydet()
            {
                if (string.IsNullOrEmpty(kutu.Text) && AnahtarKasasi.Oku(b.Kimlik) is null) return;
                try { AnahtarKasasi.Yaz(b.Kimlik, kutu.Text); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Gunluk.Yaz("API anahtarı", e); durum.Text = "Anahtar kaydedilemedi."; return; }
                kutu.Text = "";
                Yaz();
            }
            kaydet.Click += (_, _) => Kaydet();
            kutu.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter && !string.IsNullOrEmpty(kutu.Text)) { e.Handled = true; Kaydet(); } };
            DockPanel.SetDock(kaydet, Dock.Right);
            var al = new Button { Content = "Anahtar al" };
            al.Click += (_, _) => Komut.Ac(b.AnahtarAdresi);
            ayrinti.Children.AddRange([durum, new DockPanel { Children = { kaydet, kutu } }, al]);
            ayrinti.Children.Add(new TextBlock { FontSize = 12, Foreground = Renkler.Soluk, TextWrapping = TextWrapping.Wrap, Text = "Kullanım, anahtarın ait olduğu hesaptan ücretlendirilir. Anahtar yalnızca bu bilgisayarda, senin hesabının okuyabildiği bir dosyada saklanır." + (b.Kimlik == Saglayici.Gemini ? " Gemini burada web'de arama yapmaz, güncel haberleri bilmeyebilir." : "") });
            var eski = p; p = ayrinti;
            Liste("Model", [.. b.Modeller], a.YzModelleri.GetValueOrDefault(b.Kimlik.ToString()) ?? b.VarsayilanModel, v => a.YzModelleri[b.Kimlik.ToString()] = v);
            p = eski;
            Yaz();
        }
        var secenekler = SaglayiciBilgisi.Hepsi.Select(b => (b.Ad, b.Kimlik.ToString())).ToList();
        if (u.Sohbet.Bilgi is null) secenekler.Insert(0, ("Seç", ""));
        Liste("Kullanılacak", secenekler, a.YapayZeka ?? "", v => { a.YapayZeka = v.Length > 0 ? v : null; AyrintiKur(); });
        p.Children.Add(ayrinti);
        AyrintiKur();

        Not($"\nKADA {Uygulama.Surum}");
    }

    Control SpotifyKur(Uygulama u, Action<Action> degistir)
    {
        CancellationTokenSource? giris = null;
        var durum = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var kutu = new TextBox { PlaceholderText = "Client ID", Text = u.Ayarlar.SpotifyKimligi };
        AutomationProperties.SetName(kutu, "Spotify Client ID");
        var donus = new TextBox { Text = SpotifyServisi.Donus, IsReadOnly = true };
        AutomationProperties.SetName(donus, "Redirect URI");
        var sayfa = new Button { Content = "Spotify geliştirici sayfasını aç" };
        sayfa.Click += (_, _) => Komut.Ac(SpotifyServisi.UygulamaSayfasi);
        var bagla = new Button();
        var kurulum = new StackPanel { Spacing = 8, Children = {
            new TextBlock { FontSize = 12, Foreground = Renkler.Soluk, TextWrapping = TextWrapping.Wrap, Text = "1. Spotify'ın geliştirici sayfasında kendi hesabınla bir uygulama oluştur (Create app), Web API'yi işaretle.\n2. Redirect URI kutusuna alttaki adresi yapıştır.\n3. Oluşan Client ID'yi buraya yapıştırıp bağlan." }, sayfa, donus, kutu } };
        void Yaz(string? not = null)
        {
            var bagli = u.Spotify.Bagli;
            kurulum.IsVisible = !bagli;
            durum.Text = not ?? (bagli ? "Spotify bağlı. Sonuçlar KADA'da çıkar, seçtiğin şarkı Spotify'da hemen çalar." : "İstersen bir kez bağla: sonuçlar KADA'da çıkar ve seçtiğin şarkı Spotify'da hemen çalar.");
            bagla.Content = giris is not null ? "Vazgeç" : bagli ? "Bağlantıyı kaldır" : "Spotify'a bağlan";
            bagla.IsEnabled = bagli || giris is not null || SpotifyCevap.UygulamaKimligi(kutu.Text?.Trim());
        }
        kutu.TextChanged += (_, _) => Yaz();
        bagla.Click += async (_, _) =>
        {
            if (giris is not null) { giris.Cancel(); return; }
            if (u.Spotify.Bagli) { u.Spotify.Cik(); Yaz(); return; }
            degistir(() => u.Ayarlar.SpotifyKimligi = kutu.Text?.Trim());
            using var iptal = giris = new(TimeSpan.FromMinutes(5));
            Yaz("Tarayıcında açılan Spotify sayfasında izin ver.");
            string? not = null;
            try { not = await u.Spotify.BaglanAsync(iptal.Token) ? null : "Spotify bağlanmadı."; }
            catch (OperationCanceledException) { }
            catch (SpotifyHatasi e) { Gunluk.Yaz($"Spotify girişi: {e.Message}"); not = e.Tur == SpotifyHata.Baglanti ? e.Yazi : "Bağlanamadı. Client ID'yi ve Redirect URI'yi kontrol et."; }
            giris = null;
            Yaz(not);
        };
        Closed += (_, _) => giris?.Cancel();
        Yaz();
        return new StackPanel { Spacing = 8, Children = { durum, kurulum, bagla,
            new TextBlock { FontSize = 12, Foreground = Renkler.Soluk, TextWrapping = TextWrapping.Wrap, Text = "Spotify bu yolu yalnızca Premium hesaplara açıyor ve her uygulamayı en çok 5 kişiyle sınırlıyor; bu yüzden herkes kendi kimliğini alıyor." } } };
    }

    Control TuslariKur(Uygulama u, AdaPenceresi ada, Action<Action> degistir)
    {
        var a = u.Ayarlar;
        SarkiIsi? beklenen = null;
        var govde = new StackPanel { Spacing = 6 };
        var not = new TextBlock { FontSize = 12, Foreground = Renkler.Soluk, TextWrapping = TextWrapping.Wrap };
        var dugmeler = new Dictionary<SarkiIsi, (Button Tus, Button Sil)>();
        void Yaz()
        {
            foreach (var (i, (tus, sil)) in dugmeler)
            {
                tus.Content = beklenen == i ? "Tuşa bas…" : a.SarkiTuslari.GetValueOrDefault(i.ToString()) ?? "Tuş ata";
                sil.IsEnabled = a.SarkiTuslari.ContainsKey(i.ToString());
            }
            if (beklenen is not null) { not.Text = "Kullanmak istediğin tuşa bas. Vazgeçmek için Esc."; return; }
            var alinmayan = a.SarkiTuslari.Values.Intersect(u.X11.Alinamayan).ToList();
            not.Text = alinmayan.Count > 0 ? $"{string.Join(", ", alinmayan)} tuşunu başka bir uygulama kullanıyor, farklı bir tane seç." : "";
        }
        void Bitir() { if (beklenen is null) return; beklenen = null; ada.TuslariBeklet(false); Yaz(); }
        foreach (var (i, ad) in SarkiKisayollari.Hepsi)
        {
            var g = new Grid { ColumnDefinitions = new("*,Auto,150,Auto"), ColumnSpacing = 8 };
            void Koy(Control c, int s) { Grid.SetColumn(c, s); g.Children.Add(c); }
            Koy(new TextBlock { Text = ad, VerticalAlignment = VerticalAlignment.Center }, 0);
            if (SarkiKisayollari.SeviyeNo(i) is { } n)
            {
                var d = Enumerable.Range(0, 21).Select(x => x * 5).Append(a.SarkiSeviyeleri[n]).Distinct().Order().ToList();
                var c = new ComboBox { ItemsSource = d.Select(y => $"%{y}").ToList(), SelectedIndex = d.IndexOf(a.SarkiSeviyeleri[n]), Width = 90 };
                AutomationProperties.SetName(c, ad + " ses düzeyi");
                c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) degistir(() => a.SarkiSeviyeleri[n] = d[c.SelectedIndex]); };
                Koy(c, 1);
            }
            var tus = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
            AutomationProperties.SetName(tus, ad + " kısayolu");
            tus.Click += (_, _) => { var ayni = beklenen == i; Bitir(); if (ayni) return; beklenen = i; ada.TuslariBeklet(true); Yaz(); };
            var sil = new Button { Content = "Sil" };
            AutomationProperties.SetName(sil, ad + " kısayolunu sil");
            sil.Click += (_, _) => { Bitir(); degistir(() => a.SarkiTusuAta(i, null)); Yaz(); };
            dugmeler[i] = (tus, sil);
            Koy(tus, 2); Koy(sil, 3);
            govde.Children.Add(g);
        }
        govde.Children.Add(not);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (beklenen is not { } b) return;
            e.Handled = true;
            if (e.Key == Avalonia.Input.Key.Escape) { Bitir(); return; }
            if (Kisayol.TusAdi(e.Key.ToString()) is not { } ad) return; // Ctrl, Alt gibi yardımcı tuşlar tek başına beklenir.
            bool Var(Avalonia.Input.KeyModifiers k) => (e.KeyModifiers & k) != 0;
            var k = new Kisayol(Var(Avalonia.Input.KeyModifiers.Control), Var(Avalonia.Input.KeyModifiers.Alt), Var(Avalonia.Input.KeyModifiers.Shift), Var(Avalonia.Input.KeyModifiers.Meta), ad);
            if (k.Engel() is { } engel) { not.Text = engel; return; }
            if (k.ToString() == a.Kisayol || k.ToString() == a.MikrofonKisayolu) { not.Text = $"{k} zaten KADA'nın başka bir işinde."; return; }
            a.SarkiTusuAta(b, k.ToString());
            Bitir(); degistir(() => { }); Yaz();
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        void Baglandi() => Avalonia.Threading.Dispatcher.UIThread.Post(Yaz);
        u.X11.KisayollarBaglandi += Baglandi;
        Deactivated += (_, _) => Bitir();
        Closed += (_, _) => { Bitir(); u.X11.KisayollarBaglandi -= Baglandi; };
        Yaz();
        return govde;
    }
}
