using Tmds.DBus.Protocol;

namespace Kada.Linux;

public enum GucModu { Tasarruf, Dengeli, Performans }

/// <summary>Güç modu (power-profiles-daemon), ekran parlaklığı ve pil.</summary>
public sealed class DonanimServisi
{
    // Hizmet yeni sürümlerde ad değiştirdi; tuned-ppd ikisini de sunar.
    static readonly (string Servis, string Yol)[] Adaylar = [("org.freedesktop.UPower.PowerProfiles", "/org/freedesktop/UPower/PowerProfiles"), ("net.hadess.PowerProfiles", "/net/hadess/PowerProfiles")];
    static readonly string[] Adlar = ["power-saver", "balanced", "performance"];
    (string Servis, string Yol)? _guc;

    public GucModu? Mod { get; private set; }
    public HashSet<GucModu> Modlar { get; } = [];

    public async Task ModYenileAsync()
    {
        foreach (var a in _guc is { } g ? [g] : Adaylar)
        {
            var o = await Veriyolu.HepsiAsync(Veriyolu.Sistem, a.Servis, a.Yol, a.Servis);
            if (o.Yazi("ActiveProfile") is not { } m) continue;
            _guc = a;
            Mod = Array.IndexOf(Adlar, m) is >= 0 and var i ? (GucModu)i : null;
            Modlar.Clear();
            if (o.TryGetValue("Profiles", out var p) && p.Type == VariantValueType.Array)
                for (var j = 0; j < p.Count; j++) if (Array.IndexOf(Adlar, p.GetItem(j).GetDictionary<string, VariantValue>().Yazi("Profile")) is >= 0 and var k) Modlar.Add((GucModu)k);
            return;
        }
        Mod = null;
    }

    public async Task<bool> ModYazAsync(GucModu m)
    {
        if (_guc is not { } g) return false;
        var oldu = await Veriyolu.OzellikYazAsync(Veriyolu.Sistem, g.Servis, g.Yol, g.Servis, "ActiveProfile", Adlar[(int)m]);
        await ModYenileAsync();
        return oldu && Mod == m;
    }

    static readonly string? Isik = Directory.Exists("/sys/class/backlight") ? Directory.GetDirectories("/sys/class/backlight").OrderBy(y => Oku(y + "/type") switch { "firmware" => 0, "platform" => 1, _ => 2 }).FirstOrDefault() : null;

    public static string? Oku(string yol) { try { return File.ReadAllText(yol).Trim(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } }
    public static long? OkuSayi(string yol) => long.TryParse(Oku(yol), out var s) ? s : null;

    public double? Parlaklik => Isik is not null && OkuSayi(Isik + "/brightness") is { } p && OkuSayi(Isik + "/max_brightness") is > 0 and var t ? (double)p / t : null;

    public async Task ParlaklikYazAsync(double oran)
    {
        if (Isik is null || OkuSayi(Isik + "/max_brightness") is not { } t) return;
        var deger = (uint)Math.Round(Math.Clamp(oran, 0.02, 1) * t); // Ekran tümüyle kararmasın.
        await Veriyolu.YapAsync(Veriyolu.Sistem, "org.freedesktop.login1", "/org/freedesktop/login1/session/auto", "org.freedesktop.login1.Session", "SetBrightness", "ssu",
            (ref MessageWriter w) => { w.WriteString("backlight"); w.WriteString(Path.GetFileName(Isik)); w.WriteUInt32(deger); });
    }

    /// <summary>Çekirdeğin tanıdığı her markada aynı yerdedir (asus::, tpacpi::, dell::, platform:: ve benzeri).</summary>
    static readonly string? KlavyeIsigi = Directory.Exists("/sys/class/leds") ? Directory.GetDirectories("/sys/class/leds").Where(y => Path.GetFileName(y).Contains("kbd_backlight")).Order().FirstOrDefault(y => OkuSayi(y + "/max_brightness") > 0) : null;
    public static int KlavyeEnParlak => KlavyeIsigi is null ? 0 : (int)(OkuSayi(KlavyeIsigi + "/max_brightness") ?? 0);
    public static int? KlavyeKademe => KlavyeIsigi is null ? null : (int?)OkuSayi(KlavyeIsigi + "/brightness");

    public static async Task<bool> KlavyeYazAsync(int kademe) => KlavyeIsigi is not null && await Veriyolu.YapAsync(Veriyolu.Sistem, "org.freedesktop.login1", "/org/freedesktop/login1/session/auto", "org.freedesktop.login1.Session", "SetBrightness", "ssu",
        (ref MessageWriter w) => { w.WriteString("leds"); w.WriteString(Path.GetFileName(KlavyeIsigi)); w.WriteUInt32((uint)Math.Clamp(kademe, 0, KlavyeEnParlak)); }) is null;

    /// <summary>Dizüstünün kendi pili; farenin ya da kulaklığın pili (scope=Device) değil.</summary>
    static readonly string? PilYolu = Directory.Exists("/sys/class/power_supply") ? Directory.GetDirectories("/sys/class/power_supply").FirstOrDefault(y => Oku(y + "/type") == "Battery" && Oku(y + "/scope") != "Device") : null;
    public static string? PilKlasoru => PilYolu;
    public static (bool Prizde, int Yuzde)? Pil() => PilYolu is not null && OkuSayi(PilYolu + "/capacity") is { } y ? (Oku(PilYolu + "/status") != "Discharging", (int)y) : null;
}
