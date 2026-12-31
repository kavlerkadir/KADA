using System.ComponentModel;
using System.Management;
using System.Runtime.InteropServices;
using Kada.Core;
using Microsoft.Win32.SafeHandles;

namespace Kada.Services;

/// <summary>
/// Bir üreticinin fan modu ve klavye ışığı. Önce okuyarak tanınır; bilgisayar beklenen yanıtı vermezse hiçbir şey yazılmaz.
/// Yazılan değer, okunabiliyorsa geri okunup denetlenir.
/// </summary>
abstract class Marka
{
    public abstract string Ad { get; }
    public bool Mod { get; protected set; }
    public int EnParlak { get; protected set; }
    public bool Renkli { get; protected set; }
    protected abstract void Tani();
    public virtual GucModu? ModOku() => null;
    public virtual bool ModYaz(GucModu m) => false;
    public virtual int? IsikOku() => null;
    public virtual bool IsikYaz(int kademe, Renk r) => false;

    public static bool Hata(Exception e) => e is ManagementException or COMException or UnauthorizedAccessException or InvalidOperationException or Win32Exception or FormatException or OverflowException or InvalidCastException;

    /// <summary>Bu bilgisayarda fan modu ya da ışığı yönetilebilen üretici arayüzü.</summary>
    public static Marka? Bul()
    {
        foreach (var m in MarkaTanimi.Adaylar().Select(t => (Marka)(t.Tur switch { MarkaTuru.Lenovo => new Lenovo(), MarkaTuru.Hp => new Hp(), MarkaTuru.Acer => new Acer(), MarkaTuru.Dell => new Dell(), MarkaTuru.Msi => new Msi(), MarkaTuru.Uniwill => new Uniwill(), _ => new Clevo() })))
        {
            try { m.Tani(); }
            catch (Exception e) when (Hata(e)) { Gunluk.Yaz($"{m.Ad} tanıma", e); }
            Gunluk.Yaz($"{m.Ad}: mod={m.Mod}, ışık={m.EnParlak}, renkli={m.Renkli}");
            if (m.Mod || m.EnParlak > 0) return m;
        }
        return null;
    }
}

sealed class Lenovo : Marka
{
    public override string Ad => "Lenovo";
    Wmi? _oyun;
    uint _yetenek;

    static HidAygit? Klavye() => HidAygit.Bul(0x048D, d => (d.Urun & 0xFF00) == 0xC900 && d.OzellikBoyu == LenovoPaketi.RenkliBoy);

    protected override void Tani()
    {
        _oyun = Wmi.Ac("LENOVO_GAMEZONE_DATA");
        try { Mod = _oyun is not null && _oyun.Sayi("IsSupportSmartFan") > 0 && ModOku() is not null; }
        catch (Exception e) when (Hata(e)) { Gunluk.Yaz("Lenovo modu", e); }
        using (var k = Klavye()) if (k is not null) { (EnParlak, Renkli) = (LenovoPaketi.RenkliEnParlak, true); return; }
        _yetenek = Surucu(LenovoPaketi.BeyazYetenek) ?? 0;
        EnParlak = LenovoPaketi.BeyazEnParlak(_yetenek);
    }

    public override GucModu? ModOku() => LenovoPaketi.ModCoz((int)_oyun!.Sayi("GetSmartFanMode"));
    public override bool ModYaz(GucModu m) { _oyun!.Sayi("SetSmartFanMode", (ulong)LenovoPaketi.Mod(m)); Thread.Sleep(150); return ModOku() == m; }

    public override int? IsikOku() => !Renkli && Surucu(LenovoPaketi.BeyazOku(_yetenek)) is { } v ? LenovoPaketi.BeyazKademe(v) : null;
    public override bool IsikYaz(int kademe, Renk r)
    {
        if (!Renkli) return Surucu(LenovoPaketi.BeyazYaz(_yetenek, kademe)) is not null && IsikOku() == kademe;
        try { _oyun?.Sayi("SetLightControlOwner", 1); } catch (Exception e) when (Hata(e)) { Gunluk.Yaz("Lenovo ışık sahipliği", e); }
        using var k = Klavye();
        if (k is null) return false;
        k.OzellikYaz(LenovoPaketi.RenkliYaz(kademe, r));
        return true;
    }

