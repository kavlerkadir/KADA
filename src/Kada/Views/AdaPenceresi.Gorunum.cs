using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Kada.Core;
using Kada.Services;

namespace Kada.Views;

/// <summary>Adanın ne zaman göründüğü: kendini gizleme, oyunda kısayolla açılma.</summary>
public partial class AdaPenceresi
{
    readonly Spring _gorunur = new(1, 420, 40);
    readonly DispatcherTimer _tetik = new();
    /// <summary>Tam ekran oyun ya da kullanıcı isteği yüzünden hiç görünmemeli.</summary>
    bool _gizliIstek;
    /// <summary>Gizliyken kısayolla oyunun üstünde açıldı.</summary>
    bool _oyunUstunde;
    /// <summary>Kısayolla açıldı; imleç uzaklaşınca kapanmaz.</summary>
    bool _sabit;
    int _tetikSayi;

    public IntPtr Tutamac => _tutamac;
    bool _gizli => _gizliIstek && !_oyunUstunde;
    bool Gorunmeli => !_gizli && (_onizleme || !_u.Ayarlar.Saklan || _acik || _uyari is not null);
    double UyariEn => Math.Clamp(120 + (_uyari?.Yazi.Length ?? 0) * 7.2, 270, 420);

    public void Gizle(bool gizle)
    {
        if (gizle == _gizliIstek) return;
        _gizliIstek = gizle;
        _tetik.Interval = TimeSpan.FromMilliseconds(100);
        if (_oyunUstunde) return; // Kapanınca bakılır.
        if (gizle) Sakla(); else Yenile();
    }

    /// <summary>Kendini gizleyen ada ilk açılışta nerede olduğunu söyler.</summary>
    public void Karsila()
    {
        if (!_u.Ayarlar.Saklan) return;
        var k = _u.Ayarlar.Kisayol;
        Goster(new("\uE73E", k == "Kapalı" ? "KADA burada: fareyi üst ortaya getir" : $"KADA burada: fareyi üst ortaya getir ya da {k}", "", 5, Yesil));
    }

    /// <summary>Animasyonsuz, o anda kaybolur.</summary>
    void Sakla()
    {
        YaziyiBirak(false);
        _acik = _sabit = false;
        _acma.Stop(); _kapama.Stop();
        Yenile(); AnindaOtur();
    }

    void GorunurluguHazirla()
    {
        _gorunur.Target = Gorunmeli ? 1 : 0;
        if (!Gorunmeli || _tutamac == 0 || IsVisible || _onizleme) return;
        SaatYaz();
        Show();
        _cam?.Goster(_camAcik);
        EnUsteAl();
    }

    // ---- Çıkıntı ----

    CikintiPenceresi? _cikinti;

    void CikintiYaz()
    {
        if (_onizleme || _tutamac == 0) return;
        var gorun = _u.Ayarlar.Saklan && _u.Ayarlar.Cikinti && !_gizli && !Gorunmeli;
        if (!gorun) { if (_cikinti?.IsVisible == true) _cikinti.Hide(); return; }
        if (_cikinti is null) { _cikinti = new(); CikintiRenk(); }
        if (_cikinti.IsVisible) return;
        _cikinti.Show();
        CikintiYerlestir();
    }

    void CikintiRenk() { if (Resources["Zemin"] is System.Windows.Media.SolidColorBrush f) _cikinti?.Renk(System.Windows.Media.Color.FromRgb(f.Color.R, f.Color.G, f.Color.B)); }

    void CikintiYerlestir()
    {
        if (_cikinti is not { IsVisible: true }) return;
        Native.GetWindowRect(_tutamac, out var r);
        _cikinti.Yerlestir((r.L + r.R) / 2.0, (int)MonitorAlani.Ust, _piksel);
    }

    // ---- Kısayol ----

    void Kisayol()
    {
        if (_acik) { Kapat(); return; }
        _u.OnPlanaBak();
        _oyunUstunde = _gizliIstek;
        _sabit = true;
        Ac();
        OdakAl();
        // Oyunlar imleci gizleyip kendi penceresine kilitler. Odak adaya geçince bırakırlar; imleç de adanın üstüne alınır.
        if (_oyunUstunde) ImleciGetir();
    }

    async void ImleciGetir()
    {
        for (var i = 0; i < 3 && _acik; i++)
        {
            ClipCursor(0);
            Native.GetWindowRect(_tutamac, out var r);
            if (i == 0 || !ImlecUstte()) SetCursorPos((r.L + r.R) / 2, r.T + (int)(110 * _piksel));
            await Task.Delay(60);
        }
    }

