using System.Buffers.Binary;

namespace Kada.Core;

public enum GucModu { Performans = 0, Oyun = 1, Ofis = 2 }

public readonly record struct Sicaklik(int IslemciDerece, int EkranDerece, int IslemciFan, int EkranFan);

/// <summary>
/// Excalibur dizüstülerin ACPI-WMI posta kutusundaki 32 baytlık paketler.
/// Kaynak: nextcalibur-control-center (docs/PROTOCOL.md) ve excalibur-power-cli projelerinin gözlemleri.
/// </summary>
public static class ExcaliburPaketi
{
    public const int Boy = 32;
    const ushort Oku = 0xFA00, Yaz = 0xFB00, Isi = 0x0200, Bios = 0x0201, Mod = 0x0300, Isik = 0x0100;
    /// <summary>Üreticinin yazılımı mod komutunu bu sürümden eski BIOS'lara göndermez.</summary>
    const int EnDusukBios = 262, EnYuksekBios = 0x0FFF;

    public static byte[] BiosOku() => Kur(Oku, Bios, 0);
    public static byte[] ModOku() => Kur(Oku, Mod, 0);
    public static byte[] IsiOku() => Kur(Oku, Isi, 0);
    public static byte[] ModYaz(GucModu m) =>
        Enum.IsDefined(m) ? Kur(Yaz, Mod, (uint)m) : throw new ArgumentOutOfRangeException(nameof(m));

    /// <summary>
    /// Donanımın kendi parlaklığı üç kademelidir. Rengi belli efektlerde en yüksekte tutulur ve ara değerler rengin
    /// kendisi kısılarak elde edilir; rengi klavyenin seçtiği efektlerde yalnızca kademe değişir.
    /// </summary>
    public static byte[] IsikYaz(IsikBolgesi bolge, IsikEtkisi etki, byte k, byte y, byte m, double parlaklik)
    {
        if (!Enum.IsDefined(bolge)) throw new ArgumentOutOfRangeException(nameof(bolge));
        if (!Enum.IsDefined(etki)) throw new ArgumentOutOfRangeException(nameof(etki));
        var p = double.IsFinite(parlaklik) ? Math.Clamp(parlaklik, 0, 1) : 1;
        var kendiRengi = etki is IsikEtkisi.Dongu or IsikEtkisi.Dinamik;
        uint kademe = kendiRengi && p <= 0.5 ? 1u : 2u;
        uint Kis(byte v) => (uint)Math.Round(kendiRengi ? v : v * p);
        var renk = Kis(k) << 16 | Kis(y) << 8 | Kis(m);
        var paket = Kur(Yaz, Isik, (uint)bolge);
        BinaryPrimitives.WriteUInt32LittleEndian(paket.AsSpan(8), p < 0.02 || renk == 0 ? 0 : (uint)etki << 28 | kademe << 24 | renk);
        return paket;
    }

    /// <summary>BIOS yanıtındaki model numarası.</summary>
    public static uint ModelNo(byte[] y) => y.Length == Boy ? Alan(y, 0) : 0;

    public static bool BiosUygun(byte[] y) => y.Length == Boy && BinaryPrimitives.ReadUInt16LittleEndian(y) is >= EnDusukBios and <= EnYuksekBios;

    public static GucModu? ModCoz(byte[] y)
    {
        // Yanıt başka bir okumaya aitse (üreticinin yazılımı da aynı kutuyu kullanır) sayılmaz.
        if (y.Length != Boy || BinaryPrimitives.ReadUInt16LittleEndian(y.AsSpan(2)) != Mod) return null;
        var m = Alan(y, 0);
        return m <= 2 ? (GucModu)m : null;
    }

    public static Sicaklik? IsiCoz(byte[] y)
    {
        if (y.Length != Boy) return null;
        var s = new Sicaklik((int)(Alan(y, 0) & 0xFF), (int)(Alan(y, 1) & 0xFF), (int)(Alan(y, 2) & 0xFFFF), (int)(Alan(y, 3) & 0xFFFF));
        // Yarım yazılmış ya da ısıya ait olmayan yanıtları ele.
        return s.IslemciDerece is > 10 and < 120 && s.EkranDerece < 120 && s.IslemciFan < 10000 && s.EkranFan < 10000 ? s : null;
    }

    /// <summary>Üreticinin yazılımına "mod değişti" diyen pencere iletisinin değeri; ekranı buna göre yenilenir.</summary>
    public static int IletiDegeri(GucModu m) => m switch { GucModu.Ofis => 4401, GucModu.Oyun => 4402, _ => 4403 };

    static uint Alan(byte[] y, int i) => BinaryPrimitives.ReadUInt32LittleEndian(y.AsSpan(4 + i * 4));

    static byte[] Kur(ushort a0, ushort a1, uint a2)
    {
        var p = new byte[Boy];
        BinaryPrimitives.WriteUInt16LittleEndian(p, a0);
        BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(2), a1);
        BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(4), a2);
        return p;
    }
}
