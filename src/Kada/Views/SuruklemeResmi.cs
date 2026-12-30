using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using Kada.Services;

namespace Kada.Views;

/// <summary>Panodan sürüklenen resmin imlecin yanında giden küçük hali. Fareyi geçirir, bırakmaya engel olmaz.</summary>
sealed class SuruklemeResmi : Window
{
    IntPtr _h;

    public SuruklemeResmi(BitmapSource resim)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowInTaskbar = false; ShowActivated = false; Topmost = true; IsHitTestVisible = false; Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight; Opacity = 0.85;
        WindowStartupLocation = WindowStartupLocation.Manual; Left = Top = -10000;
        var o = Math.Min(1, 110.0 / Math.Max(resim.PixelWidth, resim.PixelHeight));
        Content = new Border { Width = Math.Max(24, resim.PixelWidth * o), Height = Math.Max(24, resim.PixelHeight * o), CornerRadius = new(8), Background = new ImageBrush(resim) { Stretch = Stretch.UniformToFill } };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _h = new WindowInteropHelper(this).Handle;
        Native.SetWindowLongPtr(_h, Native.GWL_EXSTYLE, (IntPtr)((long)Native.GetWindowLongPtr(_h, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT));
    }

    public void Izle(object s, GiveFeedbackEventArgs e)
    {
        if (!IsVisible) Show();
        if (Native.GetCursorPos(out var p)) Native.SetWindowPos(_h, -1, p.X + 16, p.Y + 16, 0, 0, Native.SWP_NOACTIVATE | 0x1 /* NOSIZE */);
    }
}
