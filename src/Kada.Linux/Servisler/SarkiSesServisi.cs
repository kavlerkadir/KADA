using System.Text.Json;
using Kada.Core;
using Tmds.DBus.Protocol;

namespace Kada.Linux;

/// <summary>
/// Yalnızca şarkıyı çalan uygulamanın sesi. PulseAudio ya da PipeWire'daki satırı değişir; genel sese dokunulmaz.
/// Satırı bulunamazsa oynatıcının kendi ses ayarı denenir.
/// </summary>
public sealed class SarkiSesServisi(MedyaServisi medya)
{
    readonly SemaphoreSlim _sira = new(1, 1);
    readonly bool _pactl = Komut.Var("pactl");

    public Task<double?> OkuAsync() => SiradaAsync(null);
    /// <summary>Art arda basılan tuşlar sıraya girer; her biri bir öncekinin sonucundan hesaplanır.</summary>
    public Task<double?> AyarlaAsync(Func<double, double> yeni) => SiradaAsync(yeni);

    async Task<double?> SiradaAsync(Func<double, double>? yeni)
    {
        if (medya.Durum is not { } d) return null;
        await _sira.WaitAsync();
        try
        {
            var satirlar = _pactl ? await SatirlarAsync(d.Servis) : [];
            if (satirlar.Count > 0)
            {
                var ilk = satirlar.OrderBy(s => s.Bekliyor).First();
                var simdi = ilk.Kapali ? 0 : ilk.Yuzde / 100.0;
                if (yeni is null) return simdi;
                var y = Math.Clamp(yeni(simdi), 0, 1);
                foreach (var s in satirlar)
                {
                    await Komut.OkuAsync("pactl", "set-sink-input-volume", $"{s.No}", $"{Math.Round(y * 100)}%");
                    if (y > 0 && s.Kapali) await Komut.OkuAsync("pactl", "set-sink-input-mute", $"{s.No}", "0");
                }
                return y;
            }
            if (await medya.OynaticiSesiAsync(d.Servis) is not { } ses) return null;
            if (yeni is null) return Math.Clamp(ses, 0, 1);
            var hedef = Math.Clamp(yeni(Math.Clamp(ses, 0, 1)), 0, 1);
            // Bazı tarayıcılar bu özelliği gösterir ama değiştirmez; değişmediyse değişti denmez.
            return await medya.OynaticiSesiYazAsync(d.Servis, hedef) && await medya.OynaticiSesiAsync(d.Servis) is { } son && Math.Abs(son - hedef) < 0.02 ? hedef : null;
        }
        finally { _sira.Release(); }
    }

    async Task<List<LinuxSes>> SatirlarAsync(string servis)
    {
        var hepsi = Coz(await Komut.OkuAsync("pactl", "-f", "json", "list", "sink-inputs"));
        if (hepsi.Count == 0) return [];
        var no = (await Veriyolu.CagirAsync(Veriyolu.Oturum, "org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "GetConnectionUnixProcessID", "s", (ref MessageWriter w) => w.WriteString(servis), static (m, _) => m.GetBodyReader().ReadUInt32(), 3)).Deger;
        var sahip = no > 0 && ProgramAdi((int)no) is { } ad ? new SesSureci((int)no, ad) : null;
        var kimlik = await medya.OynaticiAdiAsync(servis);
        return [.. hepsi.Where(s => SesEslesme.Linux(servis[(servis.IndexOf("MediaPlayer2.", StringComparison.Ordinal) + 13)..], kimlik, sahip, s, n => sahip is not null && Altinda(n, sahip.No)))];
    }

    static string? ProgramAdi(int no)
    {
        try { return Path.GetFileName(new FileInfo($"/proc/{no}/exe").LinkTarget?.Replace(" (deleted)", "")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return DonanimServisi.Oku($"/proc/{no}/comm"); }
    }

    static bool Altinda(int no, int ust)
    {
        for (var i = 0; i < 12 && no > 1; i++)
        {
            if (no == ust) return true;
            // "pid (ad) durum üst ..." satırında ad boşluk ve parantez içerebilir.
            var s = DonanimServisi.Oku($"/proc/{no}/stat");
            if (s is null || s[(s.LastIndexOf(')') + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries) is not [_, var u, ..] || !int.TryParse(u, out no)) return false;
        }
        return false;
    }

    public static List<LinuxSes> Coz(string? json)
    {
        try
        {
            using var b = JsonDocument.Parse(json ?? "[]");
            return [.. b.RootElement.EnumerateArray().Select(x =>
            {
                var p = x.TryGetProperty("properties", out var o) && o.ValueKind == JsonValueKind.Object ? o : default;
                string? P(string ad) => p.ValueKind == JsonValueKind.Object && p.TryGetProperty(ad, out var v) ? v.GetString() : null;
                bool E(string ad) => x.TryGetProperty(ad, out var v) && v.ValueKind == JsonValueKind.True;
                var ses = x.TryGetProperty("volume", out var k) && k.ValueKind == JsonValueKind.Object ? k.EnumerateObject().Select(c => c.Value.TryGetProperty("value_percent", out var y) ? SesServisi.Yuzde(y.GetString()) : null).Max() : null;
                return new LinuxSes(x.GetProperty("index").GetInt32(), int.TryParse(P("application.process.id"), out var n) ? n : null, P("application.process.binary"), P("application.name"), ses ?? 100, E("mute"), E("corked"));
            })];
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return []; }
    }
}
