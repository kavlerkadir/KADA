using System.Runtime.InteropServices;
using Kada.Core;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace Kada.Services;

/// <summary>
/// Yalnızca şarkıyı çalan uygulamanın sesi (Windows ses karıştırıcısındaki satırı). Genel sese hiç dokunmaz;
/// uygulama kesin bulunamazsa hiçbir şey değişmez.
/// </summary>
public sealed class SarkiSesServisi
{
    readonly SemaphoreSlim _sira = new(1, 1);
    string? _sonNot;

    /// <summary>0-1 arası ses; şarkının sesi bulunamazsa null.</summary>
    public Task<double?> OkuAsync(string kaynak) => SiradaAsync(kaynak, null);

    /// <summary>Yeni sesi şimdiki sesten hesaplatır. Art arda basılan tuşlar sıraya girer, hiçbiri kaybolmaz.</summary>
    public Task<double?> AyarlaAsync(string kaynak, Func<double, double> yeni) => SiradaAsync(kaynak, yeni);

    async Task<double?> SiradaAsync(string kaynak, Func<double, double>? yeni)
    {
        if (kaynak.Length == 0) return null;
        await _sira.WaitAsync();
        try { return await Task.Run(() => Yap(kaynak, yeni)); }
        catch (Exception e) { Gunluk.Yaz("Şarkının sesi", e); return null; }
        finally { _sira.Release(); }
    }

    double? Yap(string kaynak, Func<double, double>? yeni)
    {
        var surecler = Surecler();
        SesSureci? Bul(int no) => surecler.TryGetValue(no, out var s) ? new(no, s.Ad, PencereServisi.SurecKimligi((uint)no)) : null;
        SesSureci? Ust(int no) => surecler.TryGetValue(no, out var s) && s.Ust != no ? Bul(s.Ust) : null;
        var ben = Bul(Environment.ProcessId) ?? new(Environment.ProcessId, "Kada");
        var bulunan = new List<(AudioSessionControl Oturum, bool Etkin)>();
        var cihazlar = new List<MMDevice>();
        var gorulen = new List<string>();
        try
        {
            using var n = new MMDeviceEnumerator();
            foreach (var c in n.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                cihazlar.Add(c);
                SessionCollection? liste;
                try { liste = c.AudioSessionManager.Sessions; }
                catch (Exception e) when (e is COMException or NotImplementedException) { continue; } // Çıkış tam o sırada çıkarılmış olabilir.
                for (var i = 0; liste is not null && i < liste.Count; i++)
                {
                    var o = liste[i];
                    if (o.IsSystemSoundsSession || o.State == AudioSessionState.AudioSessionStateExpired || Bul((int)o.GetProcessID) is not { } s) { o.Dispose(); continue; }
                    gorulen.Add(s.Ad);
                    if (SesEslesme.Windows(kaynak, s, Ust, ben)) bulunan.Add((o, o.State == AudioSessionState.AudioSessionStateActive)); else o.Dispose();
                }
            }
            if (bulunan.Count == 0)
            {
                var not = $"Şarkının sesi bulunamadı: kaynak={kaynak}, ses çıkaranlar={string.Join(",", gorulen.Distinct())}";
                if (not != _sonNot) Gunluk.Yaz(_sonNot = not);
                return null;
            }
            var ilk = bulunan.OrderByDescending(x => x.Etkin).First().Oturum.SimpleAudioVolume;
            var simdi = ilk.Mute ? 0 : ilk.Volume;
            if (yeni is null) return simdi;
            var y = Math.Clamp(yeni(simdi), 0, 1);
            foreach (var (o, _) in bulunan)
            {
                o.SimpleAudioVolume.Volume = (float)y;
                if (y > 0 && o.SimpleAudioVolume.Mute) o.SimpleAudioVolume.Mute = false;
            }
            return y;
        }
        finally { foreach (var (o, _) in bulunan) o.Dispose(); foreach (var c in cihazlar) c.Dispose(); }
    }

    static Dictionary<int, (int Ust, string Ad)> Surecler()
    {
        var d = new Dictionary<int, (int, string)>();
        var h = CreateToolhelp32Snapshot(2, 0);
        if (h == -1) return d;
        try
        {
            var e = new PROCESSENTRY32W { Boy = Marshal.SizeOf<PROCESSENTRY32W>() };
            for (var var_ = Process32FirstW(h, ref e); var_; var_ = Process32NextW(h, ref e))
                d[e.No] = (e.Ust, e.Dosya.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? e.Dosya[..^4] : e.Dosya);
        }
        finally { CloseHandle(h); }
        return d;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32W { public int Boy, Kullanim, No; public IntPtr Yigin; public int Modul, Is, Ust, Oncelik, Bayrak; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Dosya; }
    [DllImport("kernel32")] static extern IntPtr CreateToolhelp32Snapshot(uint tur, uint no);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr h, ref PROCESSENTRY32W e);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr h, ref PROCESSENTRY32W e);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
}
