using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Kada.Core;
using Kada.Linux;

namespace Kada.Arayuz;

public sealed partial class AdaPenceresi
{
    readonly PanoGecmisi _gecmis = new();
    readonly StackPanel _panoListesi = new();
    readonly WrapPanel _raf = new();
    readonly TextBlock _panoNotu = Kur.Yazi(renk: Renkler.Soluk);
    Action<bool> _panoSecici = null!;
    Dugme _panoTemizle = null!;
    Control _panoKaydir = null!;
    bool _rafSecili, _panoOkunuyor;

    Control PanoSayfasi()
    {
        var s = Secici("Kopyalanan", "Dosya rafı", v => { _rafSecili = v; PanoYaz(); }, out _panoSecici);
        _panoKaydir = Kur.Kaydir(Kur.Ust(_panoListesi, _raf)); _panoKaydir.MaxHeight = 190;
        _panoTemizle = Kur.Hap("Temizle", () => { if (_rafSecili) { _u.Ayarlar.Raf.Clear(); _u.Kaydet(); } else _gecmis.Temizle(); PanoYaz(); });
        var alt = new Grid { Height = 28, Children = { _panoNotu, _panoTemizle.Yer(HorizontalAlignment.Right) } };
        return Kur.Dizi(Orientation.Vertical, 8, s, _panoKaydir, alt);
    }

    void RafGoster() { _rafSecili = true; if (Acik) SayfaAc(Sayfa.Pano); }

    async Task PanoOkuAsync()
    {
        if (!_u.Ayarlar.PanoTut || _panoOkunuyor || Clipboard is not { } p) return;
        _panoOkunuyor = true;
        try
        {
            await Task.Delay(120); // Kopyalayan uygulama biçimleri hazırlasın.
            using var veri = await p.TryGetDataAsync();
            if (veri is null) return;
            // KeePassXC, Bitwarden gibi parola yöneticileri gizli içeriği böyle işaretler.
            if (veri.Formats.Any(f => f.Identifier.Contains("passwordManagerHint", StringComparison.OrdinalIgnoreCase))) return;
            PanoOgesi? o = null;
            if (veri.Contains(DataFormat.File)) o = PanoGecmisi.Dosyalar([.. (await veri.TryGetFilesAsync() ?? []).Select(f => f.Path.LocalPath)]);
            else if (veri.Contains(DataFormat.Text)) o = PanoGecmisi.Metin(await veri.TryGetTextAsync());
            else if (veri.Contains(DataFormat.Bitmap) && await veri.TryGetBitmapAsync() is { } b)
            {
                using var m = new MemoryStream();
                b.Save(m, PngBitmapEncoderOptions.Default);
                o = new(PanoTuru.Resim, "r:" + Convert.ToHexString(SHA1.HashData(m.ToArray())), $"Resim {b.PixelSize.Width} × {b.PixelSize.Height}", b);
            }
            if (o is null) return;
            _gecmis.Ekle(o);
            if (Acik && _sayfa == Sayfa.Pano) PanoYaz();
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or TimeoutException or ArgumentException or NotSupportedException) { Gunluk.Yaz($"Pano okunamadı: {e.GetType().Name}"); }
        finally { _panoOkunuyor = false; }
    }