    /// <summary>Lenovo'nun kendi kurduğu güç sürücüsü; KADA sürücü kurmaz.</summary>
    static uint? Surucu(uint giris)
    {
        using var h = CreateFileW(@"\\.\EnergyDrv", 0xC0000000, 3, 0, 3, 0x80, 0);
        return !h.IsInvalid && DeviceIoControl(h, 0x83102144, ref giris, 4, out var cikis, 4, out _, 0) ? cikis : null;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string ad, uint erisim, uint paylasim, IntPtr guvenlik, uint ac, uint nitelik, IntPtr sablon);
    [DllImport("kernel32", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint kod, ref uint giris, int girisBoy, out uint cikis, int cikisBoy, out int donen, IntPtr es);
}

sealed class Hp : Marka
{
    public override string Ad => "HP";
    int _surum = -1;

    protected override void Tani()
    {
        var (kod, v) = Wmi.Hp(HpPaketi.Genel, 0x28, [0, 0, 0, 0], 128);
        if (kod == 0 && v.Length > 3) _surum = v[3];
        Mod = HpPaketi.Mod(Bilgisayar.Kart, _surum, GucModu.Oyun) is not null;
        var (k2, var) = Wmi.Hp(HpPaketi.Klavye, 1, [0, 0, 0, 0], 4);
        if (k2 != 0 || var.Length == 0 || (var[0] & 1) == 0 || IsikOku() is null) return;
        EnParlak = 1;
        var (k3, tur) = Wmi.Hp(HpPaketi.Genel, 0x2B, [0, 0, 0, 0], 4);
        Renkli = (k3 != 0 || tur.Length == 0 || tur[0] != 3) && Tablo() is { } t && HpPaketi.RenkTablosu(t, Renk.Beyaz) is not null;
    }

    static byte[]? Tablo() => Wmi.Hp(HpPaketi.Klavye, 2, [0, 0, 0, 0], 128) is (0, var t) ? t : null;

    // Modu geri okumak denetleyici belleğine doğrudan erişim ister; BIOS'un "tamam" yanıtına bakılır.
    public override bool ModYaz(GucModu m) => HpPaketi.Mod(Bilgisayar.Kart, _surum, m) is { } d && Wmi.Hp(HpPaketi.Genel, 0x1A, HpPaketi.ModVerisi(d), 0).Kod == 0;

    public override int? IsikOku() => Wmi.Hp(HpPaketi.Klavye, 4, [0, 0, 0, 0], 4) is (0, [var b, ..]) ? b >> 7 : null;
    public override bool IsikYaz(int kademe, Renk r)
    {
        if (kademe > 0 && Renkli && Tablo() is { } t && HpPaketi.RenkTablosu(t, r) is { } yeni && Wmi.Hp(HpPaketi.Klavye, 3, yeni, 0).Kod != 0) return false;
        return Wmi.Hp(HpPaketi.Klavye, 5, HpPaketi.IsikVerisi(kademe > 0), 0).Kod == 0 && IsikOku() == kademe;
    }
}

sealed class Acer : Marka
{
    public override string Ad => "Acer";
    Wmi _w = null!;
    byte _modlar;

    protected override void Tani()
    {
        if (Wmi.Ac("AcerGamingFunction") is not { } w) return;
        _w = w;
        if (w.Var(22) && w.Var(23) && AcerPaketi.Deger(w.Sayi(23, AcerPaketi.DesteklenenModlar)) is { } d)
        {
            _modlar = d;
            Mod = Enum.GetValues<GucModu>().All(m => AcerPaketi.Mod(d, m) is not null) && ModOku() is not null;
        }
        if (w.Var(6) && w.Var(20) && w.Var(21) && IsikOku() is not null) (EnParlak, Renkli) = (AcerPaketi.IsikKademesi, true);
    }

    public override GucModu? ModOku() => AcerPaketi.Deger(_w.Sayi(23, AcerPaketi.ModAyari)) is { } b ? AcerPaketi.ModCoz(b) : null;
    public override bool ModYaz(GucModu m) => AcerPaketi.Mod(_modlar, m) is { } p && (_w.Sayi(22, AcerPaketi.ModYaz(p)) & 0xFF) == 0 && ModOku() == m;

