using System.Runtime.InteropServices;
using System.Text;
using Kada.Core;

namespace Kada.Linux;

public sealed record AcikPencere(nint No, string Baslik, string Sinif, int Surec, bool Etkin, uint[]? Simge);

/// <summary>
/// Pencere listesi, genel kısayol, tam ekran algılama ve pano bildirimi. Wayland oturumunda yalnızca XWayland'daki pencereler görünür;
/// Wayland, uygulamaların birbirini listelemesine izin vermez.
/// </summary>
public sealed unsafe partial class X11Servisi
{
    const string X = "libX11.so.6";
    [LibraryImport(X)] private static partial nint XOpenDisplay(nint ad);
    [LibraryImport(X)] private static partial nint XDefaultRootWindow(nint d);
    [LibraryImport(X, StringMarshalling = StringMarshalling.Utf8)] private static partial nint XInternAtom(nint d, string ad, int yalnizVarsa);
    [LibraryImport(X)] private static partial int XGetWindowProperty(nint d, nint w, nint ozellik, nint bas, nint uzunluk, int sil, nint tur, out nint gercekTur, out int bicim, out nuint adet, out nuint kalan, out nint veri);
    [LibraryImport(X)] private static partial int XFree(nint p);
    [LibraryImport(X)] private static partial int XSendEvent(nint d, nint w, int yay, nint maske, byte* olay);
    [LibraryImport(X)] private static partial int XFlush(nint d);
    [LibraryImport(X)] private static partial int XNextEvent(nint d, byte* olay);
    [LibraryImport(X)] private static partial int XSelectInput(nint d, nint w, nint maske);
    [LibraryImport(X)] private static partial int XGrabKey(nint d, int tus, uint degistirici, nint w, int sahip, int fare, int klavye);
    [LibraryImport(X)] private static partial int XUngrabKey(nint d, int tus, uint degistirici, nint w);
    [LibraryImport(X, StringMarshalling = StringMarshalling.Utf8)] private static partial nint XStringToKeysym(string ad);
    [LibraryImport(X)] private static partial byte XKeysymToKeycode(nint d, nint sembol);
    [LibraryImport(X)] private static partial nint XCreateSimpleWindow(nint d, nint ust, int x, int y, uint w, uint h, uint kenar, nuint renk, nuint zemin);
    [LibraryImport("libXfixes.so.3")] private static partial int XFixesQueryExtension(nint d, out int olay, out int hata);
    [LibraryImport("libXfixes.so.3")] private static partial void XFixesSelectSelectionInput(nint d, nint w, nint secim, nint maske);

    [LibraryImport(X)] private static partial int XSync(nint d, int at);
    [LibraryImport(X)] private static partial nint XSetErrorHandler(delegate* unmanaged<nint, byte*, int> f);

    [LibraryImport(X)] private static partial int XQueryPointer(nint d, nint w, out nint kok, out nint alt, out int kokX, out int kokY, out int x, out int y, out uint maske);

    static int _hata;
    static nint _oncekiIsleyici;
    /// <summary>Alınamayan tuşun hatası sayılır; öbür hatalar Avalonia'nın işleyicisine gider.</summary>
    [UnmanagedCallersOnly]
    static int HataGeldi(nint d, byte* e)
    {
        if (e[33] == 33 /* XGrabKey */) { Interlocked.Increment(ref _hata); return 0; }
        return _oncekiIsleyici != 0 ? ((delegate* unmanaged<nint, byte*, int>)_oncekiIsleyici)(d, e) : 0;
    }

    const int TusBasildi = 2, OzellikDegisti = 28, IstemciIletisi = 33, OlayBoyu = 192;
    const nint OzellikMaskesi = 1 << 22;

    readonly object _kilit = new();
    nint _d, _kok, _kopru;
    /// <summary>Tuş ve basılınca yapılacak iş. Liste değişince olay iş parçacığı yeniden bağlar.</summary>
    volatile IReadOnlyList<(string Tus, string Is)> _kisayollar = [];
    volatile IReadOnlyList<string> _alinamayan = [];

    public static bool Wayland => Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") == "wayland" || Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 };
    public bool Var => _d != 0;

    /// <summary>Başka bir uygulamanın ya da masaüstünün kullandığı tuşlar.</summary>
    public IReadOnlyList<string> Alinamayan => _alinamayan;

    public event Action? PanoDegisti, PencereDegisti, KisayollarBaglandi;
    public event Action<string>? KisayolBasildi;

    public void Basla(IReadOnlyList<(string, string)> kisayollar)
    {
        _kisayollar = kisayollar;
        try { _d = XOpenDisplay(0); }
        catch (DllNotFoundException) { return; }
        if (_d == 0) return;
        _kok = XDefaultRootWindow(_d);
        new Thread(Dongu) { IsBackground = true, Name = "x11" }.Start();
    }

