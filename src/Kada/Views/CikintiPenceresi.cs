using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Kada.Core;
using Kada.Services;

namespace Kada.Views;

/// <summary>Kada gizliyken ekranın üst kenarında yerini gösteren küçük çıkıntı. Tıklamaları alttaki pencereye geçirir.</summary>
sealed class CikintiPenceresi : Window
{
    const double En = 72, Boy = 6;
    readonly Border _govde = new() { CornerRadius = new(0, 0, 6, 6), BorderThickness = new(1, 0, 1, 1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x73, 255, 255, 255)) };
    IntPtr _tutamac;

    public CikintiPenceresi()
    {
        (Title, WindowStyle, ResizeMode, AllowsTransparency, Background) = ("KADA çıkıntısı", WindowStyle.None, ResizeMode.NoResize, true, null);
        (ShowInTaskbar, ShowActivated, Focusable, IsHitTestVisible, Topmost) = (false, false, false, false, true);
        (Width, Height, Left, Top) = (En, Boy, -30000, -30000);
        Content = _govde;
        _tutamac = new WindowInteropHelper(this).EnsureHandle();
        var stil = Native.GetWindowLongPtr(_tutamac, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(_tutamac, Native.GWL_EXSTYLE, (IntPtr)(stil | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TRANSPARENT));
    }

    public void Renk(Color c) { var f = new SolidColorBrush(c); f.Freeze(); _govde.Background = f; }

    /// <param name="orta">Adanın ortası, ekran pikseli</param>
    public void Yerlestir(double orta, int ust, double piksel)
    {
        int en = (int)Math.Round(En * piksel), boy = (int)Math.Round(Boy * piksel);
        Native.SetWindowPos(_tutamac, Native.HWND_TOPMOST, (int)Math.Round(orta - en / 2.0), ust, en, boy, Native.SWP_NOACTIVATE);
    }

    public void EnUsteAl()
    {
        if (IsVisible) Native.SetWindowPos(_tutamac, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOACTIVATE);
    }
}
