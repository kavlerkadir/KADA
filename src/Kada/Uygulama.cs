using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Kada.Core;
using Kada.Services;
using Kada.Views;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Kada;

public sealed class Uygulama : Application
{
    const string BaslangicAnahtari = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string BaslangicOnayi = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    const string BaslangicArgumani = "--baslangic";
    static readonly string AyarYolu = Path.Combine(Gunluk.Klasor, "ayarlar.json");

    AdaPenceresi _ada = null!;
    AyarPenceresi? _ayarPenceresi;
    BakimPenceresi? _bakimPenceresi;
    CihazServisi? _cihaz;
    OnPlanServisi? _onPlan;
    GizlilikServisi? _gizlilik;
    Forms.NotifyIcon? _tepsi;
    DispatcherTimer? _kayit;
    bool _elleGizli;

    public Ayarlar Ayarlar { get; private set; } = new();
    public MedyaServisi Medya { get; }
    public SesServisi Ses { get; }
    public GucServisi Guc { get; } = new();
    public YtMuzikServisi YtMuzik { get; } = new();
    public Sohbet Sohbet { get; }
    public SarkiSesServisi SarkiSesi { get; } = new();
    public SpotifyServisi Spotify { get; }
    public MuzikBilgisi? Muzik => MuzikBilgisi.Coz(Ayarlar.MuzikUygulamasi);
    public IReadOnlySet<SarkiIsi> AlinamayanTuslar => _ada.AlinamayanTuslar;
    public void TuslariBeklet(bool beklet) => _ada.TuslariBeklet(beklet);
    public PanoServisi Pano { get; } = new();
    public IReadOnlyList<string> BagliCihazlar => _cihaz?.Bagli ?? [];
    public bool MikrofonKisayoluCalisiyor => _ada.MikrofonKisayoluCalisiyor;
    public bool KisayolCalisiyor => _ada.KisayolCalisiyor;
    public bool BulaniklikVar => _ada.BulaniklikVar;