    public override int? IsikOku()
    {
        // Yanıt 15 baytlık ayardır; bazı modellerde başına durum baytı eklenir.
        var y = _w.Bayt(21, [1, 0, 0, 0, 0, 0, 0, 0]);
        var p = y.Length == 15 ? y[2] : y.Length > 15 && y[0] == 0 ? y[3] : 255;
        return p <= 100 ? (int)Math.Round(p * AcerPaketi.IsikKademesi / 100.0) : null;
    }
    public override bool IsikYaz(int kademe, Renk r)
    {
        _w.Bayt(20, AcerPaketi.Isik(kademe));
        if (kademe > 0) foreach (var b in AcerPaketi.Bolgeler(r)) _w.Sayi(6, b);
        return IsikOku() == kademe;
    }
}

sealed class Dell : Marka
{
    public override string Ad => "Dell";
    Wmi _w = null!;
    readonly List<byte> _profiller = [];

    protected override void Tani()
    {
        if (Wmi.Ac("AWCCWmiMethodFunction") is not { } w || !w.Var(DellPaketi.Bilgi) || !w.Var(DellPaketi.Denetim)) return;
        _w = w;
        var tanim = (uint)w.Sayi(DellPaketi.Bilgi, DellPaketi.Tanim);
        if (!DellPaketi.Gecerli(tanim)) return;
        var (ilk, adet) = DellPaketi.Profiller(tanim);
        for (var i = 0; i < adet; i++)
        {
            var k = (uint)w.Sayi(DellPaketi.Bilgi, DellPaketi.Kimlik(ilk + i));
            if (!DellPaketi.Gecerli(k)) break;
            _profiller.Add((byte)k);
        }
        Mod = DellPaketi.Mod(_profiller, GucModu.Performans) is not null && DellPaketi.Mod(_profiller, GucModu.Oyun) is not null && DellPaketi.Mod(_profiller, GucModu.Ofis) is not null;
    }

    public override GucModu? ModOku() => (uint)_w.Sayi(DellPaketi.Bilgi, DellPaketi.Simdiki) is var v && DellPaketi.Gecerli(v) ? DellPaketi.ModCoz((byte)v) : null;
    public override bool ModYaz(GucModu m) => DellPaketi.Mod(_profiller, m) is { } p && DellPaketi.Gecerli((uint)_w.Sayi(DellPaketi.Denetim, DellPaketi.ModYaz(p))) && ModOku() == m;
}

sealed class Msi : Marka
{
    public override string Ad => "MSI";
    Wmi _w = null!;
    (byte Mod, byte Isik, byte Yuksek) _a;

    protected override void Tani()
    {
        if (Wmi.Ac("MSI_ACPI") is not { } w || !w.Var(3) || !w.Var(0x1B) || !w.Var(0x1C)) return;
        _w = w;
        var s = w.Bayt(3, new byte[32]);
        if (s.Length < 14 || s[0] == 0) return;
        var surum = System.Text.Encoding.ASCII.GetString(s, 2, 12);
        Gunluk.Yaz($"MSI denetleyicisi: {(surum.All(c => char.IsAsciiLetterOrDigit(c) || c == '.') ? surum : "okunamadı")}");
        if (MsiPaketi.Bul(surum) is not { } a) return;
        _a = a;
        Mod = ModOku() is not null;
        if (a.Isik != 0 && IsikOku() is not null) EnParlak = MsiPaketi.EnParlak;
    }

    byte? Oku(byte adres) { var p = new byte[32]; p[0] = adres; return _w.Bayt(0x1B, p) is [not 0, var d, ..] ? d : null; }
    void Yaz(byte adres, byte deger) { var p = new byte[32]; (p[0], p[1]) = (adres, deger); _w.Bayt(0x1C, p); Thread.Sleep(50); }

    public override GucModu? ModOku() => Oku(_a.Mod) is { } b ? MsiPaketi.ModCoz(b) : null;
    public override bool ModYaz(GucModu m) { Yaz(_a.Mod, MsiPaketi.Mod(m, _a.Yuksek)); return ModOku() == m; }
    public override int? IsikOku() => Oku(_a.Isik) is { } b ? MsiPaketi.Kademe(b) : null;
    public override bool IsikYaz(int kademe, Renk r) { Yaz(_a.Isik, (byte)(0x80 + kademe)); return IsikOku() == kademe; }
}

sealed class Uniwill : Marka
{
    public override string Ad => "Uniwill";
    Wmi _w = null!;

