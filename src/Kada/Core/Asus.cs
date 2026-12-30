using System.Buffers.Binary;

namespace Kada.Core;

/// <summary>
/// ASUS dizüstülerin fan modu ve klavye ışığı. Numaralar Linux çekirdeğinin asus-wmi sürücüsündeki adlarla aynıdır.
/// Her özellik önce sorulur; bilgisayar "var" demedikçe hiçbir şey yazılmaz.
/// </summary>
public static class AsusPaketi
{
    public const uint FanModu = 0x00120075, KlavyeIsigi = 0x00050021;
    const uint Sor = 0x53545344, Yaz = 0x53564544, Var = 0x00010000;
    public const int EnParlak = 3;

    public static byte[] Oku(uint ozellik) => Kur(Sor, ozellik, 0);
    public static byte[] ModYaz(GucModu m) => Kur(Yaz, FanModu, m switch { GucModu.Performans => 1u, GucModu.Oyun => 0u, GucModu.Ofis => 2u, _ => throw new ArgumentOutOfRangeException(nameof(m)) });
    public static byte[] IsikYaz(int kademe) => kademe is >= 0 and <= EnParlak ? Kur(Yaz, KlavyeIsigi, 0x80u | (uint)kademe) : throw new ArgumentOutOfRangeException(nameof(kademe));

    /// <summary>Özelliğin değeri; bilgisayarda yoksa null.</summary>
    public static uint? Deger(byte[] yanit) => yanit.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(yanit) is var v && (v & 0xFFFF0000) == Var ? v & 0xFFFF : null;
    public static bool Yazildi(byte[] yanit) => yanit.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(yanit) == 1;
    public static int Kademe(uint deger) => (deger & 0x80) != 0 ? (int)(deger & 3) : 0;

    static byte[] Kur(uint yontem, uint ozellik, uint deger)
    {
        var p = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(p, yontem);
        BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(4), 8);
        BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(8), ozellik);
        BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(12), deger);
        return p;
    }
}
