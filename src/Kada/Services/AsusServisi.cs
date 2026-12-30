using System.ComponentModel;
using System.Runtime.InteropServices;
using Kada.Core;
using Microsoft.Win32.SafeHandles;

namespace Kada.Services;

/// <summary>ASUS'un kendi kurduğu "ASUS System Control Interface" sürücüsüyle konuşur; KADA sürücü kurmaz, yönetici izni istemez.</summary>
public sealed class AsusServisi
{
    readonly Lock _kilit = new();
    SafeFileHandle? _aygit;

    public bool Mod { get; private set; }
    public bool Isik { get; private set; }

    public static bool Asus()
    {
        using var b = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        return b?.GetValue("SystemManufacturer") is string s && s.StartsWith("ASUS", StringComparison.OrdinalIgnoreCase);
    }

    public void Hazirla()
    {
        if (!Asus()) return;
        _aygit = CreateFileW(@"\\.\ATKACPI", 0xC0000000, 3, 0, 3, 0x80, 0);
        if (_aygit.IsInvalid) { Gunluk.Yaz($"ASUS arayüzü yok: {Marshal.GetLastPInvokeError()}"); return; }
        try { (Mod, Isik) = (Oku(AsusPaketi.FanModu) is not null, Oku(AsusPaketi.KlavyeIsigi) is not null); }
        catch (Win32Exception e) { Gunluk.Yaz("ASUS arayüzü", e); }
        Gunluk.Yaz($"ASUS: mod={Mod}, klavye ışığı={Isik}");
    }

    uint? Oku(uint ozellik) => AsusPaketi.Deger(Gonder(AsusPaketi.Oku(ozellik)));

    public bool ModYaz(GucModu m) => Mod && Yaz(AsusPaketi.ModYaz(m));
    public int? IsikOku() { try { return Isik && Oku(AsusPaketi.KlavyeIsigi) is { } d ? AsusPaketi.Kademe(d) : null; } catch (Win32Exception e) { Gunluk.Yaz("ASUS okuma", e); return null; } }
    public bool IsikYaz(int kademe) => Isik && Yaz(AsusPaketi.IsikYaz(kademe));

    bool Yaz(byte[] paket) { try { return AsusPaketi.Yazildi(Gonder(paket)); } catch (Win32Exception e) { Gunluk.Yaz("ASUS yazma", e); return false; } }

    byte[] Gonder(byte[] paket)
    {
        var yanit = new byte[16];
        lock (_kilit) if (!DeviceIoControl(_aygit!, 0x0022240C, paket, paket.Length, yanit, yanit.Length, out _, 0)) throw new Win32Exception();
        return yanit;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string ad, uint erisim, uint paylasim, IntPtr guvenlik, uint ac, uint nitelik, IntPtr sablon);
    [DllImport("kernel32", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint kod, byte[] giris, int girisBoy, byte[] cikis, int cikisBoy, out int donen, IntPtr es);
}
