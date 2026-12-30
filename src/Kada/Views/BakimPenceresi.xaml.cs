using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Kada.Core;
using Kada.Services;

namespace Kada.Views;

/// <summary>Bakım taramasının sonuçları. Yalnızca gösterir; satırlardaki tek düğme Dosya Gezgini'ni açar.</summary>
public partial class BakimPenceresi : Window
{
    CancellationTokenSource? _iptal;
    string? _durdurmaNedeni;

    public BakimPenceresi()
    {
        InitializeComponent();
        Durum.Text = "Gereksiz dosyaları, Windows'la açılan programları ve diski dolduranları bulur. Birkaç dakika sürebilir.";
        Closed += (_, _) => _iptal?.Cancel();
    }

    /// <summary>Oyun öne geçince diski ona bırakır.</summary>
    public void Durdur(string neden) { if (_iptal is null) return; _durdurmaNedeni = neden; _iptal.Cancel(); }

    async void TaraTikla(object s, RoutedEventArgs e)
    {
        if (_iptal is not null) { Durdur("Tarama durduruldu."); return; }
        using var iptal = _iptal = new();
        _durdurmaNedeni = null;
        TaraDugme.Content = "Durdur";
        Ilerleme.Visibility = Visibility.Visible;
        Bolumler.Visibility = Visibility.Collapsed;
        try
        {
            if (await Task.Run(BakimServisi.OyunAcik)) { Durum.Text = "Şu an bir oyun açık. Oyunu kapatınca tara, yoksa oyunu yavaşlatabilir."; return; }
            var sonuc = await BakimServisi.TaraAsync(new Progress<string>(m => { if (_iptal == iptal && !iptal.IsCancellationRequested) Durum.Text = m; }), iptal.Token);
            Yaz(sonuc);
        }
        catch (OperationCanceledException) { Durum.Text = _durdurmaNedeni ?? "Tarama durduruldu."; }
        catch (Exception h) { Gunluk.Yaz("Bakım taraması", h); Durum.Text = "Tarama tamamlanamadı. Hata KADA'nın günlüğüne yazıldı."; }
        finally { _iptal = null; TaraDugme.Content = "Yeniden tara"; Ilerleme.Visibility = Visibility.Collapsed; }
    }

    internal void Yaz(BakimSonucu s)
    {
        var guvenli = s.Gereksiz.Where(g => g.Guvenli).Sum(g => g.Boyut ?? 0);
        var acik = s.Acilis.Count(a => a.Acik);
        var kapanabilir = s.Acilis.Count(a => a.Acik && a.Oneri == AcilisOneri.Kapatabilirsin);
        Durum.Text = $"Yaklaşık {Bicim.Boyut(guvenli)} rahatça temizlenebilir. Windows'la açılan {acik} programdan {kapanabilir} tanesi kapatılabilir.";
        GereksizBaslik.Header = "Gereksiz dosyalar"; AcilisBaslik.Header = "Açılış programları"; DiskBaslik.Header = "Diski dolduranlar";

        GereksizListesi.Children.Clear();
        foreach (var (baslik, grup) in new[] { ("Rahatça temizlenebilir", true), ("Sana kalmış", false) })
        {
            var satirlar = s.Gereksiz.Where(g => g.Guvenli == grup).OrderByDescending(g => g.Boyut ?? 0).ToList();
            if (satirlar.Count == 0) continue;
            Baslik(GereksizListesi, baslik);
            foreach (var g in satirlar) Satir(GereksizListesi, g.Ad, g.Aciklama, g.Boyut is { } b ? Bicim.Boyut(b) : "Ölçülemedi", g.Yer);
        }
        if (s.Gereksiz.Count == 0) Not(GereksizListesi, "Gereksiz dosya bulunamadı.");

        AcilisListesi.Children.Clear();
        foreach (var (baslik, durum) in new[] { ("Şu an Windows'la açılıyor", true), ("Zaten kapalı", false) })
        {
            var satirlar = s.Acilis.Where(a => a.Acik == durum).ToList();
            if (satirlar.Count == 0) continue;
            Baslik(AcilisListesi, baslik);
            foreach (var a in satirlar)
                Satir(AcilisListesi, a.Ad, string.Join(". ", new[] { a.Sirket.TrimEnd('.'), a.Neden }.Where(x => x.Length > 0)), a.Oneri switch
                {
                    AcilisOneri.Kapatabilirsin => durum ? "Kapatabilirsin" : "Kapalı kalabilir", AcilisOneri.SanaKalmis => "Sana kalmış",
                    AcilisOneri.AcikKalsin => "Açık kalsın", AcilisOneri.Kilitli => "Kilitli", _ => "Bilmiyorum"
                }, a.Dosya);
        }
        if (s.Acilis.Count == 0) Not(AcilisListesi, "Windows'la açılan program bulunamadı.");

        DiskListesi.Children.Clear();
        var d = s.Disk;
        var oyunlar = d.Klasorler.Where(k => k.Tur == KlasorTuru.Oyun).ToList();
        var digerleri = d.Klasorler.Where(k => k.Tur != KlasorTuru.Oyun).ToList();
        if (oyunlar.Count > 0) { Baslik(DiskListesi, "Oyunlar"); foreach (var k in oyunlar) Satir(DiskListesi, k.Ad, k.Yol, Bicim.Boyut(k.Boyut), k.Yol); }
        if (digerleri.Count > 0)
        {
            Baslik(DiskListesi, "En büyük klasörler");
            foreach (var k in digerleri)
                Satir(DiskListesi, k.Ad, (k.Tur switch { KlasorTuru.Program => "Program. ", KlasorTuru.ProgramVerisi => "Program verisi, elle silme. ", _ => "" }) + k.Yol, Bicim.Boyut(k.Boyut), k.Yol);
        }
        if (d.Dosyalar.Count > 0) { Baslik(DiskListesi, "500 MB'tan büyük dosyalar"); foreach (var f in d.Dosyalar) DosyaYaz(f); }
        if (d.IndirilenSayisi > 0)
        {
            Baslik(DiskListesi, $"İndirilenlerde 90 günden eski: {d.IndirilenSayisi} dosya, {Bicim.Boyut(d.IndirilenBoyutu)}");
            foreach (var f in d.Indirilenler) DosyaYaz(f);
            if (d.IndirilenSayisi > d.Indirilenler.Count) Not(DiskListesi, $"En büyük {d.Indirilenler.Count} dosya gösteriliyor.");
        }
        if (DiskListesi.Children.Count == 0) Not(DiskListesi, "1 GB'tan büyük klasör ya da 500 MB'tan büyük dosya bulunamadı.");
        Not(DiskListesi, "Windows'un kendi klasörü listelenmez." + (d.Okunamayan > 0 ? $" İzin olmadığı için {d.Okunamayan} klasöre bakılamadı, boyutlar bu yüzden biraz eksik olabilir." : ""));
        Bolumler.Visibility = Visibility.Visible;
    }

