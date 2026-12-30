using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Kada.Core;
using Windows.Media.Control;
using Durum = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;
using Oturum = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Kada.Services;

public sealed record Parca(string Baslik, string Sanatci, BitmapSource? Kapak, (byte R, byte G, byte B) Renk);

/// <summary>Windows medya oturumlarını izler. Bütün üyeler arayüz iş parçacığında kullanılır.</summary>
public sealed class MedyaServisi(Dispatcher ui)
{
    GlobalSystemMediaTransportControlsSessionManager? _yonetici;
    readonly List<Oturum> _izlenen = [];
    Oturum? _secili;
    int _istek;
    TimeSpan _konum;
    DateTimeOffset _guncellendi;
    double _hiz = 1;

    public Parca? Parca { get; private set; }
    public bool Caliyor { get; private set; }
    public TimeSpan Sure { get; private set; }
    public bool KonumDegisir { get; private set; }
    public bool OncekiVar { get; private set; }
    public bool SonrakiVar { get; private set; }
    public TimeSpan Konum => MedyaKonumu.Hesapla(_konum, Sure, _guncellendi, _hiz, Caliyor, DateTimeOffset.Now);

    /// <summary>Şarkıyı bildiren uygulamanın Windows'taki kimliği.</summary>
    public string? Kaynak => _secili?.SourceAppUserModelId;
    /// <summary>Kullanıcının seçtiği müzik uygulaması; aynı anda başka bir şey de çalıyorsa bu öne geçer.</summary>
    public string? Tercih { get; set; }

    public event Action? Degisti;

    public async Task BaslatAsync()
    {
        try
        {
            _yonetici = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _yonetici.SessionsChanged += (_, _) => Ui(OturumlariTara);
            _yonetici.CurrentSessionChanged += (_, _) => Ui(Sec);
            OturumlariTara();
        }
        catch (Exception e) { Gunluk.Yaz("Medya başlatılamadı", e); }
    }

    void Ui(Action a) => ui.BeginInvoke(() =>
    {
        // Oturum, olay sıradayken kapanabilir; sıradaki SessionsChanged durumu düzeltir.
        try { a(); } catch (Exception e) { Gunluk.Yaz("Medya", e); }
    });

    void OturumlariTara()
    {
        foreach (var o in _izlenen)
        {
            o.PlaybackInfoChanged -= OynatmaDegisti;
            o.MediaPropertiesChanged -= BilgiDegisti;
            o.TimelinePropertiesChanged -= ZamanDegisti;
        }
        _izlenen.Clear();
        _izlenen.AddRange(_yonetici!.GetSessions());
        foreach (var o in _izlenen)
        {
            o.PlaybackInfoChanged += OynatmaDegisti;
            o.MediaPropertiesChanged += BilgiDegisti;
            o.TimelinePropertiesChanged += ZamanDegisti;
        }
        _secili = null;
        Sec();
    }

    void OynatmaDegisti(Oturum o, PlaybackInfoChangedEventArgs e) => Ui(Sec);
    void BilgiDegisti(Oturum o, MediaPropertiesChangedEventArgs e) => Ui(() => { if (Ayni(o, _secili)) _ = BilgiOkuAsync(); });
    void ZamanDegisti(Oturum o, TimelinePropertiesChangedEventArgs e) => Ui(() => { if (Ayni(o, _secili)) { ZamanOku(); Degisti?.Invoke(); } });

    static bool Ayni(Oturum? a, Oturum? b) => a is not null && b is not null && a.SourceAppUserModelId == b.SourceAppUserModelId;
    bool Tercihli(Oturum o) => Tercih is { } t && o.SourceAppUserModelId.Contains(t, StringComparison.OrdinalIgnoreCase);
    static bool Oynuyor(Oturum o) => o.GetPlaybackInfo()?.PlaybackStatus == Durum.Playing;

    void Sec()
    {
        var simdiki = _yonetici!.GetCurrentSession();
        // Çalan oturum önce gelir; seçili olan çalıyorsa yerini korur.
        var yeni = _izlenen.FirstOrDefault(o => Tercihli(o) && Oynuyor(o)) ?? (_secili is not null && Oynuyor(_secili) ? _secili
            : _izlenen.FirstOrDefault(Oynuyor)
              ?? _izlenen.FirstOrDefault(o => Ayni(o, _secili))
              ?? _izlenen.FirstOrDefault(o => Ayni(o, simdiki))
              ?? _izlenen.FirstOrDefault());
        var degisti = !ReferenceEquals(yeni, _secili);
        _secili = yeni;
        if (yeni is null) { _istek++; Parca = null; Caliyor = false; Degisti?.Invoke(); return; }

        var bilgi = yeni.GetPlaybackInfo();
        Caliyor = bilgi?.PlaybackStatus == Durum.Playing;
        _hiz = bilgi?.PlaybackRate ?? 1;
        KonumDegisir = bilgi?.Controls.IsPlaybackPositionEnabled ?? false;
        OncekiVar = bilgi?.Controls.IsPreviousEnabled ?? false;
        SonrakiVar = bilgi?.Controls.IsNextEnabled ?? false;
        ZamanOku();
        if (degisti) _ = BilgiOkuAsync();
        Degisti?.Invoke();
    }