    void PanoYaz()
    {
        if (_panoTemizle is null) return;
        _panoSecici(_rafSecili);
        (_panoListesi.IsVisible, _raf.IsVisible) = (!_rafSecili, _rafSecili);
        _panoListesi.Children.Clear(); _raf.Children.Clear();
        if (_rafSecili)
        {
            foreach (var y in _u.Ayarlar.Raf)
            {
                var var_ = File.Exists(y) || Directory.Exists(y);
                Control ikon = new Simge(Directory.Exists(y) ? '\uE8B7' : '\uE8A5', 28) { Height = 40 };
                if (var_ && PanoGecmisi.ResimDosyasi(y)) { var k = new Border { Width = 56, Height = 40, CornerRadius = new(6), ClipToBounds = true, Background = Renkler.Hap }; ikon = k; _ = KucukAsync(k, y); }
                var d = new Dugme(Kur.Dizi(Orientation.Vertical, 5, ikon, Kur.Yazi(Path.GetFileName(y.TrimEnd('/')), 11).Yer(HorizontalAlignment.Center)).Yer(kenar: new(4, 0)), () => { Kapat(); Komut.Ac(y); }, y, 14) { Width = 86, Height = 78, Opacity = var_ ? 1 : 0.4, Surukle = b => SurukleAsync(b, new(PanoTuru.Dosya, "", "", new[] { y })) };
                _raf.Children.Add(Carpili(d, "Raftan çıkar", () => { _u.Ayarlar.Raf.Remove(y); _u.Kaydet(); PanoYaz(); }));
            }
            _panoNotu.Text = _u.Ayarlar.Raf.Count == 0 ? "Dosyaları adanın üstüne bırak" : "Sürükleyip çekebilirsin";
        }
        else
        {
            foreach (var o in _gecmis.Ogeler)
            {
                var ikon = o.Tur switch { PanoTuru.Metin => '\uE8D2', PanoTuru.Resim => '\uE722', _ => '\uE8A5' };
                var d = ListeSatiri(ikon, o.Ozet, "", () => _ = PanoyaKoyAsync(o));
                if (o is { Tur: PanoTuru.Resim, Icerik: Bitmap b }) { d.Height = 52; ((Panel)d.Child!).Children[0] = new Border { Width = 64, Height = 42, CornerRadius = new(6), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(8, 0, 0, 0), Child = new Image { Source = b, Stretch = Stretch.UniformToFill } }; ((Panel)d.Child!).Children[1].Margin = new(84, 0, 12, 0); }
                d.Surukle = e => SurukleAsync(e, o);
                _panoListesi.Children.Add(d);
            }
            _panoNotu.Text = !_u.Ayarlar.PanoTut ? "Pano geçmişi ayarlardan kapalı" : _gecmis.Ogeler.Count == 0 ? "Kopyaladıkların burada görünür" : "Tıkla: kopyala, sürükle: bırak";
        }
        _panoTemizle.Yaz(_rafSecili ? "Boşalt" : "Temizle");
        _panoTemizle.IsVisible = _rafSecili ? _u.Ayarlar.Raf.Count > 0 : _gecmis.Ogeler.Count > 0;
        BoyAyarla();
    }

    static async Task KucukAsync(Border k, string yol) { if (await ResimAsync(new Uri(yol).AbsoluteUri, 112) is { } b) k.Child = new Image { Source = b, Stretch = Stretch.UniformToFill }; }

    async Task<DataTransfer> VeriAsync(PanoOgesi o)
    {
        var v = new DataTransfer();
        switch (o.Icerik)
        {
            case string s: v.Add(DataTransferItem.CreateText(s)); break;
            case string[] yollar:
                foreach (var y in yollar)
                    if ((Directory.Exists(y) ? await StorageProvider.TryGetFolderFromPathAsync(y) : (IStorageItem?)await StorageProvider.TryGetFileFromPathAsync(y)) is { } d) v.Add(DataTransferItem.CreateFile(d));
                break;
            case Bitmap b:
                var oge = new DataTransferItem();
                oge.SetBitmap(b);
                v.Add(oge);
                break;
        }
        return v;
    }

    async Task PanoyaKoyAsync(PanoOgesi o)
    {
        if (Clipboard is not { } p) return;
        try { await p.SetDataAsync(await VeriAsync(o)); _panoNotu.Text = "Kopyalandı"; }
        catch (Exception e) when (e is InvalidOperationException or IOException) { Gunluk.Yaz("Panoya konamadı", e); }
    }

    // Sürüklenen resimler yalnızca bu kullanıcının görebildiği klasörde durur, açılışta ve kapanışta silinir.
    static readonly string Gecici = Path.Combine(Environment.GetEnvironmentVariable("XDG_CACHE_HOME") is { Length: > 0 } k ? k : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache"), "Kada");
    public static void GeciciyiSil() { try { if (Directory.Exists(Gecici)) Directory.Delete(Gecici, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    async Task SurukleAsync(PointerPressedEventArgs e, PanoOgesi o)
    {
        if (o.Icerik is Bitmap b)
        {
            // Uygulamaların çoğu resmi dosya olarak bekler.
            Directory.CreateDirectory(Gecici, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var yol = Path.Combine(Gecici, $"resim-{o.Anahtar[2..14]}.png");
            if (!File.Exists(yol)) b.Save(yol, PngBitmapEncoderOptions.Default);
            o = new(PanoTuru.Dosya, "", "", new[] { yol });
        }
        _surukleniyor = true;
        try { await DragDrop.DoDragDropAsync(e, await VeriAsync(o), DragDropEffects.Copy); }
        finally { _surukleniyor = false; if (!_uzerinde) _kapanma.Start(); }
    }

    void RafaEkle(IEnumerable<string> yollar, bool goster = true)
    {
        var r = _u.Ayarlar.Raf;
        foreach (var y in yollar) { r.Remove(y); r.Insert(0, y); }
        if (r.Count > Ayarlar.EnCokRaf) r.RemoveRange(Ayarlar.EnCokRaf, r.Count - Ayarlar.EnCokRaf);
        _u.Kaydet();
        if (goster) RafGoster();
    }
}
