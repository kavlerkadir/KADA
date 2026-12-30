using System.Numerics;
using System.Runtime.InteropServices;
using Windows.Graphics;
using Windows.System;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

namespace Kada.Services;

/// <summary>
/// Adanın hemen arkasında duran, arkasındaki görüntüyü bulanıklaştıran pencere. Bulanıklığı Windows'un kendi
/// görüntü birleştiricisi yapar; ekran görüntüsü alınmaz ve boştayken uygulama işlemci harcamaz.
/// </summary>
public sealed unsafe class CamPenceresi : IDisposable
{
    const uint WS_POPUP = 0x80000000, EX = 0x08000000 | 0x80 | 0x8 | 0x00200000; // NOACTIVATE, TOOLWINDOW, TOPMOST, NOREDIRECTIONBITMAP
    const int DWMWA_USE_HOSTBACKDROPBRUSH = 17;

    static object? _kuyruk; // İş parçacığı başına bir tane; uygulama boyunca yaşar.

    readonly Compositor _b;
    readonly DesktopWindowTarget _hedef;
    readonly ContainerVisual _kok;
    readonly (SpriteVisual Gorsel, CompositionRoundedRectangleGeometry Sekil) _hap;
    (int, int, int, int) _bolge;

    public IntPtr Tutamac { get; }

    CamPenceresi()
    {
        KuyrukKur();
        Tutamac = CreateWindowExW(EX, "Static", "Kada cam", WS_POPUP, 0, 0, 10, 10, 0, 0, 0, 0);
        if (Tutamac == 0) throw new System.ComponentModel.Win32Exception();
        var acik = 1;
        Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(Tutamac, DWMWA_USE_HOSTBACKDROPBRUSH, ref acik, 4));

        _b = new Compositor();
        _hedef = HedefKur(_b, Tutamac);
        _kok = _b.CreateContainerVisual();
        _hedef.Root = _kok;
        _hap = Parca(_b.CreateHostBackdropBrush());
    }

    /// <summary>Windows sürümü desteklemiyorsa null döner; ada o zaman bulanıklık olmadan çizilir.</summary>
    public static CamPenceresi? Olustur()
    {
        // HostBackdropBrush'ın masaüstü penceresinde çalışması Windows 11 ister.
        if (Environment.OSVersion.Version.Build < 22000) return null;
        try { return new(); }
        catch (Exception e) { Gunluk.Yaz("Cam görünümü kurulamadı", e); return null; }
    }

    (SpriteVisual, CompositionRoundedRectangleGeometry) Parca(CompositionBrush firca)
    {
        var v = _b.CreateSpriteVisual();
        v.Brush = firca;
        var g = _b.CreateRoundedRectangleGeometry();
        v.Clip = _b.CreateGeometricClip(g);
        _kok.Children.InsertAtTop(v);
        return (v, g);
    }

    public void Yerlestir(int x, int y, int en, int boy) =>
        Native.SetWindowPos(Tutamac, 0, x, y, en, boy, Native.SWP_NOACTIVATE | 0x4 /* NOZORDER */);

    public void Goster(bool goster) => ShowWindow(Tutamac, goster ? 4 : 0);

    /// <summary>Ölçüler pencere içi fiziksel piksel.</summary>
    public void Ciz(float saydamlik, float x, float en, float boy, float kose) => Ayarla(_hap, x, en, boy, kose, saydamlik);

    static void Ayarla((SpriteVisual Gorsel, CompositionRoundedRectangleGeometry Sekil) p, float x, float en, float boy, float kose, float saydamlik)
    {
        p.Gorsel.IsVisible = saydamlik > 0.01f;
        if (!p.Gorsel.IsVisible) return;
        p.Gorsel.Opacity = saydamlik;
        p.Gorsel.Offset = new Vector3(x, 0, 0);
        p.Gorsel.Size = new Vector2(en, boy);
        // Kenar pürüzü adanın çerçevesinin altında kalsın diye yarım piksel içeriden kırpılır.
        p.Sekil.Offset = new Vector2(0.5f);
        p.Sekil.Size = new Vector2(Math.Max(0, en - 1), Math.Max(0, boy - 1));
        p.Sekil.CornerRadius = new Vector2(Math.Max(0, kose - 0.5f));
    }

    /// <summary>Pencerenin fareyi tutan alanını adayla sınırlar; dışarısı alttaki pencereye kalır.</summary>
    public void Bolge(int sol, int ust, int sag, int alt)
    {
        if (_bolge == (sol, ust, sag, alt)) return;
        _bolge = (sol, ust, sag, alt);
        SetWindowRgn(Tutamac, CreateRectRgn(sol, ust, sag, alt), false);
    }

    static void KuyrukKur()
    {
        if (_kuyruk is not null || DispatcherQueue.GetForCurrentThread() is not null) return;
        var s = new KuyrukSecenek { Boy = sizeof(KuyrukSecenek), Tur = 2 /* geçerli iş parçacığı */, Daire = 0 };
        Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(s, out var p));
        _kuyruk = DispatcherQueueController.FromAbi(p);
    }

    static DesktopWindowTarget HedefKur(Compositor b, IntPtr pencere)
    {
        var kimlik = new Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"); // ICompositorDesktopInterop
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(((IWinRTObject)b).NativeObject.ThisPtr, in kimlik, out var arayuz));
        try
        {
            IntPtr hedef;
            var tablo = *(IntPtr**)arayuz;
            var olustur = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, IntPtr*, int>)tablo[3];
            Marshal.ThrowExceptionForHR(olustur(arayuz, pencere, 0, &hedef));
            return DesktopWindowTarget.FromAbi(hedef);
        }
        finally { Marshal.Release(arayuz); }
    }

    public void Dispose() { _hedef.Dispose(); _b.Dispose(); DestroyWindow(Tutamac); }

    [StructLayout(LayoutKind.Sequential)] struct KuyrukSecenek { public int Boy, Tur, Daire; }
    [DllImport("CoreMessaging")] static extern int CreateDispatcherQueueController(KuyrukSecenek s, out IntPtr denetleyici);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowExW(uint ex, string sinif, string ad, uint stil, int x, int y, int en, int boy, IntPtr ust, IntPtr menu, IntPtr ornek, IntPtr veri);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int k);
    [DllImport("user32")] static extern int SetWindowRgn(IntPtr h, IntPtr bolge, bool ciz);
    [DllImport("gdi32")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int oznitelik, ref int deger, int boy);
}
