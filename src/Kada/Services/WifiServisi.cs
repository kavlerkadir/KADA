using System.Runtime.InteropServices;
using System.Text;
using Kada.Core;

namespace Kada.Services;

public enum WifiSonuc { Tamam, KonumIzni, KartYok, Hata }
public enum BaglantiSonucu { Tamam, ParolaYanlis, Olmadi }

/// <summary>Windows'un belgelenmiş Wi-Fi arayüzü (wlanapi). Parola yalnızca Windows'a verilir; Kada saklamaz ve kaydına yazmaz.</summary>
public static class WifiServisi
{
    const int ErisimYok = 5, Acm = 8, BaglantiBitti = 10;

    public static (WifiSonuc Sonuc, List<WifiAgi> Aglar) Listele(bool tara)
    {
        try
        {
            using var k = new Baglam();
            if (k.Kart is not { } kart) return (WifiSonuc.KartYok, []);
            if (tara) WlanScan(k.Tutamac, kart, 0, 0, 0);
            var h = WlanGetAvailableNetworkList(k.Tutamac, kart, 0, 0, out var p);
            if (h == ErisimYok) return (WifiSonuc.KonumIzni, []);
            if (h != 0) { if (h != unchecked((int)0x80342002)) Gunluk.Yaz($"Wi-Fi listesi: {h}"); return (WifiSonuc.Hata, []); }
            try { return (WifiSonuc.Tamam, Kablosuz.Sirala(Coz(p))); }
            finally { WlanFreeMemory(p); }
        }
        catch (Exception e) { Gunluk.Yaz("Wi-Fi listesi", e); return (WifiSonuc.Hata, []); }
    }

    static List<WifiAgi> Coz(IntPtr p)
    {
        // WLAN_AVAILABLE_NETWORK: 628 bayt; alanların yeri wlanapi.h'dan.
        const int boy = 628;
        var liste = new List<WifiAgi>();
        var adet = Marshal.ReadInt32(p);
        for (var i = 0; i < adet; i++)
        {
            var o = p + 8 + i * boy;
            var ssid = new byte[Math.Clamp(Marshal.ReadInt32(o, 512), 0, 32)];
            Marshal.Copy(o + 516, ssid, 0, ssid.Length);
            if (Marshal.ReadInt32(o, 548) != 1) continue; // Yalnızca erişim noktaları.
            var profil = Marshal.PtrToStringUni(o);
            var (dogrulama, bayrak) = (Marshal.ReadInt32(o, 612), Marshal.ReadInt32(o, 620));
            liste.Add(new(Encoding.UTF8.GetString(ssid), Marshal.ReadInt32(o, 604), Kablosuz.Guvenlik(Marshal.ReadInt32(o, 608) != 0, dogrulama),
                (bayrak & 1) != 0, string.IsNullOrEmpty(profil) ? null : profil, dogrulama, Marshal.ReadInt32(o, 616)));
        }
        return liste;
    }

    /// <summary>Kayıtlı ağa profiliyle, yeni ağa parolayla bağlanır. Olmayan bağlantının yeni profili geride bırakılmaz.</summary>
    public static BaglantiSonucu Baglan(WifiAgi ag, string? parola)
    {
        try
        {
            using var k = new Baglam();
            if (k.Kart is not { } kart) return BaglantiSonucu.Olmadi;
            var profil = ag.Profil ?? ag.Ad;
            var yeni = ag.Profil is null;
            if (yeni)
            {
                var xml = Kablosuz.ProfilXml(ag.Ad, ag.Dogrulama, ag.Sifreleme, parola);
                var h = WlanSetProfile(k.Tutamac, kart, 0, xml, null, false, 0, out _);
                if (h == ErisimYok) h = WlanSetProfile(k.Tutamac, kart, 2, xml, null, false, 0, out _); // Yalnızca bu kullanıcı için
                if (h == 183) yeni = false; // Aynı adda profil zaten var; ona dokunulmaz.
                else if (h != 0) { Gunluk.Yaz($"Wi-Fi profili: {h}"); return BaglantiSonucu.Olmadi; }
            }
            using var bitti = new ManualResetEventSlim();
            var neden = -1;
            WLAN_NOTIFICATION_CALLBACK dinle = (ref WLAN_NOTIFICATION_DATA d, IntPtr _) =>
            {
                if (d.Source != Acm || d.Code != BaglantiBitti || d.Size < 564 || d.Data == 0 || Marshal.PtrToStringUni(d.Data + 4) != profil) return;
                neden = Marshal.ReadInt32(d.Data, 560);
                bitti.Set();
            };
            WlanRegisterNotification(k.Tutamac, Acm, false, dinle, 0, 0, out _);
            try
            {
                var c = new WLAN_CONNECTION_PARAMETERS { Mode = 0, Profile = profil, BssType = 1 };
                var h = WlanConnect(k.Tutamac, kart, ref c, 0);
                if (h != 0) Gunluk.Yaz($"Wi-Fi bağlantısı: {h}");
                else bitti.Wait(TimeSpan.FromSeconds(25));
            }
            finally
            {
                WlanRegisterNotification(k.Tutamac, 0, false, null, 0, 0, out _); // Süren bildirimler bitene kadar bekler.
                GC.KeepAlive(dinle);
            }
            if (neden == 0) return BaglantiSonucu.Tamam;
            Gunluk.Yaz($"Wi-Fi bağlanamadı, neden=0x{neden:X}");
            if (yeni) WlanDeleteProfile(k.Tutamac, kart, profil, 0);
            // MSMSEC nedenleri (WLAN_REASON_CODE_MSMSEC_BASE = 0x40000) güvenlik adımında takıldığını gösterir.
            return parola is not null && neden is >= 0x40000 and < 0x50000 ? BaglantiSonucu.ParolaYanlis : BaglantiSonucu.Olmadi;
        }
        catch (Exception e) { Gunluk.Yaz("Wi-Fi bağlantısı", e); return BaglantiSonucu.Olmadi; }
    }