    void DosyaYaz(DosyaSatiri f) => Satir(DiskListesi, System.IO.Path.GetFileName(f.Yol), $"{f.Tarih:dd.MM.yyyy}. {f.Yol}", Bicim.Boyut(f.Boyut), f.Yol);

    static void Baslik(Panel p, string metin) => p.Children.Add(new TextBlock { Text = metin, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new(0, p.Children.Count == 0 ? 4 : 20, 0, 6) });
    static void Not(Panel p, string metin) => p.Children.Add(new TextBlock { Text = metin, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new(0, 10, 0, 0) });

    static void Satir(Panel p, string ad, string aciklama, string deger, string? yer)
    {
        var g = new Grid { MinHeight = 50 };
        g.ColumnDefinitions.Add(new()); g.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new() { Width = new(92) });
        var sol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 6, 16, 6) };
        sol.Children.Add(new TextBlock { Text = ad, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = ad.Length > 50 ? ad : null });
        sol.Children.Add(new TextBlock { Text = aciklama, FontSize = 12, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = aciklama });
        g.Children.Add(sol);
        var sag = new TextBlock { Text = deger, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };
        Grid.SetColumn(sag, 1); g.Children.Add(sag);
        if (yer is not null)
        {
            var d = new Button { Content = "Göster", FontSize = 12, Padding = new(10, 4, 10, 4), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(d, ad + " konumunu göster");
            d.Click += (_, _) => BakimServisi.Goster(yer);
            Grid.SetColumn(d, 2); g.Children.Add(d);
        }
        p.Children.Add(new Border { Child = g, BorderThickness = new(0, 0, 0, 1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)) });
    }

    internal void Onizle(string klasor)
    {
        const long gb = 1L << 30, mb = 1L << 20;
        void Cek(string ad) { UpdateLayout(); AdaPenceresi.GoruntuKaydet(this, ActualWidth, ActualHeight, System.IO.Path.Combine(klasor, ad + ".png")); }
        Yaz(new([new("Eski geçici dosyalar", "Programların bıraktığı, 7 günden eski dosyalar", 2 * gb, true, @"C:\"), new("Chrome önbelleği", "Site resimleri ve dosyaları. Şifreler ve oturumlar bunun içinde değil", 1200 * mb, true, @"C:\"),
                new("Geri dönüşüm kutusu", "Sildiğin dosyalar. Boşaltılırsa geri gelmez", 700 * mb, false, @"C:\"), new("Eski Windows sürümü", "Silinirse önceki sürüme dönülemez. Windows'un kendi sayfasından silinir", null, false, "ms-settings:storagesense")],
            [new("Steam", "Valve Corporation", true, false, AcilisOneri.Kapatabilirsin, "Oyun açınca kendisi açılır", @"C:\"), new("Riot Vanguard", "Riot Games, Inc.", true, true, AcilisOneri.Kilitli, "Oyun koruması, dokunulmaz", @"C:\"), new("Discord", "Discord Inc.", false, false, AcilisOneri.Kapatabilirsin, "İstediğinde kendin açabilirsin", null)],
            new([new(@"C:\Program Files (x86)\Steam\steamapps\common\Örnek Oyun", "Örnek Oyun", KlasorTuru.Oyun, 62 * gb), new(@"C:\Users\ornek\AppData\Local\Packages", "Packages", KlasorTuru.ProgramVerisi, 9 * gb), new(@"C:\Users\ornek\Downloads", "Downloads", KlasorTuru.Klasor, 21 * gb)],
                [new(@"C:\Users\ornek\Downloads\cok uzun adi olan bir kurulum dosyasi deneme surumu 2026.iso", 6 * gb, new(2026, 3, 4))], [new(@"C:\Users\ornek\Downloads\eski.zip", 300 * mb, new(2026, 2, 1))], 41, 5 * gb, 12)));
        for (var i = 0; i < 3; i++) { Bolumler.SelectedIndex = i; Cek($"11-bakim-{i + 1}"); }
    }
}