    /// <summary>Olaylar kendi bağlantısında beklenir; sorgular bu bağlantıyı hiç kullanmaz.</summary>
    void Dongu()
    {
        var d = XOpenDisplay(0);
        if (d == 0) return;
        nint Atom(string ad) => XInternAtom(d, ad, 0);
        var (etkin, durum, liste, pano, yenile) = (Atom("_NET_ACTIVE_WINDOW"), Atom("_NET_WM_STATE"), Atom("_NET_CLIENT_LIST"), Atom("CLIPBOARD"), Atom("KADA_KISAYOL"));
        XSelectInput(d, _kok, OzellikMaskesi);
        _kopru = XCreateSimpleWindow(d, _kok, -10, -10, 1, 1, 0, 0, 0);
        var secimOlayi = -1;
        try { if (XFixesQueryExtension(d, out var taban, out _) != 0) { XFixesSelectSelectionInput(d, _kok, pano, 1); secimOlayi = taban; } }
        catch (DllNotFoundException) { Gunluk.Yaz("libXfixes yok, pano geçmişi çalışmaz"); }
        _oncekiIsleyici = XSetErrorHandler(&HataGeldi);
        var tuslar = Bagla(d, []);
        nint izlenen = 0;
        void Izle()
        {
            // Oyunlar çoğu zaman pencereyi açtıktan sonra tam ekrana geçer; etkin pencerenin durumu da izlenir.
            var w = Pencere(d, _kok, etkin);
            if (w == izlenen) return;
            izlenen = w;
            if (w != 0) XSelectInput(d, w, OzellikMaskesi);
        }
        Izle(); XFlush(d);
        var o = stackalloc byte[OlayBoyu];
        while (true)
        {
            XNextEvent(d, o);
            var tur = *(int*)o;
            if (tur == TusBasildi)
            {
                var (kod, degistirici) = (*(uint*)(o + 84), *(uint*)(o + 80) & 0x6D);
                foreach (var t in tuslar) if (t.Kod == kod && t.Degistirici == degistirici) KisayolBasildi?.Invoke(t.Is);
            }
            else if (tur == OzellikDegisti)
            {
                var a = *(nint*)(o + 40);
                if (a == etkin) Izle();
                if (a == etkin || a == durum || a == liste) PencereDegisti?.Invoke();
            }
            else if (tur == IstemciIletisi && *(nint*)(o + 40) == yenile) tuslar = Bagla(d, tuslar);
            else if (tur == secimOlayi) PanoDegisti?.Invoke();
            XFlush(d);
        }
    }

    List<(int Kod, uint Degistirici, string Is)> Bagla(nint d, List<(int Kod, uint Degistirici, string Is)> eski)
    {
        // Caps Lock ve Num Lock açıkken de çalışsın diye her tuş dört kez alınır.
        uint[] kilitler = [0, 2, 16, 18];
        foreach (var t in eski) foreach (var k in kilitler) XUngrabKey(d, t.Kod, t.Degistirici | k, _kok);
        var (yeni, alinamayan) = (new List<(int, uint, string)>(), new List<string>());
        foreach (var (yazi, is_) in _kisayollar)
        {
            if (Kisayol.Coz(yazi) is not { } c || XKeysymToKeycode(d, XStringToKeysym(c.X11Tus)) is not (> 0 and var kod)) continue;
            var once = Volatile.Read(ref _hata);
            foreach (var k in kilitler) XGrabKey(d, kod, c.X11Mod | k, _kok, 0, 1, 1);
            XSync(d, 0); // Tuş başkasındaysa hata bu çağrının içinde gelir.
            if (Volatile.Read(ref _hata) != once) alinamayan.Add(yazi);
            yeni.Add((kod, c.X11Mod, is_));
        }
        _alinamayan = alinamayan;
        KisayollarBaglandi?.Invoke();
        return yeni;
    }

    public void KisayolDegistir(IReadOnlyList<(string, string)> kisayollar)
    {
        if (kisayollar.SequenceEqual(_kisayollar)) return;
        _kisayollar = kisayollar;
        if (_kopru == 0) return;
        lock (_kilit) Gonder(_kopru, _kopru, "KADA_KISAYOL", 0, 0, 0);
    }

    void Gonder(nint hedef, nint pencere, string ileti, nint maske, nint l0, nint l1)
    {
        var o = stackalloc byte[OlayBoyu];
        new Span<byte>(o, OlayBoyu).Clear();
        *(int*)o = IstemciIletisi;
        *(nint*)(o + 32) = pencere;
        *(nint*)(o + 40) = XInternAtom(_d, ileti, 0);
        *(int*)(o + 48) = 32;
        ((nint*)(o + 56))[0] = l0; ((nint*)(o + 56))[1] = l1;
        XSendEvent(_d, hedef, 0, maske, o);
        XFlush(_d);
    }