    public static void Kes()
    {
        try { using var k = new Baglam(); if (k.Kart is { } kart) WlanDisconnect(k.Tutamac, kart, 0); }
        catch (Exception e) { Gunluk.Yaz("Wi-Fi kesme", e); }
    }

    sealed class Baglam : IDisposable
    {
        public readonly IntPtr Tutamac;
        public readonly Guid? Kart;

        public Baglam()
        {
            var h = WlanOpenHandle(2, 0, out _, out Tutamac);
            if (h != 0) return;
            if (WlanEnumInterfaces(Tutamac, 0, out var p) != 0) return;
            try { if (Marshal.ReadInt32(p) > 0) Kart = Marshal.PtrToStructure<Guid>(p + 8); }
            finally { WlanFreeMemory(p); }
        }

        public void Dispose() { if (Tutamac != 0) WlanCloseHandle(Tutamac, 0); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WLAN_CONNECTION_PARAMETERS { public int Mode; [MarshalAs(UnmanagedType.LPWStr)] public string Profile; public IntPtr Ssid, BssidList; public int BssType, Flags; }
    [StructLayout(LayoutKind.Sequential)]
    struct WLAN_NOTIFICATION_DATA { public int Source, Code; public Guid Interface; public int Size; public IntPtr Data; }
    delegate void WLAN_NOTIFICATION_CALLBACK(ref WLAN_NOTIFICATION_DATA veri, IntPtr baglam);

    [DllImport("wlanapi")] static extern int WlanOpenHandle(int surum, IntPtr r, out int anlasilan, out IntPtr tutamac);
    [DllImport("wlanapi")] static extern int WlanCloseHandle(IntPtr t, IntPtr r);
    [DllImport("wlanapi")] static extern int WlanEnumInterfaces(IntPtr t, IntPtr r, out IntPtr liste);
    [DllImport("wlanapi")] static extern int WlanScan(IntPtr t, in Guid kart, IntPtr ssid, IntPtr ie, IntPtr r);
    [DllImport("wlanapi")] static extern int WlanGetAvailableNetworkList(IntPtr t, in Guid kart, int bayrak, IntPtr r, out IntPtr liste);
    [DllImport("wlanapi", CharSet = CharSet.Unicode)] static extern int WlanSetProfile(IntPtr t, in Guid kart, int bayrak, string xml, string? guvenlik, bool ustuneYaz, IntPtr r, out int neden);
    [DllImport("wlanapi", CharSet = CharSet.Unicode)] static extern int WlanDeleteProfile(IntPtr t, in Guid kart, string ad, IntPtr r);
    [DllImport("wlanapi")] static extern int WlanConnect(IntPtr t, in Guid kart, ref WLAN_CONNECTION_PARAMETERS p, IntPtr r);
    [DllImport("wlanapi")] static extern int WlanDisconnect(IntPtr t, in Guid kart, IntPtr r);
    [DllImport("wlanapi")] static extern int WlanRegisterNotification(IntPtr t, int kaynak, bool tekrarsiz, WLAN_NOTIFICATION_CALLBACK? geri, IntPtr baglam, IntPtr r, out int onceki);
    [DllImport("wlanapi")] static extern void WlanFreeMemory(IntPtr p);
}
