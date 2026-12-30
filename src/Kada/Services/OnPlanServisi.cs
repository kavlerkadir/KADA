using System.Diagnostics;
using System.Windows.Threading;
using Kada.Core;

namespace Kada.Services;

/// <summary>Öndeki pencereyi olaylarla izler; başka süreçlere kod yüklemez.</summary>
public sealed class OnPlanServisi : IDisposable
{
    readonly Native.WinEventProc _onPlan, _konum;
    readonly DispatcherTimer _bekle;
    readonly Func<Dikdortgen> _adaMonitoru;
    readonly Func<IntPtr> _bizim;
    readonly IntPtr _kanca1, _kanca2;
    IntPtr _konumKancasi, _izlenen;

    public bool TamEkranVar { get; private set; }
    public string Uygulama { get; private set; } = "";
    public event Action? Degisti;

    public OnPlanServisi(Dispatcher ui, Func<Dikdortgen> adaMonitoru, Func<IntPtr> bizimPencere)
    {
        (_adaMonitoru, _bizim) = (adaMonitoru, bizimPencere);
        _bekle = new(DispatcherPriority.Normal, ui) { Interval = TimeSpan.FromMilliseconds(120) };
        _bekle.Tick += (_, _) => { _bekle.Stop(); Kontrol(); };
        _onPlan = (_, _, _, _, _, _, _) => Planla();
        _konum = (_, _, h, nesne, _, _, _) => { if (nesne == 0 && h == _izlenen) Planla(); };
        _kanca1 = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, 0, _onPlan, 0, 0, 0);
        _kanca2 = Native.SetWinEventHook(Native.EVENT_SYSTEM_MINIMIZEEND, Native.EVENT_SYSTEM_MINIMIZEEND, 0, _onPlan, 0, 0, 0);
        Planla();
    }

    void Planla() { if (!_bekle.IsEnabled) _bekle.Start(); }

    /// <summary>Kaçan pencere olayına karşı ucuz denetim.</summary>
    public void DegistiyseBak() { var h = Native.GetForegroundWindow(); if (h != _izlenen && h != _bizim()) Planla(); }

    public void Kontrol()
    {
        var h = Native.GetForegroundWindow();
        if (h != 0 && h == _bizim()) return; // Oyunun üstünde kısayolla açılan ada, oyunu "kapanmış" saydırmasın.
        if (h != _izlenen) Izle(h);
        var tam = false;
        if (h != 0 && Native.GetWindowRect(h, out var r))
        {
            var baslikli = (Native.GetWindowLongPtr(h, Native.GWL_STYLE) & Native.WS_CAPTION) == Native.WS_CAPTION;
            tam = TamEkran.Mi(r.D, _adaMonitoru(), Native.SinifAdi(h), Native.IsZoomed(h), baslikli);
        }
        // 3: özel tam ekran Direct3D, 4: sunum kipi.
        if (!tam && Native.SHQueryUserNotificationState(out var d) == 0) tam = d is 3 or 4;
        TamEkranVar = tam;
        Degisti?.Invoke();
    }

    void Izle(IntPtr h)
    {
        if (_konumKancasi != 0) Native.UnhookWinEvent(_konumKancasi);
        _konumKancasi = 0;
        _izlenen = h;
        Uygulama = "";
        if (h == 0) return;
        var tid = Native.GetWindowThreadProcessId(h, out var pid);
        // Konum olayları çok sık gelir; yalnızca öndeki pencerenin iş parçacığı dinlenir.
        _konumKancasi = Native.SetWinEventHook(Native.EVENT_OBJECT_LOCATIONCHANGE, Native.EVENT_OBJECT_LOCATIONCHANGE, 0, _konum, pid, tid, 0);
        try { using var p = Process.GetProcessById((int)pid); Uygulama = p.ProcessName; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
    }

    public void Dispose()
    {
        _bekle.Stop();
        foreach (var k in new[] { _kanca1, _kanca2, _konumKancasi }) if (k != 0) Native.UnhookWinEvent(k);
    }
}
