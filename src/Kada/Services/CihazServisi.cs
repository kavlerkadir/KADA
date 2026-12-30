using System.Windows.Threading;
using Kada.Core;
using Microsoft.Win32;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace Kada.Services;

public readonly record struct Pil(bool Var, bool Prizde, int Yuzde);

public sealed class CihazServisi(Dispatcher ui) : IDisposable
{
    readonly PilTakip _takip = new();
    readonly List<DeviceWatcher> _izleyiciler = [];
    readonly Dictionary<string, string> _bagli = [];

    public IReadOnlyList<string> Bagli => [.. _bagli.Values.Distinct()];

    public event Action<PilOlay, int>? PilDegisti;
    public event Action<string, bool>? BluetoothDegisti;

    public static Pil PilOku()
    {
        if (!Native.GetSystemPowerStatus(out var s)) return default;
        var var_ = (s.BatteryFlag & 128) == 0 && s.BatteryFlag != 255 && s.BatteryPercent <= 100;
        return new(var_, s.ACLine == 1, var_ ? s.BatteryPercent : 0);
    }

    public void Baslat()
    {
        PilKontrol();
        SystemEvents.PowerModeChanged += GucDegisti;
        Izle(BluetoothDevice.GetDeviceSelectorFromConnectionStatus);
        Izle(BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus);
    }

    void GucDegisti(object s, PowerModeChangedEventArgs e) => ui.BeginInvoke(PilKontrol);

    void PilKontrol()
    {
        var p = PilOku();
        if (!p.Var) return;
        var olay = _takip.Guncelle(p.Prizde, p.Yuzde);
        if (olay != PilOlay.Yok) PilDegisti?.Invoke(olay, p.Yuzde);
    }

    void Izle(Func<BluetoothConnectionStatus, string> secici)
    {
        try
        {
            var w = DeviceInformation.CreateWatcher(secici(BluetoothConnectionStatus.Connected));
            var hazir = false; // Başlangıçta zaten bağlı olanlar için uyarı verilmez.
            w.Added += (_, d) => { var (id, ad, yeni) = (d.Id, d.Name, hazir); ui.BeginInvoke(() => Ekle(id, ad, yeni)); };
            w.Updated += (_, _) => { };
            w.Removed += (_, d) => { var id = d.Id; ui.BeginInvoke(() => Cikar(id)); };
            w.EnumerationCompleted += (_, _) => hazir = true;
            w.Start();
            _izleyiciler.Add(w);
        }
        catch (Exception e) { Gunluk.Yaz("Bluetooth izleme", e); }
    }

    void Ekle(string id, string ad, bool bildir)
    {
        if (string.IsNullOrWhiteSpace(ad)) return;
        var zatenBagli = _bagli.ContainsValue(ad); // Çift modlu kulaklıklar iki kez görünür.
        _bagli[id] = ad;
        if (bildir && !zatenBagli) BluetoothDegisti?.Invoke(ad, true);
    }

    void Cikar(string id)
    {
        if (_bagli.Remove(id, out var ad) && !_bagli.ContainsValue(ad)) BluetoothDegisti?.Invoke(ad, false);
    }

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= GucDegisti;
        foreach (var w in _izleyiciler) try { w.Stop(); } catch { }
    }
}

public sealed class SistemOlcer
{
    long _bos, _toplam;

    public (double Islemci, double Bellek, double KullanilanGb, double ToplamGb) Oku()
    {
        double islemci = 0;
        if (Native.GetSystemTimes(out var bos, out var cekirdek, out var kullanici))
        {
            var toplam = cekirdek + kullanici; // Çekirdek süresi boşta geçen süreyi içerir.
            if (_toplam > 0 && toplam > _toplam) islemci = 1 - (double)(bos - _bos) / (toplam - _toplam);
            (_bos, _toplam) = (bos, toplam);
        }
        var m = new Native.MEMORYSTATUSEX { Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        Native.GlobalMemoryStatusEx(ref m);
        const double gb = 1024 * 1024 * 1024;
        return (Math.Clamp(islemci, 0, 1), m.Load / 100.0, (m.TotalPhys - m.AvailPhys) / gb, m.TotalPhys / gb);
    }
}
