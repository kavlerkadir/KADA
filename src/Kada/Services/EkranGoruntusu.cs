using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Kada.Core;

namespace Kada.Services;

public static class EkranGoruntusu
{
    public static BitmapSource Al(Dikdortgen d)
    {
        using var b = new System.Drawing.Bitmap(d.Sag - d.Sol, d.Alt - d.Ust, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(d.Sol, d.Ust, 0, 0, b.Size);
        var h = b.GetHbitmap();
        try { var s = Imaging.CreateBitmapSourceFromHBitmap(h, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); s.Freeze(); return s; }
        finally { DeleteObject(h); }
    }

    /// <summary>Windows'un kendi ekran görüntüsü klasörüne PNG olarak yazar, dosya yolunu döner.</summary>
    public static string Kaydet(BitmapSource r)
    {
        var yol = Path.Combine(Klasor(), $"KADA {DateTime.Now:yyyy-MM-dd HH.mm.ss.fff}.png");
        var k = new PngBitmapEncoder();
        k.Frames.Add(BitmapFrame.Create(r));
        using var f = new FileStream(yol, FileMode.CreateNew);
        k.Save(f);
        return yol;
    }

    static string Klasor()
    {
        var kimlik = new Guid("b7bede81-df94-4682-a7d8-57a52620b86f"); // FOLDERID_Screenshots
        if (SHGetKnownFolderPath(ref kimlik, 0x8000 /* yoksa oluştur */, 0, out var p) == 0)
            try { return Marshal.PtrToStringUni(p)!; } finally { Marshal.FreeCoTaskMem(p); }
        return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
    }

    /// <summary>Windows'un alan seçme aracını, kısayoluna basılmış gibi açar (Win+Shift+S).</summary>
    public static bool AlanSec()
    {
        ushort[] tus = [0x5B, 0x10, 0x53];
        var g = tus.Select(t => Tus(t, false)).Concat(tus.Reverse().Select(t => Tus(t, true))).ToArray();
        return SendInput((uint)g.Length, g, Marshal.SizeOf<GIRDI>()) == g.Length;
    }

    static GIRDI Tus(ushort vk, bool birak) => new() { Tur = 1, Vk = vk, Bayrak = birak ? 2u : 0 };

    // INPUT: birlik 8 bayta hizalıdır, en büyük üyesi (fare) 32 bayttır.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    struct GIRDI { [FieldOffset(0)] public uint Tur; [FieldOffset(8)] public ushort Vk; [FieldOffset(12)] public uint Bayrak; }

    [DllImport("user32")] static extern uint SendInput(uint n, GIRDI[] g, int boy);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr h);
    [DllImport("shell32")] static extern int SHGetKnownFolderPath(ref Guid k, uint bayrak, IntPtr kullanici, out IntPtr yol);
    [DllImport("dwmapi")] public static extern int DwmFlush();
}
