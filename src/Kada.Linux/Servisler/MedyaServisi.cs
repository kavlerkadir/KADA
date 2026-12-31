using Kada.Core;
using Tmds.DBus.Protocol;

namespace Kada.Linux;

public sealed record Calan(string Servis, string Baslik, string Sanatci, string? Kapak, bool Caliyor, TimeSpan Konum, TimeSpan Sure, DateTimeOffset An, double Hiz, bool Sarilir, string? Parca)
{
    public TimeSpan SimdikiKonum => MedyaKonumu.Hesapla(Konum, Sure, An, Hiz, Caliyor, DateTimeOffset.UtcNow);
}

/// <summary>Çalan şarkı: tarayıcılar, Spotify, VLC ve diğerleri MPRIS ile bildirir.</summary>
public sealed class MedyaServisi
{
    const string On = "org.mpris.MediaPlayer2", Nesne = "/org/mpris/MediaPlayer2", Oynatici = On + ".Player";
    int _bekleyen;
    string? _son;

    public Calan? Durum { get; private set; }
    /// <summary>Kullanıcının seçtiği müzik uygulaması; aynı anda başka bir şey de çalıyorsa bu öne geçer.</summary>
    public string? Tercih { get; set; }
    public event Action? Degisti;

    public async Task BaslaAsync()
    {
        await Veriyolu.DinleAsync(Veriyolu.Oturum, new MatchRule { Type = MessageType.Signal, Path = Nesne }, _ => Tetikle());
        await Veriyolu.DinleAsync(Veriyolu.Oturum, new MatchRule { Type = MessageType.Signal, Interface = "org.freedesktop.DBus", Member = "NameOwnerChanged" }, m => { if (m.GetBodyReader().ReadString().StartsWith(On)) Tetikle(); });
        await YenileAsync();
    }

    void Tetikle()
    {
        if (Interlocked.Exchange(ref _bekleyen, 1) == 1) return;
        _ = Task.Run(async () => { await Task.Delay(80); Interlocked.Exchange(ref _bekleyen, 0); await YenileAsync(); });
    }

    public async Task YenileAsync()
    {
        var bulunan = new List<Calan>();
        if (await Veriyolu.Oturum is { } b)
        {
            string[] adlar;
            try { adlar = await b.ListServicesAsync(); }
            catch (Exception e) when (e is DBusExceptionBase or IOException or ObjectDisposedException) { return; }
            // playerctld ve KDE'nin köprüsü başka oynatıcıların kopyasıdır.
            foreach (var s in adlar.Where(a => a.StartsWith(On + ".") && !a.EndsWith(".playerctld")).Order())
                if (Coz(s, await Veriyolu.HepsiAsync(Veriyolu.Oturum, s, Nesne, Oynatici)) is { } c) bulunan.Add(c);
        }
        var d = bulunan.FirstOrDefault(c => c.Caliyor && Tercih is { } t && c.Servis.Contains(t, StringComparison.OrdinalIgnoreCase)) ?? bulunan.FirstOrDefault(c => c.Caliyor && c.Servis == _son) ?? bulunan.FirstOrDefault(c => c.Caliyor) ?? bulunan.FirstOrDefault(c => c.Servis == _son) ?? bulunan.FirstOrDefault();
        _son = d?.Servis;
        Durum = d;
        Degisti?.Invoke();
    }

    static Calan? Coz(string servis, Dictionary<string, VariantValue> o)
    {
        var durum = o.Yazi("PlaybackStatus");
        if (durum is not ("Playing" or "Paused") || !o.TryGetValue("Metadata", out var mv) || mv.Type != VariantValueType.Dictionary) return null;
        var m = mv.GetDictionary<string, VariantValue>();
        var baslik = m.Yazi("xesam:title");
        if (string.IsNullOrWhiteSpace(baslik)) return null;
        var sanatci = m.TryGetValue("xesam:artist", out var a) ? a.Type == VariantValueType.Array && a.ItemType == VariantValueType.String ? string.Join(", ", a.GetArray<string>()) : m.Yazi("xesam:artist") ?? "" : "";
        return new(servis, baslik, sanatci, m.Yazi("mpris:artUrl"), durum == "Playing", Mikro(o.Sayi("Position")), Mikro(m.Sayi("mpris:length")), DateTimeOffset.UtcNow, o.Sayi("Rate") ?? 1, o.Evet("CanSeek"), m.Yazi("mpris:trackid"));
    }

    static TimeSpan Mikro(double? us) => us is > 0 and < 1e13 ? TimeSpan.FromMicroseconds(us.Value) : TimeSpan.Zero;

    Task Yap(string uye) => Durum is { } d ? Veriyolu.YapAsync(Veriyolu.Oturum, d.Servis, Nesne, Oynatici, uye) : Task.CompletedTask;
    public Task OynatAsync() => Yap("PlayPause");
    public Task DuraklatAsync() => Durum is { Caliyor: true } ? Yap("Pause") : Task.CompletedTask;
    public Task SonrakiAsync() => Yap("Next");
    public Task OncekiAsync() => Yap("Previous");

    public async Task<double?> OynaticiSesiAsync(string servis) => (await Veriyolu.HepsiAsync(Veriyolu.Oturum, servis, Nesne, Oynatici)).Sayi("Volume");
    public Task<bool> OynaticiSesiYazAsync(string servis, double ses) => Veriyolu.OzellikYazAsync(Veriyolu.Oturum, servis, Nesne, Oynatici, "Volume", ses);
    public async Task<string?> OynaticiAdiAsync(string servis) => (await Veriyolu.HepsiAsync(Veriyolu.Oturum, servis, Nesne, On)).Yazi("Identity");

    public async Task SarAsync(TimeSpan konum)
    {
        if (Durum is not { } d) return;
        var us = (long)konum.TotalMicroseconds;
        if (d.Parca is { } p && p.StartsWith('/')) await Veriyolu.YapAsync(Veriyolu.Oturum, d.Servis, Nesne, Oynatici, "SetPosition", "ox", (ref MessageWriter w) => { w.WriteObjectPath(p); w.WriteInt64(us); });
        else await Veriyolu.YapAsync(Veriyolu.Oturum, d.Servis, Nesne, Oynatici, "Seek", "x", (ref MessageWriter w) => w.WriteInt64(us - (long)d.SimdikiKonum.TotalMicroseconds));
        await YenileAsync();
    }
}
