using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Kada.Core;

namespace Kada.Services;

/// <summary>Kopyalananları geçmişe ekler. Şifre yöneticilerinin "geçmişe alma" diye işaretlediği içerik alınmaz.</summary>
public sealed class PanoServisi
{
    IntPtr _pencere;
    uint _bizimki;
    int _sira;

    public PanoGecmisi Gecmis { get; } = new();
    public event Action? Degisti;

    public void Ayarla(IntPtr pencere, bool acik)
    {
        if (acik == (_pencere != 0)) return;
        if (acik) { if (AddClipboardFormatListener(pencere)) _pencere = pencere; else Gunluk.Yaz("Pano dinlenemiyor"); }
        else { RemoveClipboardFormatListener(_pencere); _pencere = 0; Gecmis.Temizle(); SuruklenenleriSil(); Degisti?.Invoke(); }
    }

    /// <summary>WM_CLIPBOARDUPDATE gelince çağrılır. Pano o an başka uygulamada açıksa birkaç kez dener.</summary>
    public async Task OkuAsync()
    {
        var sira = ++_sira;
        for (var i = 0; i < 5; i++)
        {
            await Task.Delay(60 + i * 60); // Uygulamalar panoyu parça parça doldurur.
            if (sira != _sira || _pencere == 0 || GetClipboardSequenceNumber() == _bizimki) return;
            try
            {
                if (Al() is not { } o) return;
                if (o.Icerik is BitmapSource b) o = o with { Icerik = await Task.Run(() => Sikistir(b)) };
                else if (o.Icerik is string[] d && await Task.Run(() => DosyaResmi(d[0])) is { } k) o = o with { Kucuk = k };
                if (sira != _sira || _pencere == 0) return;
                Gecmis.Ekle(o);
                Degisti?.Invoke();
                return;
            }
            catch (ExternalException) { }
            catch (Exception e) { Gunluk.Yaz($"Pano okunamadı: {e.GetType().Name}"); return; }
        }
    }

    static PanoOgesi? Al()
    {
        if (Var("ExcludeClipboardContentFromMonitorProcessing") || Var("Clipboard Viewer Ignore")) return null;
        if (Clipboard.GetDataObject() is not { } v) return null;
        if (Var("CanIncludeInClipboardHistory") && v.GetData("CanIncludeInClipboardHistory") is Stream s && s.ReadByte() == 0) return null;
        if (v.GetDataPresent(DataFormats.FileDrop)) return PanoGecmisi.Dosyalar(v.GetData(DataFormats.FileDrop) as string[]);
        if (v.GetDataPresent(DataFormats.UnicodeText)) return PanoGecmisi.Metin(v.GetData(DataFormats.UnicodeText) as string);
        return v.GetDataPresent(DataFormats.Bitmap) && Clipboard.GetImage() is { } r ? Resim(r) : null;
    }

