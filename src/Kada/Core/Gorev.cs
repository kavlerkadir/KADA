namespace Kada.Core;

public readonly record struct Surec(uint No, uint Ust, string Yol, DateTime Baslangic);

/// <summary>"Görevi sonlandır" hangi süreci hedefler?</summary>
public static class Gorev
{
    /// <summary>
    /// Pencereyi açan yardımcı süreçten uygulamanın asıl sürecine çıkar (ör. Steam'in penceresi steamwebhelper.exe'nindir).
    /// Yalnızca aynı exe'ye ya da üst klasördeki exe'ye çıkılır; Steam'den açılan oyun Steam sayılmaz.
    /// </summary>
    public static uint Kok(uint no, Func<uint, Surec?> bul)
    {
        for (var adim = 0; adim < 8; adim++)
        {
            if (bul(no) is not { Yol.Length: > 0 } s || s.Ust == 0 || bul(s.Ust) is not { Yol.Length: > 0 } u) return no;
            if (u.Baslangic > s.Baslangic) return no; // Asıl üst süreç kapanmış, numarası başkasına verilmiş.
            var klasor = u.Yol[..(u.Yol.LastIndexOf('\\') + 1)];
            if (klasor.Length <= 3 || !s.Yol.StartsWith(klasor, StringComparison.OrdinalIgnoreCase) || PencereyiKapatYeter(u.Yol)) return no;
            if (s.Yol.IndexOf(@"\steamapps\", StringComparison.OrdinalIgnoreCase) is >= 0 and var i && i >= klasor.Length - 1) return no;
            no = u.No;
        }
        return no;
    }

    /// <summary>Bunların süreci Windows'un masaüstünü ya da bütün mağaza uygulamalarını taşır; asla sonlandırılmaz.</summary>
    public static bool PencereyiKapatYeter(string yol) =>
        yol[(yol.LastIndexOf('\\') + 1)..].ToLowerInvariant() is "explorer.exe" or "applicationframehost.exe" or "svchost.exe" or "sihost.exe" or "dwm.exe" or "winlogon.exe" or "csrss.exe" or "wininit.exe" or "services.exe" or "lsass.exe";
}
