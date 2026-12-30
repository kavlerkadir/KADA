namespace Kada.Core;

public enum AcilisOneri { Kapatabilirsin, SanaKalmis, AcikKalsin, Kilitli, Bilinmiyor }

/// <summary>Bakım taramasının Windows'a bağlı olmayan kararları. Hiçbir şey silmez, yalnızca sınıflandırır.</summary>
public static class Bakim
{
    public const long BuyukDosya = 500L * 1024 * 1024;
    public const long BuyukKlasor = 1024L * 1024 * 1024;
    public static readonly TimeSpan GeciciYasi = TimeSpan.FromDays(7), IndirilenYasi = TimeSpan.FromDays(90);

    /// <summary>Arşivden çıkan dosyanın değişme tarihi eski kalır; bu yüzden diske geldiği güne de bakılır.</summary>
    public static bool Eski(DateTime olusma, DateTime degisme, DateTime simdi, TimeSpan yas) => (olusma > degisme ? olusma : degisme) < simdi - yas;

    /// <summary>Görev Yöneticisi'nin kaydı: ilk baytı tek olan kapalıdır, kaydı olmayan açıktır.</summary>
    public static bool AcilisAcik(byte[]? onay) => onay is not { Length: > 0 } || (onay[0] & 1) == 0;

    /// <summary>Mağaza uygulamalarının açılış durumu: 2 açık, 4 kurum ayarıyla açık.</summary>
    public static bool MagazaAcik(int durum) => durum is 2 or 4;

    /// <summary>Açılış komutundan exe yolunu ayırır. Tırnaksız ve boşluklu yollar da olur.</summary>
    public static string KomutYolu(string komut)
    {
        komut = komut.Trim();
        if (komut.StartsWith('"')) return komut.IndexOf('"', 1) is > 0 and var s ? komut[1..s] : komut[1..];
        var n = komut.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        while (n >= 0 && n + 4 < komut.Length && komut[n + 4] is not (' ' or ',' or '\t')) n = komut.IndexOf(".exe", n + 4, StringComparison.OrdinalIgnoreCase);
        return n >= 0 ? komut[..(n + 4)] : komut.Split(' ')[0];
    }

    static readonly (string[] Izler, AcilisOneri Oneri, string Neden)[] Bilinenler =
    [
        (["vanguard", "vgtray", "vgc.exe", "faceit", "easyanticheat", "battleye", "beservice"], AcilisOneri.Kilitli, "Oyun koruması, dokunulmaz"),
        (["securityhealth", "windows defender", "msascui"], AcilisOneri.AcikKalsin, "Windows güvenliği"),
        (["rtkaud", "ravcpl", "ravbg", "realtek", "nahimic", "dolby", "synaptics", "syntp", "etdctrl"], AcilisOneri.AcikKalsin, "Ses ya da dokunmatik yüzey sürücüsü"),
        (["excalibur", "controlcenter", "control center"], AcilisOneri.AcikKalsin, "Laptopun kendi kontrol programı"),
        (["onedrive", "googledrivefs", "dropbox"], AcilisOneri.SanaKalmis, "Kapatırsan dosyaların sen açana kadar eşitlenmez"),
        (["lghub", "logioptions", "razer", "steelseries", "icue", "hyperx", "ngenuity"], AcilisOneri.SanaKalmis, "Fare, klavye ya da kulaklık ayarların buna bağlı olabilir"),
        (["steam.exe", "epicgameslauncher", "eadesktop", "ealauncher", "upc.exe", "ubisoft", "riotclient", "galaxyclient", "battle.net", "rockstar"], AcilisOneri.Kapatabilirsin, "Oyun açınca kendisi açılır"),
        (["discord", "spotify", "whatsapp", "telegram", "skype", "teams", "slack", "zoom"], AcilisOneri.Kapatabilirsin, "İstediğinde kendin açabilirsin"),
        (["msedge", "microsoftedge", "chrome.exe", "brave", "opera", "browser_assistant", "firefox"], AcilisOneri.Kapatabilirsin, "Tarayıcı, açınca yine çalışır"),
        (["torrent", "ccleaner", "ituneshelper", "adobe", "jusched", "googleupdate"], AcilisOneri.Kapatabilirsin, "Açılışta gerekmez"),
    ];

