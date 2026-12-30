using System.Runtime.InteropServices;
using Kada.Core;
using NAudio.CoreAudioApi;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace Kada.Services;

public sealed record BtCihaz(string Ad, BtTuru Tur, bool Bagli, bool Eslesmis, Guid Kap, string Kimlik);

/// <summary>Eşleşmiş Bluetooth cihazları, ses cihazlarını bağlama ve yeni cihaz eşleştirme.</summary>
public static class BluetoothServisi
{
    const string Kap = "System.Devices.Aep.ContainerId", Bagli = "System.Devices.Aep.IsConnected", Sinif = "System.Devices.Aep.Bluetooth.Cod.Major",
        AltSinif = "System.Devices.Aep.Bluetooth.Cod.Minor", Gorunum = "System.Devices.Aep.Bluetooth.Le.Appearance";
    static readonly string[] Alanlar = [Kap, Bagli, Sinif, AltSinif, Gorunum];

    public static async Task<List<BtCihaz>?> EslesmislerAsync()
    {
        try
        {
            var hepsi = new List<BtCihaz>();
            foreach (var secici in new[] { BluetoothDevice.GetDeviceSelectorFromPairingState(true), BluetoothLEDevice.GetDeviceSelectorFromPairingState(true) })
                foreach (var d in await DeviceInformation.FindAllAsync(secici, Alanlar, DeviceInformationKind.AssociationEndpoint))
                    hepsi.Add(Cevir(d.Id, d.Name, d.Properties, true));
            return Birlestir(hepsi);
        }
        catch (Exception e) { Gunluk.Yaz("Bluetooth listesi", e); return null; }
    }

    public static List<BtCihaz> Birlestir(IEnumerable<BtCihaz> hepsi) =>
        [.. hepsi.Where(d => !string.IsNullOrWhiteSpace(d.Ad))
            .GroupBy(d => d.Kap == Guid.Empty ? d.Kimlik : d.Kap.ToString())
            .Select(g => g.OrderBy(d => d.Tur == BtTuru.Diger).First() with { Bagli = g.Any(d => d.Bagli) })
            .OrderByDescending(d => d.Bagli).ThenBy(d => d.Ad, StringComparer.CurrentCultureIgnoreCase)];

    static BtCihaz Cevir(string id, string ad, IReadOnlyDictionary<string, object> o, bool eslesmis)
    {
        int? Sayi(string a) => o.TryGetValue(a, out var v) && v is IConvertible c ? c.ToInt32(null) : null;
        return new(ad, Kablosuz.Tur(Sayi(Sinif), Sayi(AltSinif), Sayi(Gorunum)), o.TryGetValue(Bagli, out var b) && b is true, eslesmis,
            o.TryGetValue(Kap, out var k) && k is Guid g ? g : Guid.Empty, id);
    }

    // ---- Bağlama ----

