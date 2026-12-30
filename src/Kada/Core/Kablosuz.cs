using System.Security;

namespace Kada.Core;

public enum AgGuvenligi { Acik, Parola, Kurumsal }

/// <param name="Sinyal">0-100.</param>
public sealed record WifiAgi(string Ad, int Sinyal, AgGuvenligi Guvenlik, bool Bagli, string? Profil, int Dogrulama, int Sifreleme);

public enum BtTuru { Diger, Ses, Telefon, Bilgisayar, Klavye, Fare, OyunKolu }

public static class Kablosuz
{
    /// <summary>wlanapi DOT11_AUTH_ALGORITHM değerleri.</summary>
    public static AgGuvenligi Guvenlik(bool guvenli, int dogrulama) => (guvenli, dogrulama) switch
    {
        (false, _) or (_, 10) => AgGuvenligi.Acik,
        (_, 4 or 7 or 9) => AgGuvenligi.Parola,
        _ => AgGuvenligi.Kurumsal
    };

    /// <summary>Aynı ağ, profilli ve profilsiz olarak iki kez gelebilir; tek satır olur. Bağlı olan, sonra güçlü olan önde.</summary>
    public static List<WifiAgi> Sirala(IEnumerable<WifiAgi> aglar) =>
        [.. aglar.Where(a => a.Ad.Trim('\0', ' ').Length > 0)
            .GroupBy(a => a.Ad, StringComparer.Ordinal)
            .Select(g => g.OrderByDescending(a => a.Bagli).ThenByDescending(a => a.Profil is not null).ThenByDescending(a => a.Sinyal).First() with { Sinyal = g.Max(a => a.Sinyal) })
            .OrderByDescending(a => a.Bagli).ThenByDescending(a => a.Profil is not null).ThenByDescending(a => a.Sinyal / 25).ThenBy(a => a.Ad, StringComparer.CurrentCultureIgnoreCase)];

    public static bool ParolaUygun(string parola) =>
        parola.Length is >= 8 and <= 63 && parola.All(c => c is >= ' ' and <= '~') || parola.Length == 64 && parola.All(Uri.IsHexDigit);

    /// <summary>Windows'un ağ profili biçimi (WLANProfile v1).</summary>
    public static string ProfilXml(string ad, int dogrulama, int sifreleme, string? parola)
    {
        var hex = Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(ad));
        var adX = SecurityElement.Escape(ad);
        var (kimlik, sifre) = dogrulama switch
        {
            4 => ("WPAPSK", sifreleme == 2 ? "TKIP" : "AES"),
            7 => ("WPA2PSK", sifreleme == 2 ? "TKIP" : "AES"),
            9 => ("WPA3SAE", "AES"),
            10 => ("OWE", "AES"),
            _ => ("open", "none")
        };
        var anahtar = parola is null ? "" :
            $"<sharedKey><keyType>{(parola.Length == 64 ? "networkKey" : "passPhrase")}</keyType><protected>false</protected><keyMaterial>{SecurityElement.Escape(parola)}</keyMaterial></sharedKey>";
        return $"<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>{adX}</name><SSIDConfig><SSID><hex>{hex}</hex><name>{adX}</name></SSID></SSIDConfig>" +
               "<connectionType>ESS</connectionType><connectionMode>auto</connectionMode><MSM><security>" +
               $"<authEncryption><authentication>{kimlik}</authentication><encryption>{sifre}</encryption><useOneX>false</useOneX></authEncryption>{anahtar}</security></MSM></WLANProfile>";
    }

    /// <summary>Klasik cihaz sınıfı ya da düşük enerjili cihazın görünüm kodu.</summary>
    public static BtTuru Tur(int? sinif, int? altSinif, int? gorunum)
    {
        if (gorunum is { } g && g != 0)
            return (g >> 6, g & 0x3F) switch
            {
                (1, _) => BtTuru.Telefon,
                (2, _) => BtTuru.Bilgisayar,
                (15, 1) => BtTuru.Klavye,
                (15, 2) => BtTuru.Fare,
                (15, 3 or 4) => BtTuru.OyunKolu,
                (33 or 34 or 37, _) => BtTuru.Ses,
                _ => BtTuru.Diger
            };
        return (sinif, altSinif) switch
        {
            (1, _) => BtTuru.Bilgisayar,
            (2, _) => BtTuru.Telefon,
            (4, _) => BtTuru.Ses,
            (5, { } a) when (a & 0xF) is 1 or 2 => BtTuru.OyunKolu,
            (5, { } a) when (a & 0x30) == 0x10 => BtTuru.Klavye,
            (5, { } a) when (a & 0x30) == 0x20 => BtTuru.Fare,
            _ => BtTuru.Diger
        };
    }
}
