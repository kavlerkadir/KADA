using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Kada.Services;

/// <summary>Klavyenin ışık arayüzü (HID). Tuş vuruşlarının geldiği arayüzlere dokunulmaz.</summary>
public sealed class HidAygit : IDisposable
{
    readonly SafeFileHandle _h;
    public ushort Urun { get; }
    public ushort KullanimSayfasi { get; }
    public int OzellikBoyu { get; }

    HidAygit(SafeFileHandle h, ushort urun, ushort sayfa, int boy) => (_h, Urun, KullanimSayfasi, OzellikBoyu) = (h, urun, sayfa, boy);

    /// <summary>Koşula uyan ilk arayüz. Hiçbir arayüze yazılmaz, yalnızca tanımları okunur.</summary>
    public static HidAygit? Bul(ushort uretici, Func<HidAygit, bool> uygun)
    {
        HidD_GetHidGuid(out var sinif);
        var liste = SetupDiGetClassDevsW(ref sinif, 0, 0, 0x12);
        if (liste == -1) return null;
        try
        {
            var a = new Arayuz { Boy = Marshal.SizeOf<Arayuz>() };
            for (var i = 0; SetupDiEnumDeviceInterfaces(liste, 0, ref sinif, i, ref a); i++)
            {
                SetupDiGetDeviceInterfaceDetailW(liste, ref a, 0, 0, out var boy, 0);
                if (boy is < 8 or > 4096) continue;
                var tampon = Marshal.AllocHGlobal(boy);
                string? yol;
                try
                {
                    Marshal.WriteInt32(tampon, IntPtr.Size == 8 ? 8 : 6);
                    yol = SetupDiGetDeviceInterfaceDetailW(liste, ref a, tampon, boy, out _, 0) ? Marshal.PtrToStringUni(tampon + 4) : null;
                }
                finally { Marshal.FreeHGlobal(tampon); }
                if (yol is null || !yol.Contains($"vid_{uretici:x4}", StringComparison.OrdinalIgnoreCase)) continue;
                var h = CreateFileW(yol, 0xC0000000, 3, 0, 3, 0, 0);
                if (h.IsInvalid) { h.Dispose(); continue; }
                if (Tani(h, uretici) is { } d) { if (uygun(d)) return d; d.Dispose(); } else h.Dispose();
            }
            return null;
        }
        finally { SetupDiDestroyDeviceInfoList(liste); }
    }

    static HidAygit? Tani(SafeFileHandle h, ushort uretici)
    {
        var o = new Kimlik { Boy = Marshal.SizeOf<Kimlik>() };
        if (!HidD_GetAttributes(h, ref o) || o.Uretici != uretici || !HidD_GetPreparsedData(h, out var veri)) return null;
        try
        {
            var y = new ushort[32]; // HIDP_CAPS: kullanım, sayfa, giriş, çıkış ve özellik raporu boyları
            return HidP_GetCaps(veri, y) == 0x00110000 ? new(h, o.Urun, y[1], y[4]) : null;
        }
        finally { HidD_FreePreparsedData(veri); }
    }

    public void OzellikYaz(byte[] rapor) { if (!HidD_SetFeature(_h, rapor, rapor.Length)) throw new Win32Exception(); }
    public void Dispose() => _h.Dispose();

    [StructLayout(LayoutKind.Sequential)] struct Arayuz { public int Boy; public Guid Sinif; public int Bayrak; public IntPtr Ayrilmis; }
    [StructLayout(LayoutKind.Sequential)] struct Kimlik { public int Boy; public ushort Uretici, Urun, Surum; }
    [DllImport("hid")] static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref Kimlik o);
    [DllImport("hid")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr veri);
    [DllImport("hid")] static extern bool HidD_FreePreparsedData(IntPtr veri);
    [DllImport("hid")] static extern int HidP_GetCaps(IntPtr veri, [Out] ushort[] yetenek);
    [DllImport("hid", SetLastError = true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] rapor, int boy);
    [DllImport("setupapi")] static extern IntPtr SetupDiGetClassDevsW(ref Guid sinif, IntPtr ad, IntPtr pencere, int bayrak);
    [DllImport("setupapi")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr liste, IntPtr aygit, ref Guid sinif, int sira, ref Arayuz a);
    [DllImport("setupapi")] static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr liste, ref Arayuz a, IntPtr ayrinti, int boy, out int gereken, IntPtr aygit);
    [DllImport("setupapi")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr liste);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string ad, uint erisim, uint paylasim, IntPtr guvenlik, uint ac, uint nitelik, IntPtr sablon);
}
