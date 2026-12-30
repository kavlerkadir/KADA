namespace Kada.Core;

public static class Bicim
{
    static readonly System.Globalization.CultureInfo Tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>1024'ün katlarıyla, en çok üç anlamlı basamak: "9,4 MB", "238 GB".</summary>
    public static string Boyut(double b)
    {
        string[] birim = ["B", "KB", "MB", "GB", "TB"];
        var i = 0;
        while (b >= 1000 && i < birim.Length - 1) { b /= 1024; i++; }
        return b.ToString(i < 2 || b >= 100 ? "0" : b >= 10 ? "0.#" : "0.##", Tr) + " " + birim[i];
    }

    public static string Sure(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }
}

public static class MedyaKonumu
{
    public static TimeSpan Hesapla(TimeSpan konum, TimeSpan sure, DateTimeOffset guncellendi, double hiz, bool caliyor, DateTimeOffset simdi)
    {
        if (caliyor && guncellendi.Year > 2000 && simdi > guncellendi)
            konum += (simdi - guncellendi) * (hiz > 0 ? hiz : 1);
        if (konum < TimeSpan.Zero) return TimeSpan.Zero;
        return sure > TimeSpan.Zero && konum > sure ? sure : konum;
    }
}

public readonly record struct Dikdortgen(int Sol, int Ust, int Sag, int Alt)
{
    public bool Kapsar(Dikdortgen d) => Sol <= d.Sol && Ust <= d.Ust && Sag >= d.Sag && Alt >= d.Alt;
}

public static class TamEkran
{
    static readonly HashSet<string> Kabuk = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "XamlExplorerHostIslandWindow",
        "MultitaskingViewFrame", "ForegroundStaging", "Windows.UI.Core.CoreWindow"
    };

    /// <summary>Ekranı kaplayan pencere tam ekrandır; ekranı kapladığı hâlde yalnızca büyütülmüş olan değildir.</summary>
    public static bool Mi(Dikdortgen pencere, Dikdortgen monitor, string sinif, bool buyutulmus, bool baslikli) =>
        !Kabuk.Contains(sinif) && pencere.Kapsar(monitor) && !(buyutulmus && baslikli);
}

public enum PilOlay { Yok, SarjBasladi, SarjKesildi, Dusuk }

public sealed class PilTakip(int esik = 20)
{
    (bool Prizde, int Yuzde)? _onceki;

    public PilOlay Guncelle(bool prizde, int yuzde)
    {
        var o = _onceki;
        _onceki = (prizde, yuzde);
        if (o is null) return PilOlay.Yok;
        if (prizde != o.Value.Prizde) return prizde ? PilOlay.SarjBasladi : PilOlay.SarjKesildi;
        return !prizde && yuzde <= esik && o.Value.Yuzde > esik ? PilOlay.Dusuk : PilOlay.Yok;
    }
}

public static class Vurgu
{
    public static readonly (byte R, byte G, byte B) Varsayilan = (10, 132, 255);

    /// <summary>Beyaz yazı okunabilsin diye (4,5:1) açık renkleri, tonunu koruyarak koyulaştırır.</summary>
    public static (byte R, byte G, byte B) Koyult(byte r, byte g, byte b)
    {
        static double D(double v) => (v /= 255) <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        var k = 1.0;
        while (0.2126 * D(r * k) + 0.7152 * D(g * k) + 0.0722 * D(b * k) > 0.183) k -= 0.02;
        return ((byte)(r * k), (byte)(g * k), (byte)(b * k));
    }

    /// <summary>BGRA piksellerden canlı rengi bulur ve siyah zeminde okunacak kadar açar.</summary>
    public static (byte R, byte G, byte B) Bul(ReadOnlySpan<byte> bgra)
    {
        double r = 0, g = 0, b = 0, toplam = 0;
        for (var i = 0; i + 3 < bgra.Length; i += 4)
        {
            double bb = bgra[i], gg = bgra[i + 1], rr = bgra[i + 2];
            var max = Math.Max(rr, Math.Max(gg, bb));
            var min = Math.Min(rr, Math.Min(gg, bb));
            if (max < 30) continue;
            var agirlik = Math.Pow((max - min) / max, 2) * (max / 255);
            r += rr * agirlik; g += gg * agirlik; b += bb * agirlik; toplam += agirlik;
        }
        if (toplam < bgra.Length / 4 * 0.01) return (235, 235, 240);
        r /= toplam; g /= toplam; b /= toplam;
        var tepe = Math.Max(r, Math.Max(g, b));
        var k = 230 / Math.Max(1, tepe);
        r *= k; g *= k; b *= k;
        // Koyu mavi gibi renkler parlak olsa da siyahta kaybolur; beyaza doğru çek.
        var parlaklik = 0.2126 * r + 0.7152 * g + 0.0722 * b;
        if (parlaklik < 110)
        {
            var t = (110 - parlaklik) / (255 - parlaklik);
            r += (255 - r) * t; g += (255 - g) * t; b += (255 - b) * t;
        }
        return ((byte)Math.Min(255, r), (byte)Math.Min(255, g), (byte)Math.Min(255, b));
    }
}
