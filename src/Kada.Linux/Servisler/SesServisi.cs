using System.Diagnostics;
using System.Text.Json;

namespace Kada.Linux;

public sealed record SesCikisi(string Ad, string Baslik, bool Secili);
public sealed record SesDurumu(int Yuzde, bool Kapali, bool MikrofonVar, bool MikrofonKapali, IReadOnlyList<string> MikrofonuKullanan);

/// <summary>PulseAudio ve PipeWire'ın ortak aracı pactl; o yoksa yalnızca ses düzeyi için wpctl.</summary>
public sealed class SesServisi : IDisposable
{
    readonly bool _pactl = Komut.Var("pactl"), _wpctl = Komut.Var("wpctl");
    Process? _dinleyen;
    int _bekleyen, _isteninen = -1;
    bool _yaziyor;

    public SesDurumu? Durum { get; private set; }
    public bool CikisSecilebilir => _pactl;
    public event Action? Degisti;

    public void Basla()
    {
        if (_pactl) _dinleyen = Komut.Dinle(s =>
        {
            if (!s.Contains("sink") && !s.Contains("source") && !s.Contains("server")) return;
            if (Interlocked.Exchange(ref _bekleyen, 1) == 1) return;
            _ = Task.Run(async () => { await Task.Delay(60); Interlocked.Exchange(ref _bekleyen, 0); await YenileAsync(); });
        }, "pactl", "subscribe");
        _ = YenileAsync();
    }

    public async Task YenileAsync()
    {
        Durum = await OkuAsync();
        Degisti?.Invoke();
    }

    async Task<SesDurumu?> OkuAsync()
    {
        if (_pactl)
        {
            var (ses, kapali, mik) = (await Komut.OkuAsync("pactl", "get-sink-volume", "@DEFAULT_SINK@"), await Komut.OkuAsync("pactl", "get-sink-mute", "@DEFAULT_SINK@"), await Komut.OkuAsync("pactl", "get-default-source"));
            var y = Yuzde(ses);
            if (y is null) return null;
            // ".monitor" gerçek mikrofon değil, hoparlöre giden sesin kopyasıdır.
            var mikVar = mik?.Trim() is { Length: > 0 } m && !m.EndsWith(".monitor") && m != "@DEFAULT_SOURCE@";
            return new(y.Value, kapali?.Contains("yes") == true, mikVar, mikVar && (await Komut.OkuAsync("pactl", "get-source-mute", "@DEFAULT_SOURCE@"))?.Contains("yes") == true, mikVar ? Kullananlar(await Komut.OkuAsync("pactl", "-f", "json", "list", "source-outputs")) : []);
        }
        if (!_wpctl || await Komut.OkuAsync("wpctl", "get-volume", "@DEFAULT_AUDIO_SINK@") is not { } w) return null;
        var mw = await Komut.OkuAsync("wpctl", "get-volume", "@DEFAULT_AUDIO_SOURCE@");
        return new(WpYuzde(w) ?? 0, w.Contains("MUTED"), mw is not null, mw?.Contains("MUTED") == true, []);
    }

    public static int? Yuzde(string? cikti)
    {
        var i = cikti?.IndexOf('%') ?? -1;
        if (i < 0) return null;
        var b = i;
        while (b > 0 && char.IsAsciiDigit(cikti![b - 1])) b--;
        return int.TryParse(cikti.AsSpan(b, i - b), out var y) ? y : null;
    }

    static int? WpYuzde(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 1 } p && double.TryParse(p[1], System.Globalization.CultureInfo.InvariantCulture, out var v) ? (int)Math.Round(v * 100) : null;

    public static List<string> Kullananlar(string? json)
    {
        try
        {
            using var b = JsonDocument.Parse(json ?? "[]");
            return [.. b.RootElement.EnumerateArray().Where(x => !(x.TryGetProperty("corked", out var c) && c.ValueKind == JsonValueKind.True))
                .Select(x => x.TryGetProperty("properties", out var p) ? p : default).Where(p => p.ValueKind == JsonValueKind.Object)
                .Where(p => !(p.TryGetProperty("application.id", out var i) && i.GetString() is "org.PulseAudio.pavucontrol" or "org.gnome.VolumeControl"))
                .Select(p => p.TryGetProperty("application.name", out var a) ? a.GetString() : null).OfType<string>().Distinct()];
        }
        catch (JsonException) { return []; }
    }

    public async Task<List<SesCikisi>> CikislarAsync()
    {
        var secili = (await Komut.OkuAsync("pactl", "get-default-sink"))?.Trim();
        return Cikislar(await Komut.OkuAsync("pactl", "-f", "json", "list", "sinks"), secili);
    }

    public static List<SesCikisi> Cikislar(string? json, string? secili)
    {
        try
        {
            using var b = JsonDocument.Parse(json ?? "[]");
            return [.. b.RootElement.EnumerateArray().Select(x => new SesCikisi(x.GetProperty("name").GetString() ?? "", x.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "", x.GetProperty("name").GetString() == secili))];
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return []; }
    }

    public async Task CikisSecAsync(string ad) { await Komut.OkuAsync("pactl", "set-default-sink", ad); await YenileAsync(); }

    /// <summary>Çubuk sürüklenirken yalnızca son istenen değer yazılır.</summary>
    public async void Ayarla(double oran)
    {
        _isteninen = (int)Math.Round(Math.Clamp(oran, 0, 1) * 100);
        if (_yaziyor) return;
        _yaziyor = true;
        try
        {
            while (_isteninen >= 0)
            {
                var y = _isteninen; _isteninen = -1;
                if (_pactl) await Komut.OkuAsync("pactl", "set-sink-volume", "@DEFAULT_SINK@", $"{y}%");
                else await Komut.OkuAsync("wpctl", "set-volume", "@DEFAULT_AUDIO_SINK@", $"{y}%");
            }
        }
        finally { _yaziyor = false; }
        if (!_pactl) await YenileAsync();
    }

    public async Task SesKapatAsync() { if (_pactl) await Komut.OkuAsync("pactl", "set-sink-mute", "@DEFAULT_SINK@", "toggle"); else await Komut.OkuAsync("wpctl", "set-mute", "@DEFAULT_AUDIO_SINK@", "toggle"); await YenileAsync(); }
    public async Task MikrofonKapatAsync() { if (_pactl) await Komut.OkuAsync("pactl", "set-source-mute", "@DEFAULT_SOURCE@", "toggle"); else await Komut.OkuAsync("wpctl", "set-mute", "@DEFAULT_AUDIO_SOURCE@", "toggle"); await YenileAsync(); }

    public void Dispose() { try { _dinleyen?.Kill(); } catch (InvalidOperationException) { } }
}
