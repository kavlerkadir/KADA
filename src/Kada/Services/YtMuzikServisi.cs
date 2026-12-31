using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using Kada.Core;
using Microsoft.Web.WebView2.Core;

namespace Kada.Services;

public enum GirisSonucu { Tamam, Vazgecti, Reddedildi }

/// <summary>
/// YouTube Music'in kendi sitesini ekranın dışında duran bir pencerede çalar. Şarkı bilgisi ve düğmeler, diğer oynatıcılar gibi
/// Windows medya oturumundan gelir. İlk şarkıya kadar hiçbir şey yüklenmez.
/// </summary>
public sealed class YtMuzikServisi
{

    Window? _pencere;
    CoreWebView2Controller? _denetleyici;
    Task? _hazirlik;
    Task<bool>? _denetim;
    int _calma, _sessizlik;
    readonly System.Windows.Threading.DispatcherTimer _bekci = new();

    static bool? _var;
    /// <summary>Bazı Windows 10 kurulumlarında WebView2 yoktur; şarkılar o zaman kullanıcının tarayıcısında açılır.</summary>
    public static bool Var
    {
        get
        {
            if (_var is { } v) return v;
            try { _var = !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()); }
            catch (Exception e) { Gunluk.Yaz($"WebView2 yok, tarayıcı kullanılacak: {e.GetType().Name}"); _var = false; }
            return _var.Value;
        }
    }

    public bool Acik => _denetleyici is not null;
    public bool HesapVar { get; set; }
    /// <summary>Son şarkının başında reklam vardı.</summary>
    public bool ReklamGoruldu { get; private set; }
    public event Action? HesapDegisti;

    void HesapYaz(bool var) { if (HesapVar == var) return; Gunluk.Yaz($"YouTube hesabı bağlı={var}"); HesapVar = var; HesapDegisti?.Invoke(); }

    /// <summary>Kullanıcı girişi Google'ın kendi sayfasında yapar; Kada yalnızca sitenin "giriş yapıldı" bilgisine bakar.</summary>
    public async Task<GirisSonucu> GirisAsync()
    {
        var sira = ++_calma;
        await GitAsync(YtArama.GirisAdresi, true);
        while (true)
        {
            await Task.Delay(500);
            if (sira != _calma || _denetleyici is not { } d) return GirisSonucu.Vazgecti;
            // Kullanıcı girişten hemen sonra pencereyi kapatmış olabilir; giriş yine de kayıtlıdır.
            if (_pencere is not { ShowInTaskbar: true } p) return await OturumBulAsync() ? GirisSonucu.Tamam : GirisSonucu.Vazgecti;
            if (YtArama.GirisReddi(d.CoreWebView2.Source))
            {
                Gunluk.Yaz("Google, KADA penceresinde girişe izin vermedi");
                Kapat();
                return GirisSonucu.Reddedildi;
            }
            if (await GirisliAsync(d) != true) continue;
            HesapYaz(true);
            if (_pencere == p) DisariAl(p);
            return GirisSonucu.Tamam;
        }
    }

    static string Klasor => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kada", "YtMuzik");

    /// <summary>
    /// Hesap daha önce Kada'nın penceresinde açılmışsa bulur; giriş sayfasının dışında yapılmış ya da Kada'nın göremediği girişler de sayılır.
    /// Çerezlerin yalnızca adına bakılır, değeri okunmaz. <paramref name="sonraKapat"/> açılıştaki denetimden sonra tarayıcının belleğini geri verir.
    /// </summary>
    public Task<bool> OturumBulAsync(bool sonraKapat = false)
    {
        if (HesapVar) return Task.FromResult(true);
        if (!Var || !Directory.Exists(Klasor)) return Task.FromResult(false);
        // Süren denetim beklenir; iki denetim birbirinin tarayıcısını kapatmasın.
        return _denetim is { IsCompleted: false } ? _denetim : _denetim = DenetleAsync(sonraKapat);
    }

    async Task<bool> DenetleAsync(bool sonraKapat)
    {
        var (sira, acikti) = (_calma, _hazirlik is not null);
        try
        {
            await GitAsync(null, false);
            if (_denetleyici is not { } d) return false;
            var cerezler = await d.CoreWebView2.CookieManager.GetCookiesAsync("https://music.youtube.com");
            var kayitli = YtArama.OturumKayitli(cerezler.Select(c => c.Name));
            bool? sayfa = null;
            if (kayitli && sira == _calma)
            {
                // Süresi dolmuş girişin çerezi de kalabilir; son sözü site söyler.
                sayfa = await GirisliAsync(d);
                if (sayfa is null)
                {
                    d.CoreWebView2.Navigate("https://music.youtube.com/");
                    for (var i = 0; i < 40 && sayfa is null && sira == _calma && _denetleyici == d; i++) { await Task.Delay(250); sayfa = await GirisliAsync(d); }
                }
            }
            Gunluk.Yaz($"YouTube oturumu: kayıtlı={kayitli}, site={sayfa?.ToString() ?? "bilinmiyor"}, yalnızca bu açılış={cerezler.Any(c => c.Name == "LOGIN_INFO" && c.IsSession)}");
            if (kayitli && sayfa != false) HesapYaz(true);
        }
        catch (Exception e) { Gunluk.Yaz("YouTube oturumu", e); }
        finally { if (sonraKapat && !acikti && sira == _calma && _pencere is { ShowInTaskbar: false }) Kapat(); }
        return HesapVar;
    }

    /// <summary>YouTube sayfası açık değilse null.</summary>
    static async Task<bool?> GirisliAsync(CoreWebView2Controller d)
    {
        if (!Uri.TryCreate(d.CoreWebView2.Source, UriKind.Absolute, out var u) || !(u.Host == "youtube.com" || u.Host.EndsWith(".youtube.com", StringComparison.Ordinal))) return null;
        return await d.CoreWebView2.ExecuteScriptAsync("(()=>{try{return ytcfg.get('LOGGED_IN')}catch{return null}})()") switch { "true" => true, "false" => false, _ => null };
    }

    /// <summary>Kada'nın tarayıcı verisini siler; bir sonraki şarkıda yeniden giriş istenir.</summary>
    public async Task HesaptanCikAsync()
    {
        ++_calma;
        await GitAsync(null, false);
        if (_denetleyici is { } d) await d.CoreWebView2.Profile.ClearBrowsingDataAsync();
        Kapat();
        HesapYaz(false);
    }

    public Task<List<SarkiSonucu>> AraAsync(string sorgu, CancellationToken iptal) => SarkiArama.AraAsync(sorgu, iptal);

    public Task GosterAsync() => GitAsync(Acik ? null : "https://music.youtube.com/", true);

    // ---- Sıra ----

    /// <summary>Çalan sayfanın sırası. Sayfa kapalıysa ya da bilgi vermiyorsa boş.</summary>
    public async Task<List<SiradakiSarki>> SiraAsync() => (await SiraOkuAsync()).Sira;

    async Task<(List<SiradakiSarki> Sira, List<string> Eklenen)> SiraOkuAsync() => YtSira.Coz(await SayfadaAsync(YtSira.Oku, "okuma"));

    /// <summary>Şarkıları çalanın ardına ekler. Sayfa kabul etmezse false; o zaman sırayı KADA tutar.</summary>
    public async Task<bool> SirayaEkleAsync(IReadOnlyList<string> kimlikler) => kimlikler.Count > 0 && (await SayfadaAsync(YtSira.Ekle(kimlikler), "ekleme")).ValueKind == JsonValueKind.True;
    public async Task<bool> SiradanCalAsync(SiradakiSarki s) => (await SayfadaAsync(YtSira.Gec(s.No, s.Sarki.Kimlik), "geçme")).ValueKind == JsonValueKind.True;
    public async Task SiradanSilAsync(SiradakiSarki s) => await SayfadaAsync(YtSira.Sil(s.No, s.Sarki.Kimlik), "silme");

    async Task<JsonElement> SayfadaAsync(string betik, string ad)
    {
        try
        {
            if (_denetleyici is not { } d || !Uri.TryCreate(d.CoreWebView2.Source, UriKind.Absolute, out var u) || u.Host != "music.youtube.com") return default;
            // ExecuteScriptAsync sözün sonucunu beklemez.
            var is_ = d.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", JsonSerializer.Serialize(new { expression = betik, awaitPromise = true, returnByValue = true }));
            if (await Task.WhenAny(is_, Task.Delay(8000)) != is_) { Gunluk.Yaz($"YouTube Music sırası, {ad}: yanıt yok"); return default; }
            using var b = JsonDocument.Parse(await is_);
            if (b.RootElement.TryGetProperty("exceptionDetails", out _)) { Gunluk.Yaz($"YouTube Music sırası, {ad}: sayfa hata verdi"); return default; }
            return b.RootElement.TryGetProperty("result", out var r) && r.TryGetProperty("value", out var v) ? v.Clone() : default;
        }
        catch (Exception e) { Gunluk.Yaz($"YouTube Music sırası, {ad}", e); return default; }
    }

    /// <summary>Şarkıyı arka planda başlatır. Kendiliğinden çalmazsa (onay sayfası, giriş isteği) pencereyi gösterir ve false döner.</summary>
    public async Task<bool> CalAsync(string kimlik)
    {
        var sira = ++_calma;
        // Başka şarkıya geçince sayfa yenilenir; kullanıcının sıraya ekledikleri kaybolmasın.
        var eklenen = Acik ? (await SiraOkuAsync()).Eklenen : [];
        if (sira != _calma) return true;
        await GitAsync(YtArama.CalmaAdresi(kimlik), false);
        var sure = Stopwatch.StartNew();
        while (sure.Elapsed < TimeSpan.FromSeconds(12))
        {
            await Task.Delay(300);
            if (sira != _calma || _denetleyici is not { } d) return true; // Bu arada başka şarkı seçildi ya da kapatıldı.
            if (sure.Elapsed > TimeSpan.FromSeconds(1.5) && d.CoreWebView2.IsDocumentPlayingAudio)
            {
                ReklamGoruldu = await d.CoreWebView2.ExecuteScriptAsync("!!document.querySelector('.ad-showing')") == "true";
                if (await GirisliAsync(d) is { } g) HesapYaz(g);
                Gunluk.Yaz($"YouTube Music çalıyor ({sure.Elapsed.TotalSeconds:0.0} sn), hesap={HesapVar}, reklam={ReklamGoruldu}");
                if (eklenen.Count > 0 && sira == _calma) await SirayaEkleAsync(eklenen);
                return true;
            }
            if (Uri.TryCreate(d.CoreWebView2.Source, UriKind.Absolute, out var u) && u.Host != "music.youtube.com" && u.Scheme == "https") break; // Onay ya da giriş sayfası
            if (sure.Elapsed > TimeSpan.FromSeconds(4)) await d.CoreWebView2.ExecuteScriptAsync("{const v=document.querySelector('video'); if(v&&v.paused) v.play();}");
        }
        Gunluk.Yaz($"YouTube Music kendiliğinden çalmadı: {(_denetleyici is { } x ? new Uri(x.CoreWebView2.Source).Host : "")}");
        await GosterAsync();
        return false;
    }

    async Task GitAsync(string? adres, bool goster)
    {
        _hazirlik ??= HazirlaAsync();
        try { await _hazirlik; }
        catch { Kapat(); throw; }
        if (_denetleyici is not { } d || _pencere is not { } p) return;
        // Tarayıcı, hiç görünmemiş sayfada medyayı başlatmaz. Bu yüzden pencere ekranın dışında gerçekten açık durur.
        d.IsVisible = true;
        if (adres is not null) d.CoreWebView2.Navigate(adres);
        if (!goster) return;
        var alan = SystemParameters.WorkArea;
        Stil(p, false);
        p.Left = alan.Left + (alan.Width - p.Width) / 2; p.Top = alan.Top + (alan.Height - p.Height) / 2;
        p.ShowInTaskbar = true;
        if (p.WindowState == WindowState.Minimized) p.WindowState = WindowState.Normal;
        p.Activate();
        Boyutla();
    }

    static void Stil(Window p, bool gizli)
    {
        // Ekran dışındaki pencere Alt+Tab listesinde görünmesin.
        var h = new WindowInteropHelper(p).Handle;
        var ex = (long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, (IntPtr)(gizli ? ex | Native.WS_EX_TOOLWINDOW : ex & ~Native.WS_EX_TOOLWINDOW));
    }

    static void DisariAl(Window p) { p.WindowState = WindowState.Normal; p.ShowInTaskbar = false; p.Left = p.Top = -30000; Stil(p, true); }

    async Task HazirlaAsync()
    {
        var p = new Window
        {
            Title = "YouTube Music (KADA)", Width = 1100, Height = 760, Left = -30000, Top = -30000, WindowStartupLocation = WindowStartupLocation.Manual,
            ShowInTaskbar = false, ShowActivated = false, Background = System.Windows.Media.Brushes.Black
        };
        _pencere = p;
        p.SizeChanged += (_, _) => Boyutla();
        p.DpiChanged += (_, _) => p.Dispatcher.BeginInvoke(Boyutla);
        // Pencereyi kapatmak müziği durdurmaz; tamamen kapatma tepsi menüsündedir.
        p.Closing += (_, e) => { if (_denetleyici is not null) { e.Cancel = true; DisariAl(p); } };
        p.Show();
        Stil(p, true);

        // Şarkı adadan seçildiği için sayfanın içinde ayrıca tıklama beklenmeden çalması gerekir.
        var ortam = await CoreWebView2Environment.CreateAsync(null, Klasor, new("--autoplay-policy=no-user-gesture-required --disable-features=CalculateNativeWinOcclusion"));
        var d = await ortam.CreateCoreWebView2ControllerAsync(new WindowInteropHelper(p).Handle);
        d.Bounds = new(0, 0, 1100, 760);
        d.CoreWebView2.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps)
                Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        };
        // Adres çubuğu yok; kullanıcı hangi sitede olduğunu başlıkta görsün.
        d.CoreWebView2.SourceChanged += (_, _) => p.Title = Uri.TryCreate(d.CoreWebView2.Source, UriKind.Absolute, out var u) && u.Host != "music.youtube.com" ? $"{u.Host} (Kada)" : "YouTube Music (KADA)";
        d.CoreWebView2.NavigationCompleted += async (_, e) =>
        {
            if (!e.IsSuccess) { Gunluk.Yaz($"YouTube Music sayfası açılmadı: {e.WebErrorStatus}"); return; }
            // Giriş ya da çıkış, sitenin kendi menüsünden de yapılabilir.
            try { if (await GirisliAsync(d) is { } g && _denetleyici == d) HesapYaz(g); }
            catch (Exception h) { Gunluk.Yaz("YouTube hesap denetimi", h); }
        };
        d.CoreWebView2.ProcessFailed += (_, e) =>
        {
            Gunluk.Yaz($"YouTube Music işlemi durdu: {e.ProcessFailedKind}");
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) p.Dispatcher.BeginInvoke(Kapat);
        };
        _denetleyici = d;
        _sessizlik = 0;
        _bekci.Interval = TimeSpan.FromMinutes(1);
        _bekci.Tick -= Bekci; _bekci.Tick += Bekci;
        _bekci.Start();
    }

    /// <summary>Tarayıcı yüzlerce MB bellek tutar; 10 dakika hiç çalmazsa ve penceresi açık değilse kapatılır.</summary>
    void Bekci(object? s, EventArgs e)
    {
        if (_denetleyici is not { } d || _pencere is not { } p) { _bekci.Stop(); return; }
        _sessizlik = d.CoreWebView2.IsDocumentPlayingAudio || p.ShowInTaskbar ? 0 : _sessizlik + 1;
        if (_sessizlik >= 10) Kapat();
    }

    void Boyutla()
    {
        if (_denetleyici is null || _pencere is null || !_pencere.IsVisible) return;
        GetClientRect(new WindowInteropHelper(_pencere).Handle, out var r);
        if (r.R > 0 && r.B > 0) _denetleyici.Bounds = new(0, 0, r.R, r.B);
    }

    public void Kapat()
    {
        var (d, p) = (_denetleyici, _pencere);
        (_denetleyici, _pencere, _hazirlik) = (null, null, null);
        _bekci.Stop();
        try { d?.Close(); } catch (Exception e) { Gunluk.Yaz("YouTube Music kapanışı", e); }
        p?.Close();
    }

    [System.Runtime.InteropServices.DllImport("user32")] static extern bool GetClientRect(IntPtr h, out Native.RECT r);
}
