using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Kada.Arayuz;
using Kada.Core;
using Kada.Linux;
using Kada.Services;

namespace Kada;

static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // "kada --ac" adayı açar ya da kapatır; masaüstü ayarlarından bir kısayola bağlanabilir.
        var komut = args.FirstOrDefault(a => a is "--ac" or "--ayarlar" or "--mikrofon" or "--kapat" || Uygulama.SarkiKomutlari.ContainsKey(a));
        if (komut is null && Array.IndexOf(args, "--sarki-seviye") is >= 0 and var i && i + 1 < args.Length && int.TryParse(args[i + 1], out var y) && y is >= 0 and <= 100) komut = $"--sarki-seviye {y}";
        if (args.Contains("--surum")) { Console.WriteLine(Uygulama.Surum); return 0; }
        if (TekOrnek.Ilet(komut ?? (args.Contains("--baslangic") ? "--sessiz" : "--ac"))) return 0;
        if (komut == "--kapat" || komut?.StartsWith("--sarki-") == true) return 0; // KADA açık değilse şarkı için baştan açılmaz.
        return AppBuilder.Configure<Uygulama>().UsePlatformDetect().WithInterFont()
            .With(new X11PlatformOptions { WmClass = "kada" })
            .StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }
}

public sealed class Uygulama : Application
{
    static readonly string AyarYolu = Path.Combine(Gunluk.Klasor, "ayarlar.json");
    public static string Surum => typeof(Uygulama).Assembly.GetName().Version!.ToString(3);
    public static Uygulama Simdiki => (Uygulama)Current!;

    public Ayarlar Ayarlar { get; } = Ayarlar.Yukle(AyarYolu);
    public Sohbet Sohbet { get; }
    /// <summary>Wayland'da masaüstü ayarlarından kısayola bağlanabilen komutlar.</summary>
    public static readonly Dictionary<string, SarkiIsi> SarkiKomutlari = new() { ["--sarki-kis"] = SarkiIsi.Kis, ["--sarki-ac"] = SarkiIsi.Ac, ["--sarki-durdur"] = SarkiIsi.Durdur, ["--sarki-sonraki"] = SarkiIsi.Sonraki, ["--sarki-onceki"] = SarkiIsi.Onceki };
    public SpotifyServisi Spotify { get; }
    public SarkiSesServisi SarkiSesi { get; }
    public MuzikBilgisi? Muzik => MuzikBilgisi.Coz(Ayarlar.MuzikUygulamasi);
    public SesServisi Ses { get; } = new();
    public MedyaServisi Medya { get; } = new();
    public WifiServisi Wifi { get; } = new();
    public BluetoothServisi Bluetooth { get; } = new();
    public DonanimServisi Donanim { get; } = new();
    public SistemServisi Sistem { get; } = new();
    public UygulamaServisi Uygulamalar { get; } = new();
    public X11Servisi X11 { get; } = new();
    AdaPenceresi _ada = null!;
    AyarPenceresi? _ayar;

    public Uygulama()
    {
        Spotify = new(() => Ayarlar.SpotifyKimligi, () => AnahtarKasasi.Oku(AnahtarKasasi.Spotify), j => AnahtarKasasi.Yaz(AnahtarKasasi.Spotify, j), a => Komut.Ac(a));
        SarkiSesi = new(Medya);
        Sohbet = new(() => SaglayiciBilgisi.Coz(Ayarlar.YapayZeka), AnahtarKasasi.Oku, s => Ayarlar.YzModelleri.GetValueOrDefault(s.ToString()) ?? SaglayiciBilgisi.Al(s).VarsayilanModel);
    }

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
        Name = "KADA";
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Gunluk.Yaz($"KADA {Surum} açıldı ({Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")}, {(X11Servisi.Wayland ? "Wayland" : "X11")})");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception h) Gunluk.Yaz("Beklenmeyen hata", h); };
        Dispatcher.UIThread.UnhandledException += (_, e) => { Gunluk.Yaz("Arayüz hatası", e.Exception); e.Handled = true; };
        TaskScheduler.UnobservedTaskException += (_, e) => { Gunluk.Yaz("Arka plan hatası", e.Exception); e.SetObserved(); };
        AdaPenceresi.GeciciyiSil();
        _ada = new(this);
        TekOrnek.Dinle(k => Dispatcher.UIThread.Post(() => KomutGeldi(k)));
        _ada.Basla();
        TepsiKur();
        if (!Ayarlar.BaslangicKuruldu) { Ayarlar.BaslangicKuruldu = true; try { Baslangic.Ayarla(true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Gunluk.Yaz("Başlangıç", e); } Kaydet(); }
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime m) m.Exit += (_, _) => { Ses.Dispose(); AdaPenceresi.GeciciyiSil(); TekOrnek.Birak(); };
        base.OnFrameworkInitializationCompleted();
    }

    void KomutGeldi(string k)
    {
        switch (k)
        {
            case "--ac": _ada.AcKapa(); break;
            case "--ayarlar": AyarlariAc(); break;
            case "--mikrofon": _ada.MikrofonTikla(); break;
            case "--kapat": Cik(); break;
            default:
                if (SarkiKomutlari.TryGetValue(k, out var i)) _ = _ada.SarkiIsiYapAsync(i);
                else if (k.StartsWith("--sarki-seviye ") && int.TryParse(k[15..], out var y)) _ = _ada.SarkiSesiAyarlaAsync(_ => Math.Clamp(y, 0, 100) / 100.0);
                break;
        }
    }

    void TepsiKur()
    {
        var menu = new NativeMenu();
        void Ekle(string ad, Action a) { var o = new NativeMenuItem(ad); o.Click += (_, _) => a(); menu.Add(o); }
        Ekle("Adayı aç", _ada.AcKapa);
        Ekle("Ayarlar", AyarlariAc);
        menu.Add(new NativeMenuItemSeparator());
        Ekle("KADA'dan çık", Cik);
        var t = new TrayIcon { Icon = Simge(), ToolTipText = "KADA", Menu = menu };
        t.Clicked += (_, _) => _ada.AcKapa();
        TrayIcon.SetIcons(this, [t]);
    }

    public static WindowIcon Simge() => new(Avalonia.Platform.AssetLoader.Open(new Uri("avares://kada/Assets/kada.png")));

    public void AyarlariAc() => AyarlariAc(false);
    public void AyarlariAc(bool yapayZeka, bool muzik = false)
    {
        if (yapayZeka || muzik) _ayar?.Close(); // Adada seçilen hizmetle yeniden kurulur.
        if (_ayar is null) { _ayar = new(this, _ada); _ayar.Closed += (s, _) => { if (_ayar == s) _ayar = null; }; _ayar.Show(); }
        _ayar.Activate();
        if (yapayZeka) _ayar.YapayZekayaKaydir();
        if (muzik) _ayar.MuzigeKaydir();
    }

    public void Kaydet() { try { Ayarlar.Kaydet(AyarYolu); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Gunluk.Yaz("Ayarlar kaydedilemedi", e); } }
    public void Cik() => (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
}