    // ---- Üstüne gelince görünme ----

    /// <summary>
    /// İmleç ekranın üst kenarında, adanın yerinde kısa süre durursa adayı açar. Görünmez bir pencere koymak alttaki
    /// tıklamaları yutardı, fare kancası ise oyun korumalarını rahatsız edebilir; bu yüzden yalnızca imlecin yerine bakılır.
    /// </summary>
    void TetikKontrol()
    {
        if (_gizli)
        {
            // Oyun sürerken imlece bakılmaz; yalnızca kapandığı kaçırılmasın.
            _tetik.Interval = TimeSpan.FromSeconds(1);
            _u.OnPlanDegistiyseBak();
            return;
        }
        var m = MonitorAlani;
        Native.GetCursorPos(out var p);
        // İmleç yukarıdan uzaktayken seyrek bakmak yeter; boşta işlemciyi uyandırmaz.
        var ara = TimeSpan.FromMilliseconds(p.Y < m.Ust + 200 * _piksel ? 70 : 250);
        if (_tetik.Interval != ara) _tetik.Interval = ara;
        _u.OnPlanDegistiyseBak();
        if (p.Y > m.Ust + 2) { _tetikSayi = 0; return; }
        Native.GetWindowRect(_tutamac, out var r);
        if (p.Y < m.Ust || Math.Abs(p.X - (r.L + r.R) / 2.0) > 110 * _piksel) { _tetikSayi = 0; return; }
        var basili = GetAsyncKeyState(1) < 0;
        if (basili && PencereTasiniyor()) { _tetikSayi = 0; return; }
        // Tuş basılı bekliyorsa dosya sürükleniyordur: raf açılır.
        if (++_tetikSayi < (basili ? 7 : 2)) return;
        _tetikSayi = 0;
        _u.OnPlanaBak();
        if (_gizli) return;
        Ac(basili ? Sekme.Raf : null);
        _dosyaSurukleniyor = basili;
        _kapama.Start();
    }

    static bool PencereTasiniyor()
    {
        var g = new GUITHREADINFO { Boy = Marshal.SizeOf<GUITHREADINFO>() };
        return GetGUIThreadInfo(0, ref g) && (g.Bayrak & 2) != 0;
    }

    void KapamaKontrol()
    {
        if (_bizden || _yaziyor || _sabit) { _kapama.Stop(); return; }
        // Kada ile ekran kenarı arasındaki boşlukta fare olayı gelmez; imleç oradayken bakmaya devam edilir.
        if (ImlecUstte()) { if (IsMouseOver && !_dosyaSurukleniyor) _kapama.Stop(); return; }
        _kapama.Stop();
        Kapat();
    }

    /// <summary>İmleç adanın ya da onunla ekranın üst kenarı arasındaki boşluğun üstünde mi?</summary>
    bool ImlecUstte()
    {
        Native.GetCursorPos(out var p);
        Native.GetWindowRect(_tutamac, out var r);
        double x = (p.X - r.L) / _piksel - Canvas.GetLeft(Hap), y = (p.Y - r.T) / _piksel;
        return x >= 0 && x <= Hap.Width && p.Y >= MonitorAlani.Ust && y <= Hap.Height;
    }

    void IgneYaz()
    {
        var s = _u.Ayarlar.Saklan;
        IgneDugme.Content = s ? "\uE718" : "\uE77A";
        IgneDugme.ToolTip = s ? "Hep görünsün" : "Yalnızca üstüne gelince görünsün";
        System.Windows.Automation.AutomationProperties.SetName(IgneDugme, (string)IgneDugme.ToolTip);
    }

    void IgneTikla(object s, RoutedEventArgs e) { _u.Ayarlar.Saklan = !_u.Ayarlar.Saklan; _u.AyarDegisti(); }

    [StructLayout(LayoutKind.Sequential)]
    struct GUITHREADINFO { public int Boy; public uint Bayrak; public IntPtr Etkin, Odak, Tutan, Menu, Tasinan, Imlec; public Native.RECT Alan; }
    [DllImport("user32")] static extern bool GetGUIThreadInfo(uint is_, ref GUITHREADINFO g);
    [DllImport("user32")] static extern short GetAsyncKeyState(int tus);
    [DllImport("user32")] static extern bool ClipCursor(IntPtr alan);
    [DllImport("user32")] static extern bool SetCursorPos(int x, int y);
}
