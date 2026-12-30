using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Kada.Core;
using Kada.Services;

namespace Kada.Views;

/// <summary>Pano geçmişi, dosya rafı ve araçlar (ekran görüntüsü, mikrofon).</summary>
public partial class AdaPenceresi
{
    static readonly Color Turuncu = Color.FromRgb(255, 159, 10);

    bool _dosyaSurukleniyor, _bizden;
    bool? _mikrofonSessiz;
    IReadOnlyList<string> _mikrofonKullanan = [], _kameraKullanan = [];

    void AraclariKur()
    {
        AllowDrop = true;
        DragEnter += DosyaUstunde;
        DragOver += DosyaUstunde;
        DragLeave += (_, _) => { _kapama.Stop(); _kapama.Start(); };
        Drop += DosyaBirakildi;
        _u.Pano.Degisti += () => { if (_sekme == Sekme.Pano) PanoYaz(); };
        KontrolKur();
        KlavyeKur();
        BolumleriKur();
        YzKur();
    }

    // ---- Pano ----

    void PanoYaz()
    {
        PanoListesi.Children.Clear();
        var liste = _u.Pano.Gecmis.Ogeler;
        PanoNotu.Text = !_u.Ayarlar.PanoTut ? "Pano geçmişi ayarlardan kapatılmış" : liste.Count == 0 ? "Kopyaladıkların burada görünür" : "Kopyala: tıkla    Uygulamaya ya da klasöre bırak: sürükle";
        BosYazi(PanoNotu, liste.Count == 0);
        PanoTemizle.Visibility = liste.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var o in liste)
        {
            var izgara = new Grid { Width = 416, Height = o.Kucuk is not null ? 44 : 30 };
            if (o.Kucuk is BitmapSource k)
                izgara.Children.Add(new Border { Width = 60, Height = 36, CornerRadius = new(6), HorizontalAlignment = HorizontalAlignment.Left, Background = new ImageBrush(k) { Stretch = Stretch.UniformToFill } });
            else izgara.Children.Add(new Simge { Text = o.Tur == PanoTuru.Metin ? "\uE8D2" : "\uE8A5", VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left });
            izgara.Children.Add(new TextBlock { Text = o.Ozet, Margin = new(o.Kucuk is null ? 26 : 72, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var d = new Button { Content = izgara, Height = izgara.Height + 2, Tag = "10" };
            AutomationProperties.SetName(d, "Kopyala: " + o.Ozet);
            d.Click += (_, _) =>
            {
                var oldu = _u.Pano.Kopyala(o);
                Kapat();
                Bildir(oldu ? new("\uE8C8", "Kopyalandı", "Ctrl+V", 2, Colors.White) : new("\uE783", "Kopyalanamadı", "", 3, Kirmizi));
            };
            Suruklenir(d, () => PanodanSurukle(d, o));
            PanoListesi.Children.Add(d);
        }
    }

    void Suruklenir(Button d, Action basla)
    {
        Point? basilan = null;
        d.PreviewMouseLeftButtonDown += (_, e) => basilan = e.GetPosition(this);
        d.PreviewMouseLeftButtonUp += (_, _) => basilan = null;
        d.PreviewMouseMove += (_, e) =>
        {
            if (basilan is not { } b || e.LeftButton != MouseButtonState.Pressed) return;
            var fark = e.GetPosition(this) - b;
            if (Math.Abs(fark.X) < 6 && Math.Abs(fark.Y) < 6) return;
            basilan = null; e.Handled = true;
            basla();
        };
    }

    void PanodanSurukle(Button d, PanoOgesi o)
    {
        d.ReleaseMouseCapture();
        _bizden = true;
        SuruklemeResmi? resim = null;
        try
        {
            var veri = _u.Pano.SuruklemeVerisi(o);
            if (o.Kucuk is BitmapSource k) { resim = new(k); d.GiveFeedback += resim.Izle; }
            // Taşımaya izin verilmez: panodaki dosyanın aslı yerinde kalır.
            DragDrop.DoDragDrop(d, veri, DragDropEffects.Copy | DragDropEffects.Link);
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException)
        {
            Gunluk.Yaz("Panodan sürükleme", e);
            Bildir(new("\uE783", "Sürüklenemedi", "", 3, Kirmizi));
        }
        finally
        {
            if (resim is not null) { d.GiveFeedback -= resim.Izle; resim.Close(); }
            _bizden = false; _kapama.Stop(); _kapama.Start();
        }
    }

    static void BosYazi(TextBlock t, bool bos)
    {
        t.HorizontalAlignment = bos ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        t.VerticalAlignment = bos ? VerticalAlignment.Center : VerticalAlignment.Bottom;
    }

    void PanoTemizleTikla(object s, RoutedEventArgs e) => _u.Pano.Temizle();

    // ---- Dosya rafı ----

    void DosyaUstunde(object s, DragEventArgs e)
    {
        e.Handled = true;
        // Dosyaya dokunulmaz, yalnızca yeri hatırlanır.
        e.Effects = _bizden || !e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.None
            : (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : e.AllowedEffects & DragDropEffects.Copy;
        _kapama.Stop();
        _dosyaSurukleniyor = true;
        if (e.Effects == DragDropEffects.None || (_acik && _sekme == Sekme.Raf)) return;
        _acma.Stop();
        YaziyiBirak(false);
        if (_acik) SayfaSec(Sekme.Raf); else Ac(Sekme.Raf);
    }

    void DosyaBirakildi(object s, DragEventArgs e)
    {
        e.Handled = true;
        if (_bizden || e.Data.GetData(DataFormats.FileDrop) is not string[] d) { e.Effects = DragDropEffects.None; return; }
        // Kaynak uygulamaya "taşındı" denirse dosyayı silebilir.
        e.Effects &= DragDropEffects.Link | DragDropEffects.Copy;
        _u.Ayarlar.Raf = [.. d.Concat(_u.Ayarlar.Raf)];
        _u.Ayarlar.Duzelt();
        _u.Kaydet();
        RafYaz();
        _kapama.Start();
    }

    static bool YolVar(string y) => File.Exists(y) || Directory.Exists(y);

    void RafYaz()
    {
        RafListesi.Children.Clear();
        var liste = _u.Ayarlar.Raf;
        RafNotu.Text = liste.Count == 0 ? "Dosyaları sürükleyip buraya bırak" : "Aç: tıkla    Taşı: sürükle    Raftan çıkar: sağ tık";
        BosYazi(RafNotu, liste.Count == 0);
        RafTemizle.Visibility = liste.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var yol in liste)
        {
            var ad = Path.GetFileName(yol.TrimEnd('\\')) is { Length: > 0 } a ? a : yol;
            var ic = new StackPanel { Width = 76 };
            if (PencereServisi.DosyaSimgesi(yol) is { } simge) ic.Children.Add(new Image { Source = simge, Width = 28, Height = 28 });
            else ic.Children.Add(new Simge { Text = "\uE8A5", FontSize = 24, Height = 28 });
            ic.Children.Add(new TextBlock { Text = ad, FontSize = 11, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(0, 3, 0, 0) });
            var d = new Button { Content = ic, Width = 84, Height = 56, Margin = new(0, 0, 4, 4), Tag = "10", ToolTip = ad };
            AutomationProperties.SetName(d, ad);
            Suruklenir(d, () => RaftanSurukle(d, yol));
            d.Click += (_, _) => DosyaAc(yol);
            d.MouseRightButtonUp += (_, e) => { e.Handled = true; RaftanCikar(yol); };
            RafListesi.Children.Add(d);
        }
    }

    void RaftanSurukle(Button d, string yol)
    {
        if (!YolVar(yol)) { RaftanCikar(yol); return; }
        d.ReleaseMouseCapture();
        _bizden = true;
        try
        {
            var veri = new DataObject();
            veri.SetFileDropList([yol]);
            var sonuc = DragDrop.DoDragDrop(d, veri, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
            if (sonuc != DragDropEffects.None || !YolVar(yol)) RaftanCikar(yol);
        }
        catch (System.Runtime.InteropServices.COMException e) { Gunluk.Yaz("Raftan sürükleme", e); }
        finally { _bizden = false; _kapama.Stop(); _kapama.Start(); }
    }

    void RaftanCikar(string yol) { _u.Ayarlar.Raf.Remove(yol); _u.Kaydet(); RafYaz(); }
    void RafTemizleTikla(object s, RoutedEventArgs e) { _u.Ayarlar.Raf.Clear(); _u.Kaydet(); RafYaz(); }

    /// <summary>Taşınmış ya da silinmiş dosyaları raftan düşürür. Ağ yolları bekletebileceği için arka planda bakılır.</summary>
    async Task RafYenileAsync()
    {
        RafYaz();
        var liste = _u.Ayarlar.Raf.ToArray();
        var olmayan = await Task.Run(() => liste.Where(y => !YolVar(y)).ToArray());
        if (olmayan.Length == 0 || _u.Ayarlar.Raf.RemoveAll(olmayan.Contains) == 0) return;
        _u.Kaydet(); RafYaz();
    }

    void DosyaAc(string yol)
    {
        try { Process.Start(new ProcessStartInfo(yol) { UseShellExecute = true })?.Dispose(); Kapat(); }
        catch (Win32Exception e) { Gunluk.Yaz("Dosya açılamadı", e); Kapat(); Bildir(new("\uE783", "Dosya açılamadı", "", 3, Kirmizi)); }
    }

    // ---- Ekran görüntüsü ----

    async void AlanGoruntusu()
    {
        Kapat();
        await Task.Delay(350); // Kada kapanışını bitirsin, görüntüde açık kalmasın.
        if (!EkranGoruntusu.AlanSec()) Bildir(new("\uE783", "Alan seçici açılamadı", "", 3, Kirmizi));
    }

    async void TamEkranGoruntusu()
    {
        Kapat();
        try
        {
            BitmapSource r;
            AnindaOtur(); // Kada küçülmüş halde geri gelsin; yoksa imleç üstünde kalıp onu yeniden açar.
            Hide(); _cam?.Goster(false);
            try
            {
                EkranGoruntusu.DwmFlush();
                await Task.Delay(120);
                r = EkranGoruntusu.Al(MonitorAlani);
            }
            finally { Yenile(); }
            await Task.Run(() => EkranGoruntusu.Kaydet(r));
            var panoda = true;
            try { Clipboard.SetImage(r); } catch (System.Runtime.InteropServices.ExternalException) { panoda = false; }
            Bildir(new("\uE722", panoda ? "Kaydedildi ve kopyalandı" : "Resimler'e kaydedildi", "", 3, Colors.White));
        }
        catch (Exception ex) { Gunluk.Yaz("Ekran görüntüsü", ex); Bildir(new("\uE783", "Ekran görüntüsü alınamadı", "", 3, Kirmizi)); }
    }

    // ---- Mikrofon ve kamera ----

    void MikrofonDegistir()
    {
        _mikrofonSessiz = MikrofonServisi.Degistir();
        MikrofonYaz();
        // Kısayolla değiştirince sonuç hemen görünsün; sıradaki uyarılar beklesin.
        if (!_acik) Goster(_mikrofonSessiz switch
        {
            true => new("\uF781", "Mikrofon kapatıldı", "", 2, Kirmizi),
            false => new("\uE720", "Mikrofon açık", "", 2, Yesil),
            _ => new("\uE720", "Mikrofon bulunamadı", "", 2, Colors.White)
        });
    }

    public void GizlilikDegisti(IReadOnlyList<string> mikrofon, IReadOnlyList<string> kamera)
    {
        var (yeniM, yeniK) = (mikrofon.Except(_mikrofonKullanan).FirstOrDefault(), kamera.Except(_kameraKullanan).FirstOrDefault());
        (_mikrofonKullanan, _kameraKullanan) = (mikrofon, kamera);
        if (mikrofon.Count > 0) _mikrofonSessiz = MikrofonServisi.Sessiz();
        MikrofonYaz();
        if (!_u.Ayarlar.GizlilikGoster) return;
        if (yeniK is not null) Bildir(new("\uE722", $"Kamera açıldı: {yeniK}", "", 3, Yesil));
        if (yeniM is not null) Bildir(new("\uE720", $"Mikrofon açıldı: {yeniM}", "", 3, Turuncu));
    }

    void MikrofonOku() { _mikrofonSessiz = MikrofonServisi.Sessiz(); MikrofonYaz(); }

    void MikrofonYaz()
    {
        var goster = _u.Ayarlar.GizlilikGoster;
        NoktaMikrofon.Visibility = goster && _mikrofonKullanan.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NoktaMikrofon.Fill = new SolidColorBrush(_mikrofonSessiz == true ? Kirmizi : Turuncu);
        NoktaKamera.Visibility = goster && _kameraKullanan.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var kapali = _mikrofonSessiz == true;
        var kucuk = (StackPanel)_mikrofonDugme.Content;
        ((Simge)((Border)kucuk.Children[0]).Child).Text = kapali ? "\uF781" : "\uE720";
        ((TextBlock)kucuk.Children[1]).Text = _mikrofonSessiz switch { true => "Mikrofon kapalı", false => "Mikrofon", _ => "Mikrofon yok" };
        Isaretle(_mikrofonDugme, kapali, Kirmizi);
        _mikrofonDugme.IsEnabled = _mikrofonSessiz is not null;
        var parca = new List<string>();
        if (_mikrofonKullanan.Count > 0) parca.Add("Mikrofonu kullanan: " + string.Join(", ", _mikrofonKullanan));
        if (_kameraKullanan.Count > 0) parca.Add("Kamerayı kullanan: " + string.Join(", ", _kameraKullanan));
        AracNotu.Text = string.Join("   ·   ", parca);
        AracNotu.Visibility = parca.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