    public static (AcilisOneri Oneri, string Neden) AcilisOnerisi(string ad, string komut)
    {
        // Yalnızca ad ve dosya adına bakılır: klasör adı yanıltabilir (C:\Users\Steam...).
        var yol = KomutYolu(komut);
        var metin = (ad + "|" + yol[(yol.LastIndexOfAny(['\\', '/']) + 1)..]).ToLowerInvariant();
        // Oyun korumaları klasör adından da tanınır; burada fazladan kilitlemenin zararı yok.
        if (Bilinenler[0].Izler.Any(i => (ad + "|" + yol).Contains(i, StringComparison.OrdinalIgnoreCase))) return (Bilinenler[0].Oneri, Bilinenler[0].Neden);
        if (ad == "Kada") return (AcilisOneri.SanaKalmis, "Kapatırsan ada Windows'la açılmaz");
        foreach (var (izler, oneri, neden) in Bilinenler)
            if (izler.Any(metin.Contains)) return (oneri, neden);
        return (AcilisOneri.Bilinmiyor, "Tanımıyorum, ne olduğunu bilmiyorsan açık bırak");
    }
}

public enum KlasorTuru { Klasor, Oyun, Program, ProgramVerisi }

/// <summary>
/// Diskteki her dosyayı kullanıcının tanıyacağı bir klasöre yazar: "Users" ya da "Program Files" gibi kapsayıcılar açılır,
/// altındaki ilk klasör (bir oyun, bir program, İndirilenler) tek satır olur.
/// </summary>
public static class KlasorHaritasi
{
    static readonly HashSet<string> OyunKaplari = new(StringComparer.OrdinalIgnoreCase) { "common", "epic games", "riot games", "xboxgames", "ea games", "ubisoft game launcher", "games", "gog games", "rockstar games", "oyunlar", "oyun" };
    static readonly HashSet<string> Atlanan = new(StringComparer.OrdinalIgnoreCase) { "windows", "$recycle.bin", "system volume information", "recovery", "$windows.~bt", "$windows.~ws", "windows.old", "config.msi", "$winreagent" };

    /// <summary>Diskin kökündeki sistem klasörleri taranmaz.</summary>
    public static bool Atla(string ustYol, string ad) => ustYol.TrimEnd('\\').Length == 2 && Atlanan.Contains(ad);

    /// <summary>Bu klasörün içi ayrı satırlara mı bölünsün?</summary>
    public static bool Kapsayici(string yol)
    {
        var p = yol.TrimEnd('\\').Split('\\');
        var ad = p[^1].ToLowerInvariant();
        return p.Length switch
        {
            1 => true,
            2 when ad is "users" or "program files" or "program files (x86)" or "programdata" => true,
            3 when Kullanici(p) => true,
            4 when Kullanici(p) && ad is "appdata" or "desktop" or "documents" or "onedrive" => true,
            5 when Kullanici(p) && p[3].Equals("appdata", StringComparison.OrdinalIgnoreCase) => true,
            5 when Kullanici(p) && p[3].Equals("onedrive", StringComparison.OrdinalIgnoreCase) => true,
            _ => ad is "steam" or "steamlibrary" or "steamapps" || OyunKabi(p, p.Length - 1)
        };
    }

    static bool Kullanici(string[] p) => p.Length > 1 && p[1].Equals("users", StringComparison.OrdinalIgnoreCase);

    /// <summary>"common" yalnızca steamapps altında oyun klasörüdür.</summary>
    static bool OyunKabi(string[] p, int i) => i > 0 && OyunKaplari.Contains(p[i])
        && (!p[i].Equals("common", StringComparison.OrdinalIgnoreCase) || p[i - 1].Equals("steamapps", StringComparison.OrdinalIgnoreCase));

    public static KlasorTuru Tur(string yol)
    {
        var p = yol.TrimEnd('\\').Split('\\');
        for (var i = 1; i < p.Length - 1; i++) if (OyunKabi(p, i)) return KlasorTuru.Oyun;
        if (p.Length > 1 && p[1].ToLowerInvariant() is "program files" or "program files (x86)") return KlasorTuru.Program;
        if ((p.Length > 1 && p[1].Equals("programdata", StringComparison.OrdinalIgnoreCase)) || (Kullanici(p) && p.Length > 3 && p[3].Equals("appdata", StringComparison.OrdinalIgnoreCase))) return KlasorTuru.ProgramVerisi;
        return KlasorTuru.Klasor;
    }
}
