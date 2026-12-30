using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Kada.Core;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Kada.Services;

/// <summary>
/// Mikrofonu ve kamerayı o an hangi uygulamaların kullandığını Windows'un gizlilik kayıtlarından okur.
/// Kayıt değişince haber alır; aralıklı yoklama yapmaz, mikrofonu ya da kamerayı açmaz.
/// </summary>
public sealed class GizlilikServisi(Dispatcher ui) : IDisposable
{
    const string Kok = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
    readonly List<(RegistryKey Anahtar, AutoResetEvent Olay, RegisteredWaitHandle Bekleme)> _izlenen = [];
    bool _kapandi;

    public IReadOnlyList<string> Mikrofon { get; private set; } = [];
    public IReadOnlyList<string> Kamera { get; private set; } = [];
    public event Action? Degisti;

    public void Baslat()
    {
        foreach (var ad in new[] { "microphone", "webcam" })
            try
            {
                if (Registry.CurrentUser.OpenSubKey(Kok + ad) is not { } k) { Gunluk.Yaz($"Gizlilik kaydı yok: {ad}"); continue; }
                var olay = new AutoResetEvent(false);
                Dinle(k, olay);
                _izlenen.Add((k, olay, ThreadPool.RegisterWaitForSingleObject(olay, (_, _) => ui.BeginInvoke(() =>
                {
                    if (_kapandi) return;
                    Dinle(k, olay); // Okumadan önce yeniden kurulur; arada olan değişiklik kaçmaz.
                    Oku();
                }), null, -1, false)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { Gunluk.Yaz("Gizlilik kaydı", e); }
        Oku();
    }

    static void Dinle(RegistryKey k, AutoResetEvent olay)
    {
        var sonuc = RegNotifyChangeKeyValue(k.Handle, true, 1 | 4 | 0x10000000 /* anahtar, değer, iş parçacığından bağımsız */, olay.SafeWaitHandle, true);
        if (sonuc != 0) Gunluk.Yaz($"Gizlilik kaydı izlenemiyor: {sonuc}");
    }

    void Oku()
    {
        var (m, k) = (Kullananlar("microphone"), Kullananlar("webcam"));
        if (m.SequenceEqual(Mikrofon) && k.SequenceEqual(Kamera)) return;
        (Mikrofon, Kamera) = (m, k);
        Degisti?.Invoke();
    }

    static List<string> Kullananlar(string ad)
    {
        var liste = new List<string>();
        try
        {
            using var kok = Registry.CurrentUser.OpenSubKey(Kok + ad);
            if (kok is null) return liste;
            Tara(kok, false);
            using var masaustu = kok.OpenSubKey("NonPackaged");
            if (masaustu is not null) Tara(masaustu, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { Gunluk.Yaz("Gizlilik okuma", e); }
        return [.. liste.Distinct().Order()];

        void Tara(RegistryKey ust, bool masaustu)
        {
            foreach (var alt in ust.GetSubKeyNames())
            {
                using var k = ust.OpenSubKey(alt);
                if (k is null || !Gizlilik.Kullaniliyor(k.GetValue("LastUsedTimeStart"), k.GetValue("LastUsedTimeStop"))) continue;
                var uygulama = Gizlilik.UygulamaAdi(alt);
                // Çöken uygulamanın kaydı açık kalabilir; süreci yaşamıyorsa sayılmaz.
                if (masaustu && !Calisiyor(uygulama)) continue;
                liste.Add(uygulama);
            }
        }
    }

    static bool Calisiyor(string ad)
    {
        var p = Process.GetProcessesByName(ad);
        foreach (var x in p) x.Dispose();
        return p.Length > 0;
    }

    public void Dispose()
    {
        _kapandi = true;
        foreach (var (k, o, b) in _izlenen) { b.Unregister(null); k.Dispose(); o.Dispose(); }
        _izlenen.Clear();
    }

    [DllImport("advapi32")] static extern int RegNotifyChangeKeyValue(SafeRegistryHandle k, bool alt, uint suzgec, SafeWaitHandle olay, bool zamansiz);
}
