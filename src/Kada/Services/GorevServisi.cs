using System.Runtime.InteropServices;
using Kada.Core;

namespace Kada.Services;

public enum KapatmaSonucu { Kapandi, PencereAcik, IzinYok }

/// <summary>
/// Uygulamayı kapatır: önce pencerelerine normal kapatma isteği gönderilir, böylece kaydedilmemiş iş için soru çıkabilir.
/// Pencereler kapanıp uygulama arka planda kalırsa süreç sonlandırılır. Açık kalan pencere ancak <c>zorla</c> ile sonlandırılır.
/// </summary>
public static class GorevServisi
{
    static readonly TimeSpan PencereSuresi = TimeSpan.FromSeconds(3), ArkaPlanSuresi = TimeSpan.FromSeconds(10);

    /// <summary>Aynı uygulamaya ait pencereler.</summary>
    public static List<IntPtr> Pencereleri(IntPtr h, IEnumerable<IntPtr> hepsi)
    {
        var bul = Surecler();
        var no = No(h);
        if (bul(no) is not { } s || Gorev.PencereyiKapatYeter(s.Yol)) return [h];
        var kok = Gorev.Kok(no, bul);
        return [.. hepsi.Where(x => x == h || Gorev.Kok(No(x), bul) == kok)];
    }

    public static async Task<KapatmaSonucu> KapatAsync(IntPtr h, IReadOnlyCollection<IntPtr> pencereler, bool zorla)
    {
        var bul = Surecler();
        var no = No(h);
        if (no == 0) return KapatmaSonucu.Kapandi;
        var yalnizPencere = bul(no) is not { } s || Gorev.PencereyiKapatYeter(s.Yol);
        if (yalnizPencere && zorla && MagazaSureci(h, no) is { } magaza) (no, yalnizPencere) = (magaza, false);

        // Tutamaçlar baştan alınır; beklerken numara başka bir sürece geçerse yanlış uygulama kapanmasın.
        // Yalnızca sonlandırma ve bekleme hakkı istenir: oyun korumaları fazlasını isteyen programdan şüphelenir.
        var hedefler = new List<IntPtr>();
        var izinYok = false;
        if (!yalnizPencere)
            foreach (var n in new[] { Gorev.Kok(no, bul), no }.Distinct())
                if (OpenProcess(0x100001, false, n) is var p && p != 0) hedefler.Add(p);
                else if (Marshal.GetLastWin32Error() == 5) izinYok = true;
        try
        {
            if (!zorla)
            {
                var ulasti = false;
                foreach (var x in pencereler) ulasti |= PostMessageW(x, 0x10 /* WM_CLOSE */, 0, 0) || Marshal.GetLastWin32Error() != 5;
                if (!ulasti) return KapatmaSonucu.IzinYok; // Yönetici olarak açılmış uygulama.
                if (!await Bekle(() => !pencereler.Any(IsWindowVisible), PencereSuresi)) return KapatmaSonucu.PencereAcik;
                // Pencere kapandıktan sonra ayarlarını yazıyor olabilir; kendiliğinden bitmesi için süre tanınır.
                if (await Bekle(() => hedefler.All(Bitti), ArkaPlanSuresi)) return KapatmaSonucu.Kapandi;
                if (pencereler.Any(IsWindowVisible)) return KapatmaSonucu.PencereAcik; // Bu arada yeniden açılmış.
            }
            foreach (var p in hedefler) if (!Bitti(p) && !TerminateProcess(p, 1) && !Bitti(p)) izinYok = true;
            return izinYok || (zorla && hedefler.Count == 0) ? KapatmaSonucu.IzinYok : KapatmaSonucu.Kapandi;
        }
        finally { foreach (var p in hedefler) CloseHandle(p); }
    }

    static bool Bitti(IntPtr surec) => WaitForSingleObject(surec, 0) == 0;

    static async Task<bool> Bekle(Func<bool> oldu, TimeSpan sure)
    {
        var son = Environment.TickCount64 + (long)sure.TotalMilliseconds;
        while (!oldu()) { if (Environment.TickCount64 > son) return false; await Task.Delay(150); }
        return true;
    }

    static uint No(IntPtr h) { Native.GetWindowThreadProcessId(h, out var no); return no; }

    /// <summary>Mağaza uygulamasının çerçevesi ortak süreçtedir, içindeki pencere uygulamanın kendisinindir.</summary>
    static uint? MagazaSureci(IntPtr h, uint cerceve)
    {
        if (Native.SinifAdi(h) != "ApplicationFrameWindow") return null;
        var c = FindWindowExW(h, 0, "Windows.UI.Core.CoreWindow", null);
        return c != 0 && No(c) is var n && n != 0 && n != cerceve ? n : null;
    }

    static Func<uint, Surec?> Surecler()
    {
        var ustler = new Dictionary<uint, uint>();
        var g = CreateToolhelp32Snapshot(2, 0);
        if (g != -1)
        {
            var e = new PROCESSENTRY32 { Boy = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
            for (var dolu = Process32FirstW(g, ref e); dolu; dolu = Process32NextW(g, ref e)) ustler[e.No] = e.Ust;
            CloseHandle(g);
        }
        var bilinen = new Dictionary<uint, Surec?>();
        return no =>
        {
            if (bilinen.TryGetValue(no, out var s)) return s;
            return bilinen[no] = ustler.TryGetValue(no, out var ust) && PencereServisi.SurecYolu(no) is { } y ? new Surec(no, ust, y.Yol, y.Baslangic) : null;
        };
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32 { public uint Boy, Kullanim, No; public IntPtr Yigin; public uint Modul, IsParcacigi, Ust; public int Oncelik; public uint Bayrak; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe; }
    [DllImport("kernel32")] static extern IntPtr CreateToolhelp32Snapshot(uint tur, uint no);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr g, ref PROCESSENTRY32 e);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr g, ref PROCESSENTRY32 e);
    [DllImport("kernel32", SetLastError = true)] static extern IntPtr OpenProcess(uint a, bool i, uint no);
    [DllImport("kernel32")] static extern bool TerminateProcess(IntPtr p, uint kod);
    [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("user32", SetLastError = true)] static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr ust, IntPtr sonra, string sinif, string? ad);
}
