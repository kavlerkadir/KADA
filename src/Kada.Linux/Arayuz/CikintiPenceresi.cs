using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Kada.Arayuz;

/// <summary>Kada gizliyken ekranın üst ortasında duran küçük çıkıntı. İmleç değince ada açılır; Wayland'da imleç başka türlü izlenemez.</summary>
public sealed class CikintiPenceresi : Window
{
    readonly Border _cizgi = new() { Height = 5, CornerRadius = new(0, 0, 5, 5), BorderThickness = new(1, 0, 1, 1), BorderBrush = Renkler.Beyaz(0x60), Background = Brushes.Black, VerticalAlignment = VerticalAlignment.Top, Width = 72 };
    public event Action? Degildi;
    public CikintiPenceresi()
    {
        AdaPenceresi.Cercevesiz(this);
        (Width, Height) = (120, 7);
        Content = new Panel { Background = Brushes.Transparent, Children = { _cizgi } };
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragEnterHandler(this, (_, _) => Degildi?.Invoke());
    }
    public bool Gorunsun { set => _cizgi.IsVisible = value; }
    protected override void OnPointerEntered(PointerEventArgs e) => Degildi?.Invoke();
}
