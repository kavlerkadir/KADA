using System.Net.Sockets;
using Kada.Services;
using Tmds.DBus.Protocol;

namespace Kada.Linux;

/// <summary>API anahtarı yalnızca bu kullanıcının okuyabildiği bir dosyada durur (0600).</summary>
public static class AnahtarKasasi
{
    static readonly Dictionary<string, string?> Bellek = [];
    static string Dosya(string s) => Path.Combine(Gunluk.Klasor, s.ToLowerInvariant() + ".anahtar");
    public const string Spotify = "Spotify";

    public static string? Oku(Saglayici s) => Oku(s.ToString());
    public static void Yaz(Saglayici s, string? anahtar) => Yaz(s.ToString(), anahtar);

    public static string? Oku(string s)
    {
        if (Bellek.TryGetValue(s, out var a)) return a;
        return Bellek[s] = DonanimServisi.Oku(Dosya(s)) is { Length: > 0 } d ? d : null;
    }

    public static void Yaz(string s, string? anahtar)
    {
        var a = Bellek[s] = string.IsNullOrWhiteSpace(anahtar) ? null : anahtar.Trim();
        Directory.CreateDirectory(Gunluk.Klasor);
        File.Delete(Dosya(s));
        if (a is null) return;
        // Dosya baştan kısıtlı açılır; başkasının okuyabildiği bir an olmaz.
        using var f = new FileStream(Dosya(s), new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite });
        f.Write(System.Text.Encoding.UTF8.GetBytes(a));
    }
}

/// <summary>Tek kopya çalışır. "kada --ac" gibi komutlar çalışan kopyaya iletilir; Wayland'da kısayol böyle atanır.</summary>
public static class TekOrnek
{
    static string Yol => Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } k && Directory.Exists(k) ? k : Gunluk.Klasor, "kada.sock");
    static Socket? _dinleyen;

    static Socket Yeni() => new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

    public static bool Ilet(string komut)
    {
        try
        {
            using var s = Yeni();
            s.Connect(new UnixDomainSocketEndPoint(Yol));
            s.Send(System.Text.Encoding.UTF8.GetBytes(komut));
            return true;
        }
        catch (SocketException) { return false; }
    }

    public static void Dinle(Action<string> gelince)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Yol)!);
        File.Delete(Yol); // Önceki kopya kapanırken kalmış olabilir; çalışan kopya olsaydı ileti gitmiş olurdu.
        _dinleyen = Yeni();
        _dinleyen.Bind(new UnixDomainSocketEndPoint(Yol));
        File.SetUnixFileMode(Yol, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        _dinleyen.Listen(4);
        _ = Task.Run(async () =>
        {
            var b = new byte[64];
            while (true)
            {
                try { using var c = await _dinleyen.AcceptAsync(); var n = await c.ReceiveAsync(b); if (n > 0) gelince(System.Text.Encoding.UTF8.GetString(b, 0, n)); }
                catch (ObjectDisposedException) { return; }
                catch (SocketException) { }
            }
        });
    }

    public static void Birak() { _dinleyen?.Dispose(); File.Delete(Yol); }
}

/// <summary>Oturum açılınca başlama: ~/.config/autostart/kada.desktop</summary>
public static class Baslangic
{
    static readonly string Dosya = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "autostart", "kada.desktop");
    public static bool Acik => File.Exists(Dosya);

    public static void Ayarla(bool ac)
    {
        if (!ac) { File.Delete(Dosya); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(Dosya)!);
        File.WriteAllText(Dosya, $"[Desktop Entry]\nType=Application\nName=KADA\nExec=\"{Environment.ProcessPath}\" --baslangic\nIcon=kada\nX-GNOME-Autostart-enabled=true\n");
    }
}

/// <summary>Ekran görüntüsü masaüstünün kendi penceresiyle alınır (portal); yoksa kurulu araçla.</summary>
public static class EkranServisi
{
    public static async Task<string?> AlAsync(bool alan)
    {
        if (await PortalAsync(alan) is { } p) return p.Length > 0 ? Tasi(p) : ""; // Boş: kullanıcı vazgeçti.
        var yol = YeniYol();
        (string, string[])[] araclar = alan
            ? [("spectacle", ["-r", "-b", "-n", "-o", yol]), ("gnome-screenshot", ["-a", "-f", yol]), ("xfce4-screenshooter", ["-r", "-s", yol]), ("maim", ["-s", yol]), ("scrot", ["-s", yol])]
            : [("spectacle", ["-f", "-b", "-n", "-o", yol]), ("gnome-screenshot", ["-f", yol]), ("xfce4-screenshooter", ["-f", "-s", yol]), ("grim", [yol]), ("maim", [yol]), ("scrot", [yol])];
        foreach (var (ad, a) in araclar)
        {
            if (Komut.Bul(ad) is null) continue;
            using var s = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ad, a) { UseShellExecute = false });
            if (s is null) continue;
            await s.WaitForExitAsync();
            return File.Exists(yol) ? yol : "";
        }
        return null;
    }

    static string YeniYol()
    {
        var k = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) is { Length: > 0 } r ? r : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Ekran görüntüleri");
        Directory.CreateDirectory(k);
        return Path.Combine(k, $"KADA {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png");
    }

    static string Tasi(string kaynak)
    {
        if (kaynak.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) + "/")) return kaynak;
        var yol = YeniYol();
        try { File.Copy(kaynak, yol); File.Delete(kaynak); return yol; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return File.Exists(yol) ? yol : kaynak; }
    }

    static async Task<string?> PortalAsync(bool alan)
    {
        if (await Veriyolu.Oturum is not { UniqueName: { } ben }) return null;
        var im = "kada" + Random.Shared.Next();
        var cevap = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        await Veriyolu.DinleAsync(Veriyolu.Oturum, new MatchRule { Type = MessageType.Signal, Interface = "org.freedesktop.portal.Request", Member = "Response", Path = $"/org/freedesktop/portal/desktop/request/{ben[1..].Replace('.', '_')}/{im}" }, m =>
        {
            var r = m.GetBodyReader();
            var kod = r.ReadUInt32();
            cevap.TrySetResult(kod == 0 && r.ReadDictionaryOfStringToVariantValue().Yazi("uri") is { } u ? new Uri(u).LocalPath : "");
        });
        var hata = await Veriyolu.YapAsync(Veriyolu.Oturum, "org.freedesktop.portal.Desktop", "/org/freedesktop/portal/desktop", "org.freedesktop.portal.Screenshot", "Screenshot", "sa{sv}", (ref MessageWriter w) =>
        {
            w.WriteString("");
            w.WriteDictionary(new Dictionary<string, VariantValue> { ["handle_token"] = im, ["interactive"] = alan });
        });
        if (hata is not null) return null;
        try { return await cevap.Task.WaitAsync(TimeSpan.FromMinutes(3)); }
        catch (TimeoutException) { return ""; }
    }
}