    static nint[] Sayilar(nint d, nint w, nint ozellik, int enCok = 1024)
    {
        if (XGetWindowProperty(d, w, ozellik, 0, enCok, 0, 0, out _, out var bicim, out var n, out _, out var p) != 0 || p == 0) return [];
        // 32 bitlik değerler bellekte "long" olarak durur.
        var s = bicim == 32 ? new ReadOnlySpan<nint>((void*)p, (int)n).ToArray() : [];
        XFree(p);
        return s;
    }

    static nint Pencere(nint d, nint w, nint ozellik) => Sayilar(d, w, ozellik, 1) is [var x, ..] ? x : 0;

    byte[] Baytlar(nint w, string ad)
    {
        if (XGetWindowProperty(_d, w, XInternAtom(_d, ad, 0), 0, 4096, 0, 0, out _, out var bicim, out var n, out _, out var p) != 0 || p == 0) return [];
        var b = bicim == 8 ? new ReadOnlySpan<byte>((void*)p, (int)n).ToArray() : [];
        XFree(p);
        return b;
    }

    nint Atom(string ad) => XInternAtom(_d, ad, 0);
    string Sinif(nint w) => Encoding.UTF8.GetString(Baytlar(w, "WM_CLASS")).TrimEnd('\0').Split('\0')[^1];

    public string? EtkinSinif()
    {
        if (!Var) return null;
        lock (_kilit) return Pencere(_d, _kok, Atom("_NET_ACTIVE_WINDOW")) is not 0 and var w && Sinif(w) is { Length: > 0 } s ? s : null;
    }

    /// <summary>İmlecin ekrandaki yeri; Wayland gerçek yeri vermediği için orada null.</summary>
    public (int X, int Y)? Imlec()
    {
        if (!Var || Wayland) return null;
        lock (_kilit) return XQueryPointer(_d, _kok, out _, out _, out var x, out var y, out _, out _, out _) != 0 ? (x, y) : null;
    }

    public bool TamEkran()
    {
        if (!Var) return false;
        lock (_kilit)
        {
            var w = Pencere(_d, _kok, Atom("_NET_ACTIVE_WINDOW"));
            return w != 0 && Sayilar(_d, w, Atom("_NET_WM_STATE")).Contains(Atom("_NET_WM_STATE_FULLSCREEN"));
        }
    }

    public List<AcikPencere> Pencereler()
    {
        if (!Var) return [];
        lock (_kilit)
        {
            var liste = new List<AcikPencere>();
            var (etkin, tur, normal, durum, gizle, no, simge) = (Pencere(_d, _kok, Atom("_NET_ACTIVE_WINDOW")), Atom("_NET_WM_WINDOW_TYPE"), new[] { Atom("_NET_WM_WINDOW_TYPE_NORMAL"), Atom("_NET_WM_WINDOW_TYPE_DIALOG") }, Atom("_NET_WM_STATE"), Atom("_NET_WM_STATE_SKIP_TASKBAR"), Atom("_NET_WM_PID"), Atom("_NET_WM_ICON"));
            foreach (var w in Sayilar(_d, _kok, Atom("_NET_CLIENT_LIST")))
            {
                var t = Sayilar(_d, w, tur, 8);
                if (t.Length > 0 && !t.Any(normal.Contains) || Sayilar(_d, w, durum, 32).Contains(gizle)) continue;
                var surec = (int)Pencere(_d, w, no);
                if (surec == Environment.ProcessId) continue;
                var ad = Baytlar(w, "_NET_WM_NAME") is { Length: > 0 } b ? b : Baytlar(w, "WM_NAME");
                liste.Add(new(w, Encoding.UTF8.GetString(ad), Sinif(w), surec, w == etkin, SimgeSec(Sayilar(_d, w, simge, 1 << 18))));
            }
            return liste;
        }
    }

    /// <summary>_NET_WM_ICON birkaç boyutu art arda taşır (en, boy, pikseller); 48'e en yakın olan alınır. İlk iki değer en ve boydur.</summary>
    public static uint[]? SimgeSec(nint[] v)
    {
        (int Bas, int En, int Boy)? iyi = null;
        for (var i = 0; i + 2 < v.Length;)
        {
            var (en, boy) = (v[i], v[i + 1]);
            if (en is <= 0 or > 1024 || boy is <= 0 or > 1024 || i + 2 + en * boy > v.Length) break;
            if (iyi is null || Math.Abs((int)en - 48) < Math.Abs(iyi.Value.En - 48)) iyi = (i, (int)en, (int)boy);
            i += 2 + (int)(en * boy);
        }
        return iyi is { } s ? [.. v.AsSpan(s.Bas, 2 + s.En * s.Boy).ToArray().Select(x => (uint)x)] : null;
    }

    const nint YonetimMaskesi = (1 << 19) | (1 << 20);
    public void OneGetir(nint w) { if (Var) lock (_kilit) Gonder(_kok, w, "_NET_ACTIVE_WINDOW", YonetimMaskesi, 2, 0); }
    public void Kapat(nint w) { if (Var) lock (_kilit) Gonder(_kok, w, "_NET_CLOSE_WINDOW", YonetimMaskesi, 0, 2); }
}
