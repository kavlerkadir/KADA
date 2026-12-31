using System.Text.Json;

namespace Kada.Core;

public sealed class Ayarlar
{
    public string? Monitor { get; set; }
    public double YatayKonum { get; set; } = 0.5;
    public double UstBosluk { get; set; } = 8;
    public double Olcek { get; set; } = 1;
    public bool Cam { get; set; } = true;
    public double CamKoyulugu { get; set; } = 0.5;
    public string Renk { get; set; } = Otomatik;
    public bool UzerineGelinceAc { get; set; } = true;
    public bool TamEkrandaGizle { get; set; } = true;
    public bool MuzikGoster { get; set; } = true;
    public bool SesGoster { get; set; } = true;
    public bool PilGoster { get; set; } = true;
    public bool CihazGoster { get; set; } = true;
    public string Kisayol { get; set; } = "Alt+V";
    public List<string> GizlenecekUygulamalar { get; set; } = [];
    public bool PanoTut { get; set; } = true;
    public bool GizlilikGoster { get; set; } = true;
    public string MikrofonKisayolu { get; set; } = "Ctrl+Alt+M";
    public string KlavyeRengi { get; set; } = "#FFFFFF";
    public double KlavyeParlakligi { get; set; } = 1;
    /// <summary>Oyun, Verim, Ofis, Kendi. İlk açılışta Control Center'daki kayıtlardan doldurulur.</summary>
    public List<KlavyeProfili> KlavyeProfilleri { get; set; } = [];
    public int KlavyeProfil { get; set; }
    public bool KlavyeAcik { get; set; } = true;
    /// <summary>Excalibur dışındaki klavyelerde en son seçilen kademe ve renk; hiç seçilmediyse null.</summary>
    public int? IsikKademesi { get; set; }
    public string IsikRengi { get; set; } = "FFFFFF";
    public List<string> Raf { get; set; } = [];
    /// <summary>Sık kullanılanlardan kullanıcının çıkardığı uygulamalar.</summary>
    public List<string> SikGizli { get; set; } = [];

    /// <summary>Kada yalnızca imleç ekranın üst ortasına gelince ya da kısayolla görünür.</summary>
    public bool Saklan { get; set; } = true;
    /// <summary>Kada gizliyken yerini küçük bir çıkıntıyla gösterir.</summary>
    public bool Cikinti { get; set; } = true;
    /// <summary>Kada'nın YouTube Music penceresinde hesapla giriş yapılmış. Hesap bilgisi değil, yalnızca durum tutulur.</summary>
    public bool YtHesap { get; set; }
    /// <summary>Şarkılar Kada'nın kendi penceresi yerine varsayılan tarayıcıda açılır.</summary>
    public bool YtTarayici { get; set; }
    /// <summary>Windows ile açılma ilk çalıştırmada bir kez kendiliğinden kuruldu; sonrası kullanıcının seçimidir.</summary>
    public bool BaslangicKuruldu { get; set; }
    /// <summary>"Claude", "ChatGPT" ya da "Gemini"; kullanıcı seçene kadar boş.</summary>
    public string? YapayZeka { get; set; }
    /// <summary>Hizmet adına göre seçilen model; yoksa varsayılan.</summary>
    public Dictionary<string, string> YzModelleri { get; set; } = [];
    /// <summary>Şarkıların arandığı ve açıldığı uygulama; kullanıcı seçene kadar boş.</summary>
    public string? MuzikUygulamasi { get; set; }
    /// <summary>Kullanıcının kendi Spotify uygulamasının kimliği. Gizli değildir; giriş bilgisi ayrı ve şifreli durur.</summary>
    public string? SpotifyKimligi { get; set; }
    /// <summary>İş adına göre tuş ("Kis": "Ctrl+Alt+F9"). Atanmayan iş burada yoktur.</summary>
    public Dictionary<string, string> SarkiTuslari { get; set; } = [];
    public List<int> SarkiSeviyeleri { get; set; } = [.. SarkiKisayollari.VarsayilanSeviyeler];
    public int SarkiAdimi { get; set; } = 10;
    public string AdaRengi { get; set; } = "#000000";
    /// <summary>Eski sürümün ayar dosyasını tanımak için.</summary>
    public int Bicim { get; set; }

    public const int SonBicim = 3;
    public const int EnCokRaf = 30;
    public const string Otomatik = "otomatik";
    public static readonly string[] Kisayollar = ["Alt+V", "Ctrl+Alt+Home", "Ctrl+Shift+F9", "Alt+Shift+Home", "Kapalı"];
    public static readonly string[] MikrofonKisayollari = ["Ctrl+Alt+M", "Ctrl+Shift+F10", "Kapalı"];

