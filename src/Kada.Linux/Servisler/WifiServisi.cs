using System.Text;
using Kada.Core;
using Tmds.DBus.Protocol;

namespace Kada.Linux;

public enum WifiSonuc { Tamam, ParolaYanlis, Olmadi }

/// <summary>NetworkManager üzerinden Wi-Fi.</summary>
public sealed class WifiServisi
{
    const string Nm = "org.freedesktop.NetworkManager", Kok = "/org/freedesktop/NetworkManager";
    static Task<DBusConnection?> Y => Veriyolu.Sistem;
    string? _aygit;
    readonly Dictionary<string, (string Nokta, bool Sae)> _noktalar = [];

    public bool Var => _aygit is not null;
    public bool Acik { get; private set; }
    public string? BagliAg { get; private set; }

    static async Task<string[]> Yollar(string nesne, string arayuz, string uye) =>
        (await Veriyolu.CagirAsync(Y, Nm, nesne, arayuz, uye, null, null, static (m, _) => m.GetBodyReader().ReadArrayOfObjectPath(), 5)).Deger?.Select(o => o.ToString()).ToArray() ?? [];

    public async Task YenileAsync()
    {
        if (_aygit is null || (await Veriyolu.HepsiAsync(Y, Nm, _aygit, Nm + ".Device")).Count == 0)
        {
            _aygit = null;
            foreach (var a in await Yollar(Kok, Nm, "GetDevices"))
                if ((await Veriyolu.HepsiAsync(Y, Nm, a, Nm + ".Device")).Sayi("DeviceType") == 2) { _aygit = a; break; }
        }
        Acik = _aygit is not null && (await Veriyolu.HepsiAsync(Y, Nm, Kok, Nm)).Evet("WirelessEnabled");
        BagliAg = Acik && await BagliNokta() is { } n ? Ad(await Veriyolu.HepsiAsync(Y, Nm, n, Nm + ".AccessPoint")) : null;
    }

    async Task<string?> BagliNokta() => _aygit is null ? null : (await Veriyolu.HepsiAsync(Y, Nm, _aygit, Nm + ".Device.Wireless")).Yazi("ActiveAccessPoint") is { Length: > 1 } n ? n : null;
    static string? Ad(Dictionary<string, VariantValue> n) => n.TryGetValue("Ssid", out var v) && v.Type == VariantValueType.Array && v.Count > 0 ? Encoding.UTF8.GetString(v.GetArray<byte>()) : null;

    public Task<bool> AcKapaAsync(bool ac) => Veriyolu.OzellikYazAsync(Y, Nm, Kok, Nm, "WirelessEnabled", ac);

    public Task AraAsync() => _aygit is null ? Task.CompletedTask : Veriyolu.YapAsync(Y, Nm, _aygit, Nm + ".Device.Wireless", "RequestScan", "a{sv}", (ref MessageWriter w) => w.WriteDictionary(new Dictionary<string, VariantValue>()));

    /// <summary>Kayıtlı Wi-Fi bağlantıları: ağ adı ve bağlantı yolu.</summary>
    static async Task<Dictionary<string, string>> Kayitlilar()
    {
        var d = new Dictionary<string, string>();
        foreach (var yol in await Yollar(Kok + "/Settings", Nm + ".Settings", "ListConnections"))
        {
            var (ad, _) = await Veriyolu.CagirAsync(Y, Nm, yol, Nm + ".Settings.Connection", "GetSettings", null, null, static (m, _) =>
            {
                var r = m.GetBodyReader();
                string? ad = null;
                for (var son = r.ReadDictionaryStart(); r.HasNext(son);)
                {
                    var bolum = r.ReadString();
                    var ayar = r.ReadDictionaryOfStringToVariantValue();
                    if (bolum == "802-11-wireless" && ayar.TryGetValue("ssid", out var s) && s.Type == VariantValueType.Array) ad = Encoding.UTF8.GetString(s.GetArray<byte>());
                }
                return ad;
            }, 5);
            if (ad is not null) d.TryAdd(ad, yol);
        }
        return d;
    }