    void ZamanOku()
    {
        var z = _secili?.GetTimelineProperties();
        if (z is null) return;
        Sure = z.EndTime - z.StartTime;
        _konum = z.Position - z.StartTime;
        _guncellendi = z.LastUpdatedTime;
    }

    async Task BilgiOkuAsync()
    {
        var istek = ++_istek;
        var oturum = _secili;
        if (oturum is null) return;
        try
        {
            var b = await oturum.TryGetMediaPropertiesAsync();
            if (istek != _istek) return;
            // Bilgi vermeyen uygulamalar için boş kart açılmaz.
            if (b is null || string.IsNullOrWhiteSpace(b.Title)) { Parca = null; Degisti?.Invoke(); return; }
            var sanatci = string.IsNullOrWhiteSpace(b.Artist) ? b.AlbumArtist ?? "" : b.Artist;
            var (kapak, renk) = await KapakOkuAsync(b.Thumbnail);
            if (istek != _istek) return;
            Parca = new(b.Title, sanatci, kapak, renk);
            Degisti?.Invoke();
        }
        catch (Exception e) { Gunluk.Yaz("Parça bilgisi", e); }
    }

    static async Task<(BitmapSource?, (byte, byte, byte))> KapakOkuAsync(Windows.Storage.Streams.IRandomAccessStreamReference? kaynak)
    {
        if (kaynak is null) return (null, Vurgu.Varsayilan);
        try
        {
            using var akis = await kaynak.OpenReadAsync();
            using var bellek = new MemoryStream();
            await akis.AsStreamForRead().CopyToAsync(bellek);
            bellek.Position = 0;
            var resim = new BitmapImage();
            resim.BeginInit();
            resim.CacheOption = BitmapCacheOption.OnLoad;
            resim.DecodePixelWidth = 192;
            resim.StreamSource = bellek;
            resim.EndInit();
            resim.Freeze();
            return (resim, RenkBul(resim));
        }
        catch (Exception e) { Gunluk.Yaz("Kapak", e); return (null, Vurgu.Varsayilan); }
    }

    public static (byte, byte, byte) RenkBul(BitmapSource resim)
    {
        var kucuk = new TransformedBitmap(resim, new System.Windows.Media.ScaleTransform(24.0 / resim.PixelWidth, 24.0 / resim.PixelHeight));
        var duz = new FormatConvertedBitmap(kucuk, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var veri = new byte[duz.PixelWidth * duz.PixelHeight * 4];
        duz.CopyPixels(veri, duz.PixelWidth * 4, 0);
        return Vurgu.Bul(veri);
    }

    public Task OynatDuraklat() => Komut(o => o.TryTogglePlayPauseAsync().AsTask());
    public Task Duraklat() => Caliyor ? Komut(o => o.TryPauseAsync().AsTask()) : Task.CompletedTask;
    public Task Sonraki() => Komut(o => o.TrySkipNextAsync().AsTask());
    public Task Onceki() => Komut(o => o.TrySkipPreviousAsync().AsTask());

    public Task Git(double oran)
    {
        if (!KonumDegisir || Sure <= TimeSpan.Zero) return Task.CompletedTask;
        var hedef = Sure * Math.Clamp(oran, 0, 1);
        _konum = hedef; _guncellendi = DateTimeOffset.Now;
        return Komut(async o =>
        {
            var baslangic = o.GetTimelineProperties()?.StartTime ?? TimeSpan.Zero;
            return await o.TryChangePlaybackPositionAsync((baslangic + hedef).Ticks);
        });
    }

    async Task Komut(Func<Oturum, Task<bool>> k)
    {
        try { if (_secili is { } o) await k(o); } catch (Exception e) { Gunluk.Yaz("Medya komutu", e); }
    }

    /// <summary>Yalnızca önizleme görüntüleri için.</summary>
    internal void Ornek(Parca p, bool caliyor, TimeSpan konum, TimeSpan sure)
    {
        Parca = p; Caliyor = caliyor; Sure = sure; _konum = konum; _guncellendi = DateTimeOffset.Now;
        KonumDegisir = OncekiVar = SonrakiVar = true;
        Degisti?.Invoke();
    }
}