    static PanoOgesi Resim(BitmapSource r)
    {
        // Bazı uygulamalar saydamlığı boş bırakır; kanal atılmazsa resim görünmez olur.
        BitmapSource b = new FormatConvertedBitmap(r, PixelFormats.Bgr32, null, 0);
        b = new WriteableBitmap(b); b.Freeze();
        var o = Math.Min(1, 160.0 / Math.Max(b.PixelWidth, b.PixelHeight));
        var kucuk = new WriteableBitmap(new TransformedBitmap(b, new ScaleTransform(o, o))); kucuk.Freeze();
        var satir = kucuk.PixelWidth * 4;
        var p = new byte[satir * kucuk.PixelHeight];
        kucuk.CopyPixels(p, satir, 0);
        var iz = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(p));
        return new(PanoTuru.Resim, $"r:{b.PixelWidth}x{b.PixelHeight}:{iz}", $"Resim, {b.PixelWidth} × {b.PixelHeight}", b, kucuk);
    }

    /// <summary>Ham ekran görüntüsü 8 MB ve üstüdür; geçmişte sıkıştırılmış durur.</summary>
    static byte[] Sikistir(BitmapSource b)
    {
        var k = new PngBitmapEncoder();
        k.Frames.Add(BitmapFrame.Create(b));
        using var m = new MemoryStream();
        k.Save(m);
        return m.ToArray();
    }

    /// <summary>Kopyalanan dosya fotoğrafsa listede küçük hali görünsün.</summary>
    static BitmapSource? DosyaResmi(string yol)
    {
        if (!PanoGecmisi.ResimDosyasi(yol)) return null;
        try
        {
            using var akis = File.OpenRead(yol);
            var b = new BitmapImage();
            b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 160; b.StreamSource = akis; b.EndInit(); b.Freeze();
            return b;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or ExternalException or OverflowException) { return null; }
    }

    static readonly string SurukleKlasoru = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kada", "Surukle");
    readonly Dictionary<string, string> _suruklenen = [];

    /// <summary>
    /// Sürüklenecek veri. Uygulamaların çoğu bırakılan resmi ancak dosya olarak alır; resim yalnızca sürüklenince geçici bir dosyaya yazılır.
    /// Uygulama dosyayı bıraktıktan sonra da okuyabildiği için dosya Kada kapanana ya da pano temizlenene kadar durur.
    /// </summary>
    public DataObject SuruklemeVerisi(PanoOgesi o)
    {
        var v = new DataObject();
        switch (o.Icerik)
        {
            case string m: v.SetText(m); break;
            case string[] d: v.SetFileDropList([.. d]); break;
            case byte[] png:
                if (!_suruklenen.TryGetValue(o.Anahtar, out var yol) || !File.Exists(yol))
                {
                    Directory.CreateDirectory(SurukleKlasoru);
                    var ad = Path.Combine(SurukleKlasoru, $"Resim {DateTime.Now:yyyy-MM-dd HH.mm.ss}");
                    yol = ad + ".png";
                    for (var i = 2; File.Exists(yol); i++) yol = $"{ad} ({i}).png";
                    File.WriteAllBytes(yol, png);
                    _suruklenen[o.Anahtar] = yol;
                }
                v.SetFileDropList([yol]);
                break;
        }
        return v;
    }

    /// <summary>Açılışta, kapanışta ve pano temizlenince çağrılır.</summary>
    public void SuruklenenleriSil()
    {
        _suruklenen.Clear();
        try { if (Directory.Exists(SurukleKlasoru)) Directory.Delete(SurukleKlasoru, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Bir uygulama hâlâ okuyor; sonraki açılışta silinir.
    }

    static BitmapSource Ac(byte[] png) => BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);

    /// <summary>Geçmişteki öğeyi panoya geri koyar ve listenin başına alır.</summary>
    public bool Kopyala(PanoOgesi o)
    {
        try
        {
            var v = new DataObject();
            if (o.Icerik is string m) v.SetText(m); else if (o.Icerik is byte[] r) v.SetImage(Ac(r));
            else { var d = new System.Collections.Specialized.StringCollection(); d.AddRange((string[])o.Icerik); v.SetFileDropList(d); }
            Clipboard.SetDataObject(v, true);
            _bizimki = GetClipboardSequenceNumber();
        }
        catch (ExternalException e) { Gunluk.Yaz("Panoya yazılamadı", e); return false; }
        Gecmis.Ekle(o);
        Degisti?.Invoke();
        return true;
    }

    public void Temizle() { Gecmis.Temizle(); SuruklenenleriSil(); Degisti?.Invoke(); }

    static bool Var(string bicim) => IsClipboardFormatAvailable(RegisterClipboardFormatW(bicim));

    [DllImport("user32")] static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32")] static extern bool RemoveClipboardFormatListener(IntPtr h);
    [DllImport("user32")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32")] static extern bool IsClipboardFormatAvailable(uint b);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormatW(string ad);
}