    public async Task<List<WifiAgi>> AglarAsync()
    {
        if (_aygit is null) return [];
        var (kayitli, bagli) = (await Kayitlilar(), await BagliNokta());
        var liste = new List<WifiAgi>();
        _noktalar.Clear();
        var enGuclu = new Dictionary<string, double>();
        foreach (var yol in await Yollar(_aygit, Nm + ".Device.Wireless", "GetAllAccessPoints"))
        {
            var n = await Veriyolu.HepsiAsync(Y, Nm, yol, Nm + ".AccessPoint");
            if (Ad(n) is not { Length: > 0 } ad) continue;
            var (guvenlik, sae) = Guvenlik((uint)(n.Sayi("Flags") ?? 0), (uint)(n.Sayi("WpaFlags") ?? 0), (uint)(n.Sayi("RsnFlags") ?? 0));
            var guc = n.Sayi("Strength") ?? 0;
            if (yol == bagli || !enGuclu.TryGetValue(ad, out var g) || guc > g) { enGuclu[ad] = yol == bagli ? 101 : guc; _noktalar[ad] = (yol, sae); }
            liste.Add(new(ad, (int)guc, guvenlik, yol == bagli, kayitli.GetValueOrDefault(ad), 0, 0));
        }
        return Kablosuz.Sirala(liste);
    }

    /// <summary>NM80211ApSecurityFlags: 0x100 parola (PSK), 0x400 WPA3 (SAE), 0x800 şifreli ama parolasız (OWE), 0x200 ve 0x2000 kurumsal.</summary>
    public static (AgGuvenligi, bool Sae) Guvenlik(uint bayrak, uint wpa, uint rsn)
    {
        var g = wpa | rsn;
        if ((g & 0x100) != 0) return (AgGuvenligi.Parola, false);
        if ((g & 0x400) != 0) return (AgGuvenligi.Parola, true);
        if ((g & 0x2200) != 0) return (AgGuvenligi.Kurumsal, false);
        if ((g & 0x1800) != 0) return (AgGuvenligi.Acik, false);
        // WEP artık güvenli değil; sistemin kendi ekranına bırakılır.
        return ((bayrak & 1) != 0 ? AgGuvenligi.Kurumsal : AgGuvenligi.Acik, false);
    }

    public async Task<WifiSonuc> BaglanAsync(WifiAgi ag, string? parola)
    {
        if (_aygit is not { } aygit || !_noktalar.TryGetValue(ag.Ad, out var n)) return WifiSonuc.Olmadi;
        string? etkin, yeni = null;
        if (ag.Profil is { } p && parola is null)
            etkin = (await Veriyolu.CagirAsync(Y, Nm, Kok, Nm, "ActivateConnection", "ooo", (ref MessageWriter w) => { w.WriteObjectPath(p); w.WriteObjectPath(aygit); w.WriteObjectPath(n.Nokta); },
                static (m, _) => m.GetBodyReader().ReadObjectPathAsString())).Deger;
        else
        {
            // Kayıtlı bağlantının parolası yanlışsa yenisi eklenir, eskisi silinir.
            (yeni, etkin) = (await Veriyolu.CagirAsync(Y, Nm, Kok, Nm, "AddAndActivateConnection", "a{sa{sv}}oo", (ref MessageWriter w) =>
            {
                var s = w.WriteDictionaryStart();
                if (parola is not null)
                {
                    w.WriteDictionaryEntryStart();
                    w.WriteString("802-11-wireless-security");
                    w.WriteDictionary(new Dictionary<string, VariantValue> { ["key-mgmt"] = n.Sae ? "sae" : "wpa-psk", ["psk"] = parola });
                }
                w.WriteDictionaryEnd(s);
                w.WriteObjectPath(aygit); w.WriteObjectPath(n.Nokta);
            }, static (m, _) => { var r = m.GetBodyReader(); return (r.ReadObjectPathAsString(), r.ReadObjectPathAsString()); })).Deger;
        }
        if (etkin is null) return WifiSonuc.Olmadi;
        for (var i = 0; i < 60; i++)
        {
            await Task.Delay(500);
            var d = (await Veriyolu.HepsiAsync(Y, Nm, etkin, Nm + ".Connection.Active")).Sayi("State");
            if (d == 2)
            {
                if (yeni is not null && ag.Profil is { } eski) await Veriyolu.YapAsync(Y, Nm, eski, Nm + ".Settings.Connection", "Delete");
                return WifiSonuc.Tamam;
            }
            if (d is null or 4) break;
        }
        if (yeni is not null) await Veriyolu.YapAsync(Y, Nm, yeni, Nm + ".Settings.Connection", "Delete");
        return ag.Guvenlik == AgGuvenligi.Parola ? WifiSonuc.ParolaYanlis : WifiSonuc.Olmadi;
    }

    public Task KesAsync() => _aygit is null ? Task.CompletedTask : Veriyolu.YapAsync(Y, Nm, _aygit, Nm + ".Device", "Disconnect");
}