    Uygulama()
    {
        Sohbet = new(() => SaglayiciBilgisi.Coz(Ayarlar.YapayZeka), AnahtarKasasi.Oku, s => Ayarlar.YzModelleri.GetValueOrDefault(s.ToString()) ?? SaglayiciBilgisi.Al(s).VarsayilanModel);
        Spotify = new(() => Ayarlar.SpotifyKimligi, () => AnahtarKasasi.Oku(AnahtarKasasi.Spotify), j => AnahtarKasasi.Yaz(AnahtarKasasi.Spotify, j), a => HizliAyarServisi.Ac(a));
        Medya = new(Dispatcher); Ses = new(Dispatcher); ShutdownMode = ShutdownMode.OnExplicitShutdown;
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--onizleme", var klasor]) return Onizleme(klasor);

        using var tek = new Mutex(true, @"Local\Kada.TekOrnek", out var ilk);
        using var cagri = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Kada.AyarlariAc");
        using var kapat = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Kada.Kapat");
        if (args is ["--kapat"])
        {
            // Kurulum ve kaldırma, dosyaları değiştirmeden önce çalışan kopyanın kapanmasını bekler.
            if (ilk) return 0;
            kapat.Set();
            KapanmayiBekle();
            return 0;
        }
        if (!ilk) { cagri.Set(); return 0; } // Zaten açık: çalışan kopya ayarları açar.

        var u = new Uygulama();
        u.DispatcherUnhandledException += (_, e) => { Gunluk.Yaz("Beklenmeyen hata", e.Exception); e.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Gunluk.Yaz("Ölümcül hata: " + e.ExceptionObject);
        var bekleme = ThreadPool.RegisterWaitForSingleObject(cagri, (_, _) => u.Dispatcher.BeginInvoke(() => u.AyarlariAc()), null, -1, false);
        var kapatma = ThreadPool.RegisterWaitForSingleObject(kapat, (_, _) => u.Dispatcher.BeginInvoke(() => u.Shutdown()), null, -1, true);
        u.Startup += (_, _) => u.Baslat();
        var kod = u.Run();
        bekleme.Unregister(null);
        kapatma.Unregister(null);
        return kod;
    }

    /// <summary>Dosyalar ancak süreç tamamen bitince silinebilir; takılan kopya zorla kapatılır.</summary>
    static void KapanmayiBekle()
    {
        using var ben = Process.GetCurrentProcess();
        foreach (var p in Process.GetProcessesByName(ben.ProcessName))
            using (p)
                try
                {
                    if (p.Id != ben.Id && p.SessionId == ben.SessionId && !p.WaitForExit(8000)) { p.Kill(true); p.WaitForExit(3000); }
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    void Baslat()
    {
        Ayarlar = Ayarlar.Yukle(AyarYolu);
        Gunluk.Yaz($"KADA {typeof(Uygulama).Assembly.GetName().Version?.ToString(3)} açıldı{(Environment.GetCommandLineArgs().Contains(BaslangicArgumani) ? " (Windows ile)" : "")}");
        Pano.SuruklenenleriSil();
        BaslangiciKur();
        Ses.Baslat();
        YtMuzik.HesapVar = Ayarlar.YtHesap;
        YtMuzik.HesapDegisti += () => { Ayarlar.YtHesap = YtMuzik.HesapVar; Kaydet(); _ada.HesapYaz(); _ayarPenceresi?.HesapYaz(); };
        _ada = new(this);
        _ada.Show();
        _ada.Karsila();
        _ = Medya.BaslatAsync();
        _ = _ada.GucHazirlaAsync();
        _cihaz = new(Dispatcher);
        _cihaz.PilDegisti += _ada.PilUyarisi;
        _cihaz.BluetoothDegisti += _ada.CihazUyarisi;
        _cihaz.Baslat();
        _onPlan = new(Dispatcher, () => _ada.MonitorAlani, () => _ada.Tutamac);
        _onPlan.Degisti += GorunurlukAyarla;
        _gizlilik = new(Dispatcher);
        _gizlilik.Degisti += () => _ada.GizlilikDegisti(_gizlilik.Mikrofon, _gizlilik.Kamera);
        _gizlilik.Baslat();
        TepsiKur();
        _ = OturumBakAsync();
    }

    /// <summary>Hesap bağlı görünmüyorsa, Kada'nın tarayıcısında kayıtlı giriş var mı diye açılış yoğunluğu geçince bir kez bakılır.</summary>
    async Task OturumBakAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(8));
        if (!Ayarlar.YtTarayici) await YtMuzik.OturumBulAsync(true);
    }

    void BaslangiciKur()
    {
        if (Ayarlar.BaslangicKuruldu) return;
        try { BaslangictaAcilir = true; Ayarlar.BaslangicKuruldu = true; Kaydet(); }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { Gunluk.Yaz("Windows ile açılma kurulamadı", e); }
    }

    void TepsiKur()
    {
        using var akis = GetResourceStream(new Uri("pack://application:,,,/Assets/kada.ico")).Stream;
        var menu = new Forms.ContextMenuStrip();
        var gizle = new Forms.ToolStripMenuItem("Adayı gizle", null, (_, _) => { _elleGizli = !_elleGizli; GorunurlukAyarla(); });
        menu.Items.Add(gizle);
        var yt = new Forms.ToolStripMenuItem("YouTube Music'i kapat", null, (_, _) => YtMuzik.Kapat());
        menu.Items.Add(yt);
        menu.Items.Add("Ayarlar", null, (_, _) => AyarlariAc());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Çıkış", null, (_, _) => Shutdown());
        menu.Opening += (_, _) => { gizle.Checked = _elleGizli; yt.Visible = YtMuzik.Acik; };
        _tepsi = new() { Icon = new(akis, 16, 16), Text = "KADA", Visible = true, ContextMenuStrip = menu };
        _tepsi.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) AyarlariAc(); };
    }

    /// <summary>Pencere olayı kaçmış ya da gecikmiş olabilir; ada kendiliğinden açılmadan önce öndeki pencereye yeniden bakılır.</summary>
    public void OnPlanaBak() => _onPlan?.Kontrol();
    public void OnPlanDegistiyseBak() => _onPlan?.DegistiyseBak();

    void GorunurlukAyarla()
    {
        var p = _onPlan!;
        if (p.TamEkranVar) _bakimPenceresi?.Durdur("Tam ekran oyun ya da video açılınca tarama durdu.");
        // Oyun öndeyken işlemciyi ona bırak.
        try { using var ben = Process.GetCurrentProcess(); ben.PriorityClass = p.TamEkranVar ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal; } catch (System.ComponentModel.Win32Exception) { }
        _ada.Gizle(_elleGizli || (Ayarlar.TamEkrandaGizle && p.TamEkranVar)
            || Ayarlar.GizlenecekUygulamalar.Contains(p.Uygulama, StringComparer.OrdinalIgnoreCase));
        _ada.EnUsteAl();
    }

    public Task HesabaBaglanAsync() => _ada.HesabaBaglanAsync();

    public void AyarlariAc(bool yapayZeka = false, bool muzik = false)
    {
        if (yapayZeka || muzik) _ayarPenceresi?.Close(); // Adada seçilen hizmetle yeniden kurulur.
        if (_ayarPenceresi is null)
        {
            _ayarPenceresi = new(this);
            _ayarPenceresi.Closed += (_, _) => _ayarPenceresi = null;
            _ayarPenceresi.Show();
        }
        if (_ayarPenceresi.WindowState == WindowState.Minimized) _ayarPenceresi.WindowState = WindowState.Normal;
        _ayarPenceresi.Activate();
        if (yapayZeka) _ayarPenceresi.YapayZekayaKaydir();
        if (muzik) _ayarPenceresi.MuzigeKaydir();
    }

    public void BakimAc()
    {
        if (_bakimPenceresi is null)
        {
            _bakimPenceresi = new();
            _bakimPenceresi.Closed += (_, _) => _bakimPenceresi = null;
            _bakimPenceresi.Show();
        }
        if (_bakimPenceresi.WindowState == WindowState.Minimized) _bakimPenceresi.WindowState = WindowState.Normal;
        _bakimPenceresi.Activate();
    }

    public void AyarDegisti() { _ada.AyarlariUygula(); _onPlan?.Kontrol(); Kaydet(); }

    /// <summary>Kaydırıcı oynarken diske her adımda yazmamak için kısa süre bekler.</summary>
    public void Kaydet()
    {
        if (_kayit is null)
        {
            _kayit = new() { Interval = TimeSpan.FromMilliseconds(400) };
            _kayit.Tick += (_, _) => HemenKaydet();
        }
        _kayit.Stop(); _kayit.Start();
    }

    void HemenKaydet()
    {
        _kayit?.Stop();
        try { Ayarlar.Kaydet(AyarYolu); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Gunluk.Yaz("Ayar kaydı", e); }
    }

    public static bool BaslangictaAcilir
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(BaslangicAnahtari);
            using var onay = Registry.CurrentUser.OpenSubKey(BaslangicOnayi);
            // Görev Yöneticisi'nden kapatılan uygulamada bu değerin ilk baytı tektir.
            return k?.GetValue("Kada") is string && !(onay?.GetValue("Kada") is byte[] { Length: > 0 } b && (b[0] & 1) == 1);
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(BaslangicAnahtari);
            if (!value) { k.DeleteValue("Kada", false); return; }
            k.SetValue("Kada", $"\"{Environment.ProcessPath}\" {BaslangicArgumani}");
            using var onay = Registry.CurrentUser.OpenSubKey(BaslangicOnayi, true);
            onay?.DeleteValue("Kada", false);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_kayit?.IsEnabled == true) HemenKaydet();
        YtMuzik.Kapat();
        _tepsi?.Dispose();
        _onPlan?.Dispose();
        _cihaz?.Dispose();
        _gizlilik?.Dispose();
        Ses.Dispose();
        Sohbet.Durdur();
        Pano.SuruklenenleriSil();
        base.OnExit(e);
    }

    static int Onizleme(string klasor)
    {
        var u = new Uygulama();
        var sonuc = 0;
        u.Startup += (_, _) =>
        {
            try
            {
                u._ada = new(u);
                u._ada.Show();
                u._ada.Onizle(klasor);
                var a = new AyarPenceresi(u) { ShowActivated = false };
                a.Show();
                a.Onizle(Path.Combine(klasor, "10-ayarlar.png"));
                var b = new BakimPenceresi { ShowActivated = false };
                b.Show();
                b.Onizle(klasor);
            }
            catch (Exception e) { File.WriteAllText(Path.Combine(klasor, "hata.txt"), e.ToString()); sonuc = 1; }
            u.Shutdown(sonuc);
        };
        return u.Run();
    }
}
