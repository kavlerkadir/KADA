using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Kada.Services;

public sealed record AcikPencere(IntPtr Tutamac, string Baslik, BitmapSource? Simge);

/// <summary>Görev çubuğunda görünen pencereleri listeler ve öne getirir.</summary>
public static class PencereServisi
{
    delegate bool Enum_(IntPtr h, IntPtr l);

    /// <summary>Yanıt vermeyen pencereler beklettiği için arka planda çağrılmalıdır.</summary>
    public static List<AcikPencere> Listele(IReadOnlyDictionary<IntPtr, BitmapSource?> bilinen)
    {
        var liste = new List<AcikPencere>();
        EnumWindows((h, _) =>
        {
            if (Uygun(h, out var baslik))
                liste.Add(new(h, baslik, bilinen.TryGetValue(h, out var s) ? s : Simge(h)));
            return true;
        }, 0);
        return liste;
    }

    static bool Uygun(IntPtr h, out string baslik)
    {
        baslik = "";
        if (!IsWindowVisible(h)) return false;
        var ex = (long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
        var gorevde = (ex & 0x40000) != 0; // WS_EX_APPWINDOW
        if (!gorevde && ((ex & Native.WS_EX_TOOLWINDOW) != 0 || (ex & Native.WS_EX_NOACTIVATE) != 0 || GetWindow(h, 4) != 0)) return false;
        if (DwmGetWindowAttribute(h, 14, out var gizli, 4) == 0 && gizli != 0) return false; // Askıdaki mağaza uygulamaları
        if (Native.SinifAdi(h) == "Progman") return false;
        Native.GetWindowThreadProcessId(h, out var pid);
        if (pid == Environment.ProcessId) return false;
        var sb = new StringBuilder(256);
        InternalGetWindowText(h, sb, 256); // Pencereye ileti göndermez, takılmaz.
        baslik = sb.ToString();
        return baslik.Length > 0;
    }

    static BitmapSource? Simge(IntPtr h)
    {
        try
        {
            Native.GetWindowThreadProcessId(h, out var pid);
            if ((UygulamaKimligi(h) ?? SurecKimligi(pid)) is { } kimlik && KabukSimgesi(@"shell:AppsFolder\" + kimlik) is { } magaza) return magaza;
            if (SendMessageTimeoutW(h, 0x7F, 1, 0, 2, 60, out var i) != 0 && i != 0) return Cevir(i, false);
            if ((i = GetClassLongPtrW(h, -14)) != 0) return Cevir(i, false);
            if (Native.SinifAdi(h) == "ApplicationFrameWindow") return null; // Bütün mağaza uygulamalarında aynı süreçtir.
            return SurecYolu(pid) is { } y ? KabukSimgesi(y.Yol) ?? DosyaSimgesi(y.Yol) : null;
        }
        catch (Exception e) when (e is COMException or ArgumentException or System.ComponentModel.Win32Exception) { return null; }
    }

    public static (string Yol, DateTime Baslangic)? SurecYolu(uint pid)
    {
        var p = OpenProcess(0x1000, false, pid);
        if (p == 0) return null;
        try
        {
            var yol = new StringBuilder(1024);
            var boy = yol.Capacity;
            if (!QueryFullProcessImageNameW(p, 0, yol, ref boy)) return null;
            return (yol.ToString(), GetProcessTimes(p, out var ilk, out _, out _, out _) ? DateTime.FromFileTimeUtc(ilk) : default);
        }
        finally { CloseHandle(p); }
    }

    /// <summary>Pencerenin kendi bildirdiği uygulama kimliği (mağaza ve tarayıcı uygulamalarında vardır).</summary>
    static string? UygulamaKimligi(IntPtr h)
    {
        var tur = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(h, ref tur, out var depo) != 0) return null;
        try
        {
            var anahtar = new PROPERTYKEY { Bicim = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), No = 5 };
            if (depo.GetValue(ref anahtar, out var v) != 0) return null;
            try { return v.Tur == 31 ? Marshal.PtrToStringUni(v.Deger) : null; } finally { PropVariantClear(ref v); }
        }
        finally { Marshal.ReleaseComObject(depo); }
    }

    internal static string? SurecKimligi(uint pid)
    {
        var p = OpenProcess(0x1000, false, pid);
        if (p == 0) return null;
        try
        {
            var n = 512;
            var sb = new StringBuilder(n);
            return GetApplicationUserModelId(p, ref n, sb) == 0 ? sb.ToString() : null;
        }
        catch (EntryPointNotFoundException) { return null; } // Wine
        finally { CloseHandle(p); }
    }

    /// <summary>Başlat menüsünde görünen simge.</summary>
    public static BitmapSource? KabukSimgesi(string yol)
    {
        var tur = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(yol, 0, ref tur, out var oge) != 0) return null;
        try
        {
            if (oge.GetImage(new() { En = 64, Boy = 64 }, 4 /* yalnızca simge */, out var resim) != 0) return null;
            try { var b = Imaging.CreateBitmapSourceFromHBitmap(resim, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return Bos(b) ? null : b; }
            finally { DeleteObject(resim); }
        }
        finally { Marshal.ReleaseComObject(oge); }
    }

    /// <summary>Kabuk bazen hata vermeden tamamen saydam bir resim döndürür.</summary>
    static bool Bos(BitmapSource b)
    {
        if (b.Format.BitsPerPixel != 32) return false;
        var p = new uint[b.PixelWidth * b.PixelHeight];
        b.CopyPixels(p, b.PixelWidth * 4, 0);
        return p.All(x => x == 0);
    }

    /// <summary>
    /// Kabuk, simgesini bulamadığı uygulama için Windows'un genel program ya da boş sayfa simgesini verir. Mağaza uygulamalarının
    /// simgesi başka yerden geldiği için bu soru onlara sorulmaz.
    /// </summary>
    public static bool GenelSimge(string yol)
    {
        if (SHParseDisplayName(yol, 0, out var pidl, 0, out _) != 0) return true;
        try
        {
            var b = new SHFILEINFO();
            var n = Marshal.SizeOf<SHFILEINFO>();
            if (SHGetFileInfoW(pidl, 0, ref b, n, 0x4000 | 0x8) == 0) return true;
            var sira = b.Sira;
            return new[] { "a.exe", "a.adabilinmeyen" }.Any(ad => SHGetFileInfoW(ad, 0x80, ref b, n, 0x4000 | 0x10) != 0 && b.Sira == sira);
        }
        finally { Marshal.FreeCoTaskMem(pidl); }
    }

    /// <summary>.ico, .exe ve .dll içindeki belirli bir simge.</summary>
    public static BitmapSource? YerdenSimge(string dosya, int sira)
    {
        if (!File.Exists(dosya)) return null;
        var s = new IntPtr[1];
        return PrivateExtractIconsW(dosya, sira, 64, 64, s, null, 1, 0) is > 0 and not uint.MaxValue && s[0] != 0 ? Cevir(s[0], true) : null;
    }

    /// <summary>Dosyanın içinde simge yoksa Windows'un genel program simgesi yerine null döner.</summary>
    public static BitmapSource? KendiSimgesi(string exe) => ExtractIconExW(exe, -1, 0, 0, 0) > 0 ? KabukSimgesi(exe) ?? DosyaSimgesi(exe) : null;

    public static BitmapSource? DosyaSimgesi(string yol)
    {
        var b = new SHFILEINFO();
        return SHGetFileInfoW(yol, 0, ref b, Marshal.SizeOf<SHFILEINFO>(), 0x100) != 0 && b.Simge != 0 ? Cevir(b.Simge, true) : null;
    }

    static BitmapSource Cevir(IntPtr simge, bool sil)
    {
        try { var b = Imaging.CreateBitmapSourceFromHIcon(simge, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return b; }
        finally { if (sil) DestroyIcon(simge); }
    }

    public static void OneGetir(IntPtr h)
    {
        if (IsIconic(h)) ShowWindowAsync(h, 9);
        SetForegroundWindow(h);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO { public IntPtr Simge; public int Sira; public uint Oz; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Ad; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string Tur; }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern uint ExtractIconExW(string dosya, int sira, IntPtr buyuk, IntPtr kucuk, uint adet);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string ad, IntPtr baglam, out IntPtr pidl, uint istenen, out uint oz);
    [DllImport("shell32")] static extern IntPtr SHGetFileInfoW(IntPtr pidl, uint a, ref SHFILEINFO b, int n, uint f);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIconsW(string dosya, int sira, int en, int boy, IntPtr[] simgeler, uint[]? nolar, uint adet, uint bayrak);
    [DllImport("user32")] static extern bool EnumWindows(Enum_ f, IntPtr l);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h, uint k);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int InternalGetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")] static extern IntPtr SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr s);
    [DllImport("user32")] static extern IntPtr GetClassLongPtrW(IntPtr h, int i);
    [DllImport("user32")] static extern bool ShowWindowAsync(IntPtr h, int k);
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")] static extern bool DestroyIcon(IntPtr h);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
    [DllImport("kernel32")] static extern IntPtr OpenProcess(uint a, bool i, uint pid);
    [DllImport("kernel32")] static extern bool GetProcessTimes(IntPtr p, out long ilk, out long son, out long cekirdek, out long kullanici);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr p, uint f, StringBuilder s, ref int n);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfoW(string y, uint a, ref SHFILEINFO b, int n, uint f);

    [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid Bicim; public uint No; }
    [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort Tur; ushort _a, _b, _c; public IntPtr Deger; IntPtr _d; }
    [StructLayout(LayoutKind.Sequential)] struct OLCU { public int En, Boy; }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint n);
        [PreserveSig] int GetAt(uint i, out PROPERTYKEY k);
        [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(OLCU o, int bayrak, out IntPtr resim); }

    [DllImport("shell32")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid tur, out IPropertyStore depo);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string yol, IntPtr baglam, ref Guid tur, out IShellItemImageFactory oge);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr p, ref int n, StringBuilder s);
    [DllImport("ole32")] static extern int PropVariantClear(ref PROPVARIANT v);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr h);
}