    protected override void Tani()
    {
        // Bu sınıfı başka gövdeler de kullanabilir; bilinen bir gövde numarası okunmadan yazılmaz.
        if (Wmi.Ac("AcpiTest_MULong") is not { } w || !w.Var(4)) return;
        _w = w;
        if (Oku(UniwillPaketi.Govde) is not { } govde || Oku(UniwillPaketi.Ozellik) is not { } ozellik) return;
        Gunluk.Yaz($"Uniwill gövdesi: {govde:X2}, özellik {ozellik:X2}");
        (EnParlak, Renkli) = UniwillPaketi.IsikTuru(govde, ozellik);
        Mod = govde is >= 1 and <= 0x18 && UniwillPaketi.ModVar(Bilgisayar.Kart) && ModOku() is not null;
    }

    byte? Oku(ushort adres) { Thread.Sleep(8); return UniwillPaketi.Deger((uint)_w.Sayi(4, UniwillPaketi.Oku(adres))); }
    bool Yaz(ushort adres, byte deger) { Thread.Sleep(8); return UniwillPaketi.Deger((uint)_w.Sayi(4, UniwillPaketi.Yaz(adres, deger))) is not null; }

    public override GucModu? ModOku() => Oku(UniwillPaketi.Mod) is { } b ? UniwillPaketi.ModCoz(b) : null;
    public override bool ModYaz(GucModu m) => Oku(UniwillPaketi.Mod) is { } b && Yaz(UniwillPaketi.Mod, UniwillPaketi.ModBaytlari(b, m)) && ModOku() == m;

    public override int? IsikOku() => Oku(UniwillPaketi.Isik) is { } b ? Math.Min(UniwillPaketi.IsikKademesi(b), EnParlak) : null;
    public override bool IsikYaz(int kademe, Renk r)
    {
        if (Renkli && kademe > 0)
        {
            var renk = UniwillPaketi.RenkBaytlari(r);
            for (var i = 0; i < 3; i++) if (!Yaz((ushort)(UniwillPaketi.Renk + i), renk[i])) return false;
            if (Oku(UniwillPaketi.RenkIste) is not { } iste || !Yaz(UniwillPaketi.RenkIste, (byte)(iste | 0x20))) return false;
        }
        return Oku(UniwillPaketi.Isik) is { } b && Yaz(UniwillPaketi.Isik, UniwillPaketi.IsikBayti(b, kademe)) && IsikOku() == kademe;
    }
}

sealed class Clevo : Marka
{
    public override string Ad => "Clevo";
    Wmi _w = null!;

    protected override void Tani()
    {
        if (Wmi.Ac("CLEVO_GET") is not { } w || !w.Var(ClevoPaketi.Ozellik)) return;
        _w = w;
        var (beyaz, renkli) = ClevoPaketi.Tur((uint)w.Sayi(ClevoPaketi.Ozellik, 0));
        if (renkli && w.Var(ClevoPaketi.RenkliYaz)) (EnParlak, Renkli) = (ClevoPaketi.RenkliEnParlak, true);
        else if (beyaz && w.Var(ClevoPaketi.BeyazYaz) && w.Var(ClevoPaketi.BeyazOku)) EnParlak = ClevoPaketi.BeyazEnParlak;
    }

    public override int? IsikOku() => Renkli ? null : (int)Math.Min(_w.Sayi(ClevoPaketi.BeyazOku, 0) & 0xFF, (ulong)EnParlak);
    public override bool IsikYaz(int kademe, Renk r)
    {
        if (!Renkli) { _w.Sayi(ClevoPaketi.BeyazYaz, (ulong)kademe); return IsikOku() == kademe; }
        if (kademe > 0) foreach (var p in ClevoPaketi.Renkler(r)) _w.Sayi(ClevoPaketi.RenkliYaz, p);
        _w.Sayi(ClevoPaketi.RenkliYaz, ClevoPaketi.Parlaklik(kademe));
        return true;
    }
}