    /// <summary>
    /// Windows'ta uygulamaların kullanabildiği tek bağlama yolu ses cihazları içindir (KSPROPERTY_ONESHOT_RECONNECT).
    /// Klavye, fare ve kol açılınca kendisi bağlanır. Cihazın ses uçları yoksa null döner.
    /// </summary>
    public static bool? Bagla(Guid kap, bool bagla)
    {
        if (kap == Guid.Empty) return null;
        try
        {
            var uclar = new List<string>();
            using (var n = new MMDeviceEnumerator())
                foreach (var c in n.EnumerateAudioEndPoints(DataFlow.All, DeviceState.All))
                    using (c)
                        try { if (c.Properties[KapAnahtari]?.Value is Guid g && g == kap) uclar.Add(c.ID); }
                        catch (Exception e) when (e is COMException or NotImplementedException or InvalidCastException) { }
            if (uclar.Count == 0) return null;

            var sayac = (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new("BCDE0395-E52F-467C-8E3D-C4579291692E"), true)!)!;
            var suzgecler = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var u in uclar)
            {
                if (sayac.GetDevice(u, out var uc) != 0 || uc.Activate(typeof(IDeviceTopology).GUID, 23, 0, out var t) != 0) continue;
                var yapi = (IDeviceTopology)t;
                if (yapi.GetConnectorCount(out var adet) != 0) continue;
                for (var i = 0u; i < adet; i++)
                    if (yapi.GetConnector(i, out var b) == 0 && b.GetDeviceIdConnectedTo(out var id) == 0 && id is not null) suzgecler.Add(id);
            }
            var oldu = false;
            foreach (var id in suzgecler.Where(s => s.Contains(@"\\?\bth", StringComparison.OrdinalIgnoreCase)))
            {
                if (sayac.GetDevice(id, out var suzgec) != 0 || suzgec.Activate(typeof(IKsControl).GUID, 23, 0, out var k) != 0) continue;
                var istek = new KSPROPERTY { Set = new("7fa06c40-b8f6-4c7e-8556-e8c33a12e54d"), Id = bagla ? 0 : 1, Flags = 1 };
                var h = ((IKsControl)k).KsProperty(ref istek, Marshal.SizeOf<KSPROPERTY>(), 0, 0, out _);
                if (h >= 0) oldu = true; else Gunluk.Yaz($"Bluetooth bağlama: 0x{h:X}");
            }
            return suzgecler.Count == 0 ? null : oldu;
        }
        catch (Exception e) { Gunluk.Yaz("Bluetooth bağlama", e); return false; }
    }

    static readonly PropertyKey KapAnahtari = new(new("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);

    // ---- Yeni cihaz ----

    /// <summary>Eşleşmemiş cihazları arar; bırakılınca arama durur. <paramref name="bulundu"/> başka sıradan gelir.</summary>
    public static IDisposable? Ara(Action<BtCihaz> bulundu)
    {
        var izleyiciler = new List<DeviceWatcher>();
        try
        {
            foreach (var secici in new[] { BluetoothDevice.GetDeviceSelectorFromPairingState(false), BluetoothLEDevice.GetDeviceSelectorFromPairingState(false) })
            {
                var w = DeviceInformation.CreateWatcher(secici, Alanlar, DeviceInformationKind.AssociationEndpoint);
                w.Added += (_, d) => { if (!string.IsNullOrWhiteSpace(d.Name) && d.Pairing.CanPair) bulundu(Cevir(d.Id, d.Name, d.Properties, false)); };
                w.Updated += (_, _) => { }; // Dinlenmezse arama sürmez.
                w.Start();
                izleyiciler.Add(w);
            }
            return new Durdur(izleyiciler);
        }
        catch (Exception e) { Gunluk.Yaz("Bluetooth arama", e); new Durdur(izleyiciler).Dispose(); return null; }
    }

    sealed class Durdur(List<DeviceWatcher> hepsi) : IDisposable
    {
        public void Dispose() { foreach (var w in hepsi) try { if (w.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) w.Stop(); } catch (Exception e) { Gunluk.Yaz("Bluetooth arama", e); } hepsi.Clear(); }
    }

    /// <summary>
    /// <paramref name="kodSor"/>, iki cihazda aynı olması gereken kodu kullanıcıya sorar; <paramref name="kodGoster"/> cihaza yazılacak kodu gösterir.
    /// </summary>
    public static async Task<bool> EslestirAsync(string kimlik, Func<string, Task<bool>> kodSor, Action<string> kodGoster)
    {
        try
        {
            var d = await DeviceInformation.CreateFromIdAsync(kimlik, Alanlar, DeviceInformationKind.AssociationEndpoint);
            var ozel = d.Pairing.Custom;
            async void Istek(DeviceInformationCustomPairing _, DevicePairingRequestedEventArgs e)
            {
                var bekleme = e.GetDeferral();
                try
                {
                    switch (e.PairingKind)
                    {
                        case DevicePairingKinds.ConfirmOnly: e.Accept(); break; // Kullanıcı cihaza basarak zaten onayladı.
                        case DevicePairingKinds.DisplayPin: kodGoster(e.Pin); e.Accept(); break;
                        case DevicePairingKinds.ConfirmPinMatch: if (await kodSor(e.Pin)) e.Accept(); break;
                    }
                }
                catch (Exception h) { Gunluk.Yaz("Bluetooth eşleştirme", h); }
                finally { bekleme.Complete(); }
            }
            ozel.PairingRequested += Istek;
            try
            {
                var s = await ozel.PairAsync(DevicePairingKinds.ConfirmOnly | DevicePairingKinds.DisplayPin | DevicePairingKinds.ConfirmPinMatch);
                if (s.Status is DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired) return true;
                Gunluk.Yaz($"Bluetooth eşleştirme: {s.Status}");
                return false;
            }
            finally { ozel.PairingRequested -= Istek; }
        }
        catch (Exception e) { Gunluk.Yaz("Bluetooth eşleştirme", e); return false; }
    }

    // ---- Ses uçları (mmdeviceapi.h, devicetopology.h, ks.h) ----

    [StructLayout(LayoutKind.Sequential)] struct KSPROPERTY { public Guid Set; public int Id, Flags; }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(); void GetDefaultAudioEndpoint();
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice cihaz);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate([MarshalAs(UnmanagedType.LPStruct)] Guid iid, int baglam, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object nesne);
    }

    [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeviceTopology
    {
        [PreserveSig] int GetConnectorCount(out uint adet);
        [PreserveSig] int GetConnector(uint sira, out IConnector baglayici);
    }

    [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IConnector
    {
        void GetType_(); void GetDataFlow(); void ConnectTo(); void Disconnect(); void IsConnected(); void GetConnectedTo(); void GetConnectorIdConnectedTo();
        [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string? id);
    }

    [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IKsControl
    {
        [PreserveSig] int KsProperty(ref KSPROPERTY istek, int boy, IntPtr veri, int veriBoyu, out int donen);
    }
}
