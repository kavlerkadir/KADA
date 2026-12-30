using Kada.Core;
using Tmds.DBus.Protocol;

namespace Kada.Linux;

public sealed record BtCihazi(string Yol, string Ad, BtTuru Tur, bool Bagli, bool Esli, int? Pil);

/// <summary>BlueZ üzerinden Bluetooth.</summary>
public sealed class BluetoothServisi
{
    const string Bz = "org.bluez";
    static Task<DBusConnection?> Y => Veriyolu.Sistem;
    string? _alici;

    public bool Var => _alici is not null;
    public bool Acik { get; private set; }
    public List<BtCihazi> Cihazlar { get; private set; } = [];

    public async Task YenileAsync()
    {
        var (n, _) = await Veriyolu.CagirAsync(Y, Bz, "/", "org.freedesktop.DBus.ObjectManager", "GetManagedObjects", null, null, static (m, _) =>
        {
            var r = m.GetBodyReader();
            var d = new Dictionary<string, Dictionary<string, Dictionary<string, VariantValue>>>();
            for (var son = r.ReadDictionaryStart(); r.HasNext(son);)
            {
                var ic = d[r.ReadObjectPathAsString()] = [];
                for (var s2 = r.ReadDictionaryStart(); r.HasNext(s2);) { var ad = r.ReadString(); ic[ad] = r.ReadDictionaryOfStringToVariantValue(); }
            }
            return d;
        }, 5);
        n ??= [];
        _alici = n.Where(x => x.Value.ContainsKey(Bz + ".Adapter1")).Select(x => x.Key).Order().FirstOrDefault();
        Acik = _alici is not null && n[_alici][Bz + ".Adapter1"].Evet("Powered");
        Cihazlar = !Acik ? [] : [.. n.Where(x => x.Value.ContainsKey(Bz + ".Device1")).Select(x =>
        {
            var c = x.Value[Bz + ".Device1"];
            var sinif = (int)(c.Sayi("Class") ?? 0);
            var pil = x.Value.TryGetValue(Bz + ".Battery1", out var p) ? (int?)p.Sayi("Percentage") : null;
            return (Adli: c.ContainsKey("Name"), C: new BtCihazi(x.Key, c.Yazi("Alias") ?? "", Kablosuz.Tur(sinif == 0 ? null : (sinif >> 8) & 0x1F, (sinif >> 2) & 0x3F, (int?)c.Sayi("Appearance")), c.Evet("Connected"), c.Evet("Paired"), pil));
        }).Where(x => x.C.Esli || x.Adli).Select(x => x.C).OrderByDescending(c => c.Bagli).ThenByDescending(c => c.Esli).ThenBy(c => c.Ad, StringComparer.CurrentCultureIgnoreCase)];
    }

    public async Task<bool> AcKapaAsync(bool ac) => _alici is { } a && await Veriyolu.OzellikYazAsync(Y, Bz, a, Bz + ".Adapter1", "Powered", ac);
    public Task AraAsync(bool ac) => _alici is { } a ? Veriyolu.YapAsync(Y, Bz, a, Bz + ".Adapter1", ac ? "StartDiscovery" : "StopDiscovery") : Task.CompletedTask;

    public async Task<bool> BaglanAsync(BtCihazi c)
    {
        if (!c.Esli)
        {
            if (await Veriyolu.YapAsync(Y, Bz, c.Yol, Bz + ".Device1", "Pair", saniye: 40) is not null) return false;
            await Veriyolu.OzellikYazAsync(Y, Bz, c.Yol, Bz + ".Device1", "Trusted", true);
        }
        return await Veriyolu.YapAsync(Y, Bz, c.Yol, Bz + ".Device1", "Connect", saniye: 40) is null;
    }

    public async Task<bool> KesAsync(BtCihazi c) => await Veriyolu.YapAsync(Y, Bz, c.Yol, Bz + ".Device1", "Disconnect") is null;
}