    /// <summary>Tuşu işe atar; aynı tuş başka bir işteyse oradan alınır. Boş tuş atamayı kaldırır.</summary>
    public void SarkiTusuAta(SarkiIsi i, string? tus)
    {
        foreach (var k in SarkiTuslari.Where(t => t.Value == tus).Select(t => t.Key).ToList()) SarkiTuslari.Remove(k);
        if (tus is null) SarkiTuslari.Remove(i.ToString()); else SarkiTuslari[i.ToString()] = tus;
    }

    public Ayarlar Duzelt()
    {
        YatayKonum = double.IsFinite(YatayKonum) ? Math.Clamp(YatayKonum, 0, 1) : 0.5;
        UstBosluk = double.IsFinite(UstBosluk) ? Math.Clamp(UstBosluk, 0, 60) : 8;
        Olcek = double.IsFinite(Olcek) ? Math.Clamp(Olcek, 0.8, 1.5) : 1;
        CamKoyulugu = double.IsFinite(CamKoyulugu) ? Math.Clamp(CamKoyulugu, 0.2, 0.9) : 0.5;
        if (Bicim < 3 && Kisayol == "Ctrl+Alt+Home") Kisayol = "Alt+V";
        Bicim = SonBicim;
        AdaRengi ??= "#000000";
        YzModelleri ??= [];
        SarkiTuslari = (SarkiTuslari ?? []).Where(t => Enum.TryParse<SarkiIsi>(t.Key, out var i) && Enum.IsDefined(i) && Core.Kisayol.Coz(t.Value) is not null).ToDictionary();
        if (SarkiSeviyeleri is not { Count: 3 }) SarkiSeviyeleri = [.. SarkiKisayollari.VarsayilanSeviyeler];
        SarkiSeviyeleri = [.. SarkiSeviyeleri.Select(x => Math.Clamp(x, 0, 100))];
        if (!SarkiKisayollari.Adimlar.Contains(SarkiAdimi)) SarkiAdimi = 10;
        if (YtHesap && string.IsNullOrEmpty(MuzikUygulamasi)) MuzikUygulamasi = "YouTubeMusic"; // Hesabını bağlamış olan seçimini yapmıştır.
        Renk ??= Otomatik;
        if (!Kisayollar.Contains(Kisayol)) Kisayol = Kisayollar[0];
        if (!MikrofonKisayollari.Contains(MikrofonKisayolu)) MikrofonKisayolu = MikrofonKisayollari[0];
        KlavyeParlakligi = double.IsFinite(KlavyeParlakligi) ? Math.Clamp(KlavyeParlakligi, 0, 1) : 1;
        KlavyeRengi ??= "#FFFFFF";
        if (IsikKademesi is < 0 or > 4) IsikKademesi = null;
        IsikRengi = Core.Renk.Coz(IsikRengi)?.ToString() ?? "FFFFFF";
        KlavyeProfilleri = [.. (KlavyeProfilleri ?? []).Where(p => p is not null).Select(p => p.Duzelt())];
        if (KlavyeProfilleri.Count != KlavyeProfili.Adlar.Length) KlavyeProfilleri = [];
        KlavyeProfil = Math.Clamp(KlavyeProfil, 0, KlavyeProfili.Adlar.Length - 1);
        Raf = [.. (Raf ?? []).Where(y => !string.IsNullOrWhiteSpace(y)).Distinct(StringComparer.OrdinalIgnoreCase).Take(EnCokRaf)];
        SikGizli = [.. (SikGizli ?? []).Where(y => !string.IsNullOrWhiteSpace(y)).Distinct(StringComparer.OrdinalIgnoreCase)];
        GizlenecekUygulamalar = UygulamaListesi(string.Join(",", GizlenecekUygulamalar ?? []));
        return this;
    }

    public static List<string> UygulamaListesi(string metin) => metin
        .Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(a => a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? a[..^4] : a)
        .Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Ayarlar Yukle(string yol)
    {
        try { return (JsonSerializer.Deserialize<Ayarlar>(File.ReadAllText(yol)) ?? new()).Duzelt(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new() { Bicim = SonBicim }; }
    }

    public void Kaydet(string yol)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(yol)!);
        var gecici = yol + ".tmp";
        File.WriteAllText(gecici, JsonSerializer.Serialize(this, Json));
        File.Move(gecici, yol, true);
    }
}
