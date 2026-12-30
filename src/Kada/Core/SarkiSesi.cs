namespace Kada.Core;

public enum SarkiIsi { Kis, Ac, Durdur, Sonraki, Onceki, Seviye1, Seviye2, Seviye3 }

/// <summary>
/// Şarkı kısayolları. Hepsi yalnızca şarkıyı çalan uygulamayı etkiler; bilgisayarın genel sesine ve oyuna dokunmaz.
/// </summary>
public static class SarkiKisayollari
{
    public static readonly (SarkiIsi Is, string Ad)[] Hepsi =
    [
        (SarkiIsi.Kis, "Şarkıyı kıs"), (SarkiIsi.Ac, "Şarkının sesini aç"), (SarkiIsi.Durdur, "Durdur ya da devam et"),
        (SarkiIsi.Sonraki, "Sonraki şarkı"), (SarkiIsi.Onceki, "Önceki şarkı"),
        (SarkiIsi.Seviye1, "1. seviye"), (SarkiIsi.Seviye2, "2. seviye"), (SarkiIsi.Seviye3, "3. seviye"),
    ];
    public static readonly int[] Adimlar = [5, 10, 20];
    public static readonly int[] VarsayilanSeviyeler = [20, 50, 100];

    public static int? SeviyeNo(SarkiIsi i) => i is SarkiIsi.Seviye1 or SarkiIsi.Seviye2 or SarkiIsi.Seviye3 ? i - SarkiIsi.Seviye1 : null;

    /// <summary>Kısma, açma ve belli seviye için yeni ses; öbür işlerde null.</summary>
    public static double? YeniSes(SarkiIsi i, double simdi, int adim, IReadOnlyList<int> seviyeler) => i switch
    {
        SarkiIsi.Kis => Math.Clamp((Math.Round(simdi * 100) - adim) / 100, 0, 1),
        SarkiIsi.Ac => Math.Clamp((Math.Round(simdi * 100) + adim) / 100, 0, 1),
        _ => SeviyeNo(i) is { } n ? Math.Clamp(seviyeler[n] / 100.0, 0, 1) : null
    };
}

/// <summary>Ses çıkaran bir süreç: adı uzantısız dosya adıdır; Paket, mağaza uygulamalarının kimliği.</summary>
public sealed record SesSureci(int No, string Ad, string? Paket = null);

/// <summary>
/// Çalan şarkıyı bildiren uygulamayla ses çıkaran süreçleri eşleştirir. Emin olunmayan süreç eşleşmez:
/// yanlış uygulamanın, örneğin oyunun sesini kısmaktansa hiçbir şey yapmamak doğrudur.
/// </summary>
public static class SesEslesme
{
    const string Gomulu = "msedgewebview2";

    /// <summary>Kaynağın kimliğinde dosya adı geçmeyen tarayıcılar.</summary>
    static readonly (string Kimlikte, string Surec)[] Bilinen =
    [
        ("308046B0AF4A39CB", "firefox"), ("6F193CCC56814779", "firefox"), ("Firefox", "firefox"),
        ("MSEdge", "msedge"), ("OperaSoftware", "opera"), ("Opera", "opera"), ("Tidal", "TIDAL"), ("deezer", "Deezer"),
    ];

    /// <param name="kaynak">Windows'un medya oturumundaki uygulama kimliği.</param>
    /// <param name="ust">Bir sürecin üst süreci.</param>
    /// <param name="ben">KADA'nın kendi süreci; şarkıyı içindeki YouTube Music çalıyor olabilir.</param>
    public static bool Windows(string kaynak, SesSureci s, Func<int, SesSureci?> ust, SesSureci ben)
    {
        var gomulu = Ayni(s.Ad, Gomulu);
        if ((!gomulu || s.Paket is not null) && Dogrudan(kaynak, s)) return true;
        // Gömülü tarayıcının sesi ortak bir süreçten çıkar; hangi uygulamanın olduğu üst süreçlerinden anlaşılır.
        // Başka süreçlerde üste bakılmaz: tarayıcıdan başlatılan bir oyun da tarayıcının altındadır.
        if (!gomulu) return false;
        var kendi = Dogrudan(kaynak, ben) || kaynak.Contains(Gomulu, StringComparison.OrdinalIgnoreCase);
        var x = ust(s.No);
        for (var i = 0; i < 6 && x is not null; i++, x = ust(x.No))
        {
            if (x.No == ben.No) return kendi;
            if (!Ayni(x.Ad, Gomulu)) return Dogrudan(kaynak, x);
        }
        return false;
    }

    static bool Dogrudan(string kaynak, SesSureci s)
    {
        if (s.Paket is { Length: > 0 } p && Ayni(Aile(p), Aile(kaynak))) return true;
        if (kaynak.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return Ayni(kaynak[(kaynak.LastIndexOfAny(['\\', '/']) + 1)..^4], s.Ad);
        var parca = kaynak.Split('.', '!', '_', '-', '\\', '/', ' ');
        return parca.Any(x => Ayni(x, s.Ad)) || Bilinen.Any(b => Ayni(b.Surec, s.Ad) && parca.Any(x => Ayni(x, b.Kimlikte)));
    }

    static string Aile(string kimlik) => kimlik.Split('!')[0];
    static bool Ayni(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <param name="oynatici">MPRIS adı ("org.mpris.MediaPlayer2." sonrası).</param>
    /// <param name="kimlik">Oynatıcının kendini tanıttığı ad.</param>
    /// <param name="surec">MPRIS adının sahibi olan süreç ve onun program adı.</param>
    /// <param name="altinda">Bir sürecin, sahibinin altında çalışıp çalışmadığı.</param>
    public static bool Linux(string oynatici, string? kimlik, SesSureci? surec, LinuxSes ses, Func<int, bool> altinda)
    {
        if (surec is not null && ses.Surec is { } n && (n == surec.No || Ayni(ses.Program ?? "", surec.Ad) && altinda(n))) return true;
        // Flatpak ve Snap içindeki süreç numaraları tutmaz; ad karşılaştırılır.
        string[] adlar = [Sade(oynatici.Split('.')[0]), Sade(kimlik)];
        return new[] { Sade(ses.Uygulama), Sade(ses.Program) }.Any(x => x.Length > 1 && adlar.Contains(x));
    }

    static string Sade(string? s) => string.Concat((s ?? "").Where(char.IsLetterOrDigit)).ToLowerInvariant();
}

/// <param name="No">PulseAudio ya da PipeWire'daki sıra numarası.</param>
public sealed record LinuxSes(int No, int? Surec, string? Program, string? Uygulama, int Yuzde, bool Kapali, bool Bekliyor);
