using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Kada.Linux;

public sealed record Uygulama(string Kimlik, string Ad, string Komut, string? Simge, string Dosya, string? Sinif, bool Ucbirim);

/// <summary>Kurulu uygulamalar (.desktop), simgeleri ve sık kullanılanlar.</summary>
public sealed class UygulamaServisi
{
    static readonly string Ev = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static readonly string Veri = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } v ? v : Ev + "/.local/share";
    static readonly string[] Kokler = [.. new[] { Veri }.Concat((Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } d ? d : "/usr/local/share:/usr/share").Split(':', StringSplitOptions.RemoveEmptyEntries))
        .Concat([Veri + "/flatpak/exports/share", "/var/lib/flatpak/exports/share", "/var/lib/snapd/desktop"]).Select(k => k.TrimEnd('/')).Distinct()];
    static readonly string Sayac = Path.Combine(Gunluk.Klasor, "kullanim.json");
    // Hiç kullanım bilgisi yoksa gösterilecek yaygın uygulamalar.
    static readonly string[] Yaygin = ["firefox", "firefox_firefox", "org.mozilla.firefox", "google-chrome", "chromium", "org.gnome.Nautilus", "org.kde.dolphin", "org.gnome.Terminal", "org.gnome.Ptyxis", "org.gnome.Console", "org.kde.konsole", "spotify", "com.spotify.Client", "steam", "discord", "code", "org.gnome.TextEditor", "org.kde.kate", "org.gnome.Settings", "systemsettings"];

    readonly object _kilit = new();
    Dictionary<string, Uygulama>? _hepsi;
    DateTime _okundu;
    Dictionary<string, double> _kullanim = [];
    string? _tema;

    public UygulamaServisi()
    {
        try { if (File.Exists(Sayac)) _kullanim = JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(Sayac)) ?? []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
    }

    Dictionary<string, Uygulama> Hepsi()
    {
        lock (_kilit)
        {
            if (_hepsi is not null && DateTime.UtcNow - _okundu < TimeSpan.FromMinutes(5)) return _hepsi;
            var d = new Dictionary<string, Uygulama>(StringComparer.OrdinalIgnoreCase);
            foreach (var kok in Kokler.Select(k => k + "/applications").Where(Directory.Exists))
                foreach (var dosya in Directory.EnumerateFiles(kok, "*.desktop", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                {
                    var kimlik = Path.GetRelativePath(kok, dosya).Replace('/', '-')[..^8];
                    if (d.ContainsKey(kimlik)) continue; // Kullanıcının kendi dosyası sistemdekinin önüne geçer.
                    try { if (Coz(kimlik, dosya, File.ReadLines(dosya)) is { } u) d[kimlik] = u; }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }
            _okundu = DateTime.UtcNow;
            return _hepsi = d;
        }
    }

    public static Uygulama? Coz(string kimlik, string dosya, IEnumerable<string> satirlar)
    {
        var a = new Dictionary<string, string>();
        var icinde = false;
        foreach (var s in satirlar)
        {
            if (s.StartsWith('[')) { if (icinde) break; icinde = s.StartsWith("[Desktop Entry]"); continue; }
            if (icinde && s.IndexOf('=') is > 0 and var i) a.TryAdd(s[..i].Trim(), s[(i + 1)..].Trim());
        }
        if (a.GetValueOrDefault("Type") != "Application" || a.GetValueOrDefault("NoDisplay") == "true" || a.GetValueOrDefault("Hidden") == "true" || !a.TryGetValue("Exec", out var komut)) return null;
        var dil = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return new(kimlik, a.GetValueOrDefault($"Name[{dil}]") ?? a.GetValueOrDefault("Name") ?? kimlik, komut, a.GetValueOrDefault("Icon"), dosya, a.GetValueOrDefault("StartupWMClass"), a.GetValueOrDefault("Terminal") == "true");
    }

    /// <summary>Exec satırı belirtime göre ayrılır; %U gibi yer tutucular atılır. Kabuk çalıştırılmaz.</summary>
    public static List<string> KomutAyir(string s)
    {
        var (liste, b, tirnak, var) = (new List<string>(), new System.Text.StringBuilder(), false, false);
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '"') { tirnak = !tirnak; var = true; }
            else if (c == '\\' && i + 1 < s.Length) { b.Append(s[++i]); var = true; }
            else if (c == '%' && i + 1 < s.Length) { if (s[++i] == '%') { b.Append('%'); var = true; } }
            else if (c == ' ' && !tirnak) { if (var) liste.Add(b.ToString()); b.Clear(); var = false; }
            else { b.Append(c); var = true; }
        }
        if (var) liste.Add(b.ToString());
        return liste;
    }

    public bool Ac(Uygulama u)
    {
        Say(u.Kimlik);
        if (Komut.Var("gtk-launch") && Komut.Baslat("gtk-launch", u.Kimlik)) return true;
        return KomutAyir(u.Komut) is [var ad, .. var a] && !u.Ucbirim && Komut.Baslat(ad, [.. a]);
    }

    public Uygulama? PencereninUygulamasi(string sinif)
    {
        if (sinif.Length == 0) return null;
        var h = Hepsi();
        return h.GetValueOrDefault(sinif) ?? h.Values.FirstOrDefault(u => sinif.Equals(u.Sinif, StringComparison.OrdinalIgnoreCase))
            ?? h.Values.FirstOrDefault(u => u.Kimlik.EndsWith("." + sinif, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>GNOME kendi sayacını tutar; diğer masaüstlerinde Kada öne gelen uygulamaları kendisi sayar.</summary>
    public void Say(string kimlik)
    {
        lock (_kilit)
        {
            _kullanim[kimlik] = _kullanim.GetValueOrDefault(kimlik) + 1;
            if (_kullanim.Values.Sum() > 2000) _kullanim = _kullanim.Where(x => x.Value > 1).ToDictionary(x => x.Key, x => x.Value / 2);
            try { Directory.CreateDirectory(Gunluk.Klasor); File.WriteAllText(Sayac, JsonSerializer.Serialize(_kullanim)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    public List<Uygulama> Sik(int enCok, ICollection<string> gizli)
    {
        var h = Hepsi();
        var puan = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var x = Veri + "/gnome-shell/application_state";
            if (File.Exists(x))
                foreach (var a in XDocument.Load(x).Descendants("application"))
                    if (a.Attribute("id")?.Value is { } id && double.TryParse(a.Attribute("score")?.Value, System.Globalization.CultureInfo.InvariantCulture, out var p)) puan[id.EndsWith(".desktop") ? id[..^8] : id] = p;
        }
        catch (Exception e) when (e is IOException or XmlException or UnauthorizedAccessException) { }
        if (puan.Count == 0) lock (_kilit) foreach (var k in _kullanim) puan[k.Key] = k.Value;
        return [.. puan.OrderByDescending(p => p.Value).Select(p => p.Key).Concat(Yaygin).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(k => h.GetValueOrDefault(k)).OfType<Uygulama>().Where(u => !gizli.Contains(u.Kimlik) && u.Kimlik != "kada").DistinctBy(u => u.Ad).Take(enCok)];
    }

    /// <summary>Simge temasında dosyayı bulur: önce kullanılan tema, sonra hicolor.</summary>
    public string? SimgeYolu(string? ad)
    {
        if (string.IsNullOrEmpty(ad)) return null;
        if (ad.StartsWith('/')) return File.Exists(ad) ? ad : null;
        _tema ??= Komut.OkuAsync("gsettings", "get", "org.gnome.desktop.interface", "icon-theme").GetAwaiter().GetResult()?.Trim().Trim('\'') ?? "breeze";
        foreach (var tema in new[] { _tema, "hicolor", "breeze", "Adwaita" }.Distinct())
            foreach (var kok in Kokler.Select(k => $"{k}/icons/{tema}").Append($"{Ev}/.icons/{tema}").Where(Directory.Exists))
                foreach (var alt in new[] { "64x64/apps", "48x48/apps", "128x128/apps", "scalable/apps", "256x256/apps", "512x512/apps", "apps/64", "apps/48", "apps/scalable", "48x48@2x/apps", "32x32/apps" })
                    foreach (var uzanti in new[] { ".png", ".svg" })
                        if (File.Exists($"{kok}/{alt}/{ad}{uzanti}")) return $"{kok}/{alt}/{ad}{uzanti}";
        return Kokler.SelectMany(k => new[] { $"{k}/pixmaps/{ad}.png", $"{k}/pixmaps/{ad}.svg", $"{k}/pixmaps/{ad}" }).FirstOrDefault(File.Exists);
    }
}
