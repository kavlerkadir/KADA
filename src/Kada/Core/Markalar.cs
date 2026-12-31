namespace Kada.Core;

public readonly record struct Renk(byte K, byte Y, byte M)
{
    public static readonly Renk Beyaz = new(255, 255, 255);
    public static Renk? Coz(string? s) => s is { Length: 6 } && s.All(char.IsAsciiHexDigit) ? new(Convert.ToByte(s[..2], 16), Convert.ToByte(s[2..4], 16), Convert.ToByte(s[4..], 16)) : null;
    public override string ToString() => $"{K:X2}{Y:X2}{M:X2}";
    public Renk Kis(double p) => new((byte)Math.Round(K * p), (byte)Math.Round(Y * p), (byte)Math.Round(M * p));
}

/// <summary>
/// ITE 8291 klavye denetleyicisi: Tongfang/Uniwill gövdeli dizüstüler (Game Garaj Slayer, bazı Monster ve XMG modelleri).
/// Klavyenin kendi sabit renk efekti kullanılır; tuş yerleşimini bilmek gerekmez. Paketlerin ilk baytı Windows'un istediği boş rapor numarasıdır.
/// </summary>
public static class ItePaketi
{
    public const ushort Uretici = 0x048D;
    public static readonly ushort[] Urunler = [0x600B, 0x600A, 0x6004, 0xCE00];
    public const int EnParlak = 4, RenkSayisi = 7;
    static readonly byte[] Parlaklik = [0, 0x08, 0x16, 0x24, 0x32];

    public static byte[][] Yaz(int kademe, Renk renk)
    {
        if (kademe is < 0 or > EnParlak) throw new ArgumentOutOfRangeException(nameof(kademe));
        if (kademe == 0) return [Kur(0x08, 0x01)];
        return [.. Enumerable.Range(1, RenkSayisi).Select(i => Kur(0x14, 0, (byte)i, renk.K, renk.Y, renk.M)), Kur(0x08, 0x02, 0x01, 0x03, Parlaklik[kademe], 0x08)];
    }

    static byte[] Kur(params byte[] b) { var p = new byte[9]; b.CopyTo(p, 1); return p; }
}

/// <summary>Uniwill gövdelerin denetleyici belleği (EC). Okuma ve yazma tek bir 64 bitlik sayıyla yapılır.</summary>
public static class UniwillPaketi
{
    public const ushort Govde = 0x0740, Mod = 0x0751, Ozellik = 0x0766, RenkIste = 0x0767, Renk = 0x0769, Isik = 0x078C;
    public static ulong Oku(ushort adres) => adres | 0x0100UL << 32;
    public static ulong Yaz(ushort adres, byte deger) => adres | (ulong)deger << 16;
    public static byte? Deger(uint yanit) => yanit == 0xFEFEFEFE ? null : (byte)yanit;

    /// <summary>Klavye ışığının en yüksek kademesi; bu gövdede EC'den yönetilmiyorsa 0.</summary>
    public static (int EnParlak, bool Renkli) IsikTuru(byte govde, byte ozellik) =>
        govde is 0x09 or 0x0E or >= 0x12 and <= 0x18 ? (2, false) : govde is >= 1 and <= 0x18 && (ozellik & 0x04) != 0 ? (4, true) : (0, false);

    // 0x0751'in anlamı gövdeden gövdeye değişir; yalnızca bilinen anakartlarda yazılır.
    static readonly string[] ModKartlari = ["POLARIS1501A1650TI", "POLARIS1501A2060", "POLARIS1501I1650TI", "POLARIS1501I2060", "POLARIS1701A1650TI", "POLARIS1701A2060", "POLARIS1701I1650TI", "POLARIS1701I2060", "GXxMRXx", "GXxHRXx", "XxHP4NAx", "XxKK4NAx_XxSP4NAx", "XxAR4NAx", "XxGP4NAx"];
    public static bool ModVar(string kart) => ModKartlari.Contains(kart, StringComparer.Ordinal);
    public static byte ModBaytlari(byte eski, GucModu m) => (byte)(eski & ~0xB0 | m switch { GucModu.Performans => 0xA0, GucModu.Oyun => 0x00, _ => 0x10 });
    public static GucModu? ModCoz(byte b) => (b & 0xB0) switch { 0xA0 => GucModu.Performans, 0x00 => GucModu.Oyun, 0x10 => GucModu.Ofis, _ => null };

    public static byte IsikBayti(byte eski, int kademe) => (byte)(eski & 0x0F | kademe << 5 | 0x10);
    public static int IsikKademesi(byte b) => b >> 5;
    /// <summary>EC renkleri 0-50 arasında ister; üçü birden 0 olursa kendi varsayılanına döner.</summary>
    public static byte[] RenkBaytlari(Renk r) => r is { K: < 6, Y: < 6, M: < 6 } ? [1, 1, 1] : [(byte)(r.K * 50 / 255), (byte)(r.Y * 50 / 255), (byte)(r.M * 50 / 255)];
}

/// <summary>Clevo gövdeler (Monster, Game Garaj ve başka markaların bir kısmı).</summary>
public static class ClevoPaketi
{
    public const int Ozellik = 0x52, BeyazYaz = 0x27, BeyazOku = 0x3D, RenkliYaz = 0x67;
    public const int BeyazEnParlak = 2, RenkliEnParlak = 4;
    public static (bool Beyaz, bool Renkli) Tur(uint o) => o is 0 or 0xFFFFFFFF ? (false, false) : ((o & 0x40000000) != 0, (o & 0x00400000) != 0);
    public static uint Parlaklik(int kademe) => 0xF4000000 | (uint)(kademe * 255 / RenkliEnParlak);
    /// <summary>Üç bölge aynı renge boyanır.</summary>
    public static uint[] Renkler(Renk r) => [.. new[] { 0xF0000000, 0xF1000000, 0xF2000000 }.Select(b => b | (uint)r.M << 16 | (uint)r.K << 8 | r.Y)];
}

/// <summary>Lenovo Legion, LOQ ve IdeaPad Gaming'in dört bölgeli klavyesi.</summary>
public static class LenovoPaketi
{
    public const int RenkliBoy = 0x21, RenkliEnParlak = 2;
    public static byte[] RenkliYaz(int kademe, Renk r)
    {
        if (kademe is < 0 or > RenkliEnParlak) throw new ArgumentOutOfRangeException(nameof(kademe));
        var p = new byte[RenkliBoy];
        (p[0], p[1]) = (0xCC, 0x16);
        if (kademe == 0) return p;
        (p[2], p[3], p[4]) = (1, 1, (byte)kademe);
        for (var i = 0; i < 4; i++) (p[5 + i * 3], p[6 + i * 3], p[7 + i * 3]) = (r.K, r.Y, r.M);
        return p;
    }

    // Beyaz ışık: yetenek değerinin ilk biti geçerliliği, gerisi en yüksek kademeyi verir.
    public const uint BeyazYetenek = 1;
    public static int BeyazEnParlak(uint yetenek) => (yetenek & 1) != 0 && yetenek >> 1 is >= 1 and <= 4 and var k ? (int)k : 0;
    static uint Koruma(uint yetenek) => (yetenek & ~1u) << 3;
    public static uint BeyazOku(uint yetenek) => Koruma(yetenek) | 2;
    public static uint BeyazYaz(uint yetenek, int kademe) => kademe >= 0 && kademe <= BeyazEnParlak(yetenek) ? Koruma(yetenek) | (uint)kademe << 16 | 3 : throw new ArgumentOutOfRangeException(nameof(kademe));
    public static int BeyazKademe(uint v) => (int)(v & 0xF) >> 1;

    public static int Mod(GucModu m) => m switch { GucModu.Ofis => 1, GucModu.Oyun => 2, _ => 3 };
    public static GucModu? ModCoz(int v) => v switch { 1 => GucModu.Ofis, 2 => GucModu.Oyun, 3 => GucModu.Performans, _ => null };
}

/// <summary>HP OMEN ve Victus.</summary>
public static class HpPaketi
{
    public const uint Genel = 0x20008, Klavye = 0x20009;
    static readonly string[] Omen = Bol("84DA 84DB 84DC 8572 8573 8574 8575 8600 8601 8602 8603 8604 8605 8606 8607 860A 8746 8747 8748 8749 874A 8786 8787 8788 878A 878B 878C 87B5 886B 886C 88C8 88CB 88D1 88F4 88F5 88F6 88F7 88FD 88FE 88FF 8900 8901 8902 8912 8917 8918 8949 894A 89EB 8A18 8A43 8C58 8E41");
    static readonly string[] EskiOmen = Bol("8607 8746 8747 8748 8749 874A");
    static readonly string[] YeniOmen = Bol("88D2 8902 8A44 8A4D 8D24 8D26 8D3F 8E35 8E41 8F06 8F1C 8F21 8BAA 8BA9 8BAB 8BC2 8BCA 8BCD 8C76 8C77 8C78 8CC0 8BB3 8D40 8D41 8D42 8D87 8D88 8DD0 8DD6");
    static readonly string[] Victus = Bol("88EE 88F8 8A25 8A26 8A3D"), VictusS = Bol("8B2F 8BBE 8BD4 8BD5 8C30 8C99 8C9A 8C9C 8DE1");
    static string[] Bol(string s) => s.Split(' ');

    /// <summary>Modun değeri yalnızca tanınan anakartlarda bilinir; diğerlerinde null. <paramref name="surum"/> bilgisayarın tasarım bilgisindeki ısı politikası sürümüdür.</summary>
    public static byte? Mod(string kart, int surum, GucModu m)
    {
        if (Victus.Contains(kart)) return m switch { GucModu.Performans => 1, GucModu.Oyun => 0, _ => 3 };
        if (VictusS.Contains(kart)) return m == GucModu.Performans ? (byte)1 : (byte)0;
        if (EskiOmen.Contains(kart)) surum = 0;
        else if (YeniOmen.Contains(kart)) return m == GucModu.Performans ? (byte)0x31 : (byte)0x30;
        else if (!Omen.Contains(kart)) return null;
        return surum switch
        {
            0 => m switch { GucModu.Performans => 1, GucModu.Oyun => 0, _ => 2 },
            1 => m switch { GucModu.Performans => 0x31, GucModu.Oyun => 0x30, _ => 0x50 },
            _ => null
        };
    }

    public static byte[] ModVerisi(byte mod) => [0xFF, mod, 0, 0];
    public static byte[] IsikVerisi(bool acik) => [acik ? (byte)0xE4 : (byte)0x64, 0, 0, 0];
    /// <summary>Renk tablosunda dört bölge 25. bayttan başlar; gerisi olduğu gibi bırakılır.</summary>
    public static byte[]? RenkTablosu(byte[] eski, Renk r)
    {
        if (eski.Length < 128 || eski[0] > 3) return null;
        var t = eski[..128];
        for (var i = 0; i <= eski[0]; i++) (t[25 + i * 3], t[26 + i * 3], t[27 + i * 3]) = (r.K, r.Y, r.M);
        return t;
    }
}

/// <summary>Acer Nitro ve Predator.</summary>
public static class AcerPaketi
{
    public const int IsikKademesi = 4;
    public const uint DesteklenenModlar = 0x0A, ModAyari = 0x0B;
    /// <summary>İlk bayt durumdur, 0 olmalı; değer ikinci bayttadır.</summary>
    public static byte? Deger(ulong yanit) => (yanit & 0xFF) == 0 ? (byte)(yanit >> 8) : null;
    public static ulong ModYaz(byte mod) => ModAyari | (ulong)mod << 8;

    /// <summary>Bilgisayarın "destekliyorum" dediği profillerden uygunu.</summary>
    public static byte? Mod(byte desteklenen, GucModu m) => (m switch { GucModu.Ofis => new byte[] { 0, 6 }, GucModu.Oyun => [1], _ => [4, 5] }).Where(p => (desteklenen >> p & 1) != 0).Select(p => (byte?)p).FirstOrDefault();
    public static GucModu? ModCoz(byte b) => b switch { 0 or 6 => GucModu.Ofis, 1 => GucModu.Oyun, 4 or 5 => GucModu.Performans, _ => null };

    public static byte[] Isik(int kademe) { var p = new byte[16]; (p[2], p[8], p[9]) = ((byte)(kademe * 100 / IsikKademesi), 3, 1); return p; }
    public static ulong[] Bolgeler(Renk r) => [.. new ulong[] { 1, 2, 4, 8 }.Select(b => b | (ulong)r.K << 8 | (ulong)r.Y << 16 | (ulong)r.M << 24)];
}

/// <summary>Dell G serisi ve Alienware'in ısı profilleri. Bilgisayarın kendi listesinde olmayan profil yazılmaz.</summary>
public static class DellPaketi
{
    public const int Bilgi = 0x14, Denetim = 0x15, EnFazla = 16;
    public static uint Tanim => 0x02;
    public static uint Kimlik(int sira) => 0x03 | (uint)sira << 8;
    public static uint Simdiki => 0x0B;
    public static uint ModYaz(byte profil) => 0x01 | (uint)profil << 8;
    public static bool Gecerli(uint v) => v is not (0xFFFFFFFF or 0xFFFFFFFE);

    /// <summary>Profillerin listedeki yeri: fan, ısı ölçer ve bilinmeyenlerden sonra gelirler. Sayılar anlamsızsa boş.</summary>
    public static (int Ilk, int Adet) Profiller(uint tanim)
    {
        var s = BitConverter.GetBytes(tanim);
        return s.All(x => x <= EnFazla) ? (s[0] + s[1] + s[2], s[3]) : (0, 0);
    }

    public static byte? Mod(IReadOnlyCollection<byte> liste, GucModu m) => (m switch { GucModu.Ofis => new byte[] { 0xA3, 0x96, 0xA5, 0xA2 }, GucModu.Oyun => [0xA0, 0x97], _ => [0xA4, 0x99, 0xA1, 0x98] }).Where(liste.Contains).Select(p => (byte?)p).FirstOrDefault();
    public static GucModu? ModCoz(byte b) => b switch { 0xA3 or 0x96 or 0xA5 or 0xA2 => GucModu.Ofis, 0xA0 or 0x97 => GucModu.Oyun, 0xA4 or 0x99 or 0xA1 or 0x98 or 0xAB => GucModu.Performans, _ => null };
}

/// <summary>MSI dizüstüler. Adresler denetleyici yazılımının sürümüne göre değişir; listede olmayan sürümde hiçbir şey yazılmaz.</summary>
public static class MsiPaketi
{
    public const int EnParlak = 3;
    // mod adresi, ışık adresi (0: yok), en yüksek mod değeri, denetleyici sürümleri
    static readonly (byte Mod, byte Isik, byte Yuksek, string Surumler)[] Tablo =
    [
        (0xF2, 0xF3, 0xC4, "14C1EMS1.0 14C1EMS1.1 158KEMS1.1 158MEMS1.1 16JFEMS1.1 16R1EMS1.1 16R3EMS1.1 16R4EMS1.1 16R4EMS2.1 16R5EMS1.1 16S1EMS1.1 16S3EMS1.1 16U7EMS1.1 16U7EMS1.5 16W1EMS1.1 16W1EMS2.1 16W2EMS1.1 16WKEMS1.1 17E7EMS1.1 17E8EMS1.1 17F2EMS1.1 17F3EMS1.1 17F3EMS2.1 17F4EMS1.1 17F4EMS2.1 17F5EMS1.1 17F6EMS1.1 17FKEMS1.1"),
        (0xF2, 0, 0xC4, "1541EMS1.1 1542EMS1.1 158LEMS1.1 15CKEMS1.1 16Q2EMS1.1 16Q2EMS1.T 16Q3EMS1.1 16Q4EMS1.1 16V1EMS1.1 16V3EMS1.1 17E9EMS1.1 17G1EMS1.1 17G1EMS2.1 17G3EMS1.1 17G3EWS1.1 17H1EMS1.1 17K2EMS1.1 17LLEMS1.1"),
        (0xF2, 0xF3, 0xC0, "14D1EMS1.1 14DKEMS1.1 14DLEMS1.1 14JKEMS1.1 14JKEMS1.3 14JKEMS1.5 14JKEMS1.6 1551EMS1.1 155LEMS1.1 15HKEMS1.1 15HKEMS1.5 16V2EMS1.1"),
        (0xF2, 0, 0xC0, "16P5EMS1.1 1782EMS1.1 1799EMS1.1"),
        (0xD2, 0xD3, 0xC4, "13P3EMS1.1 13P3EMS1.5 13P5EMS1.1 13Q2EMS1.1 13Q3EMS1.1 14C4EMS1.1 14C6EMS1.1 14D2EMS1.1 14D3EMS1.1 14F1EMS1.1 14F1EMS1.2 14J1IMS1.1 14J1IMS1.2 14L1EMS1.3 14N1EMS1.1 14N1EMS1.3 14N2EMS1.1 14P1IMS1.1 14P1IWS1.1 14Q2EMS1.3 14QKIMS1.1 14T2EMS1.1 1552EMS1.1 1581EMS1.1 1582EMS1.1 1583EMS1.1 1584EMS1.1 1584IMS1.1 1585EMS1.1 1585EMS2.1 158NIMS1.1 158NIMS1.3 158PIMS1.1 158PIMS1.2 1591EMS1.1 1592EMS1.1 1594EMS1.1 1596EMS1.1 159KIMS1.1 15A1EMS1.1 15A3EBA1.1 15A3EMS1.1 15B1EMS1.1 15H1IMS1.2 15H2IMS1.1 15H4IMS1.1 15H5EMS1.1 15K1IMS1.1 15QKIMS1.5 16R6EMS1.1 16R7IMS1.0 16R7IMS1.1 16R8IMS1.1 16R8IMS2.1 16RKIMS1.1 16RKIMS2.1 16S6EMS1.1 16S8EMS1.1 16V6EMS1.1 17L1EMS1.1 17L2EMS1.1 17L3EMS1.1 17L4EMS1.1 17LNIMS1.1 17LNIMS1.5 17M1EMS2.1"),
        (0xD2, 0, 0xC4, "14K1EMS1.1 14K2EMS1.1 1543EMS1.1 1544EMS1.1 1545IMS1.1 1562EMS1.1 1563EMS1.1 1571EMS1.1 1572EMS1.1 1587EMS1.1 158NIMS1.5 15F2EMS1.1 15F3EMS1.1 15F4EMS1.1 15F5EMS1.1 15FKIMS1.1 15FLIMS1.1 15FMIBA1.1 15G2EWS1.1 15K2EMS1.1 15M1IMS1.1 15M1IMS2.1 15M2IMS1.1 15M2IMS2.1 15M3EMS1.1 15P2EMS1.1 15P3EMS1.1 15P4EMS1.1 15Q3EMS1.1 16V4EMS1.1 16V4EMS2.1 16V5EMS1.1 17K3EMS1.1 17K4EMS1.1 17K5IMS1.1 17KKIMS1.1 17L5EMS1.1 17L5EMS2.1 17L7EMS1.1 17M1EMS1.1 17N1EMS1.1 17P1EMS1.1 17P2EMS1.1 17Q1IMS1.1 17Q2IMS1.1 17S1IMS1.1 17S1IMS2.1 17S2IMS1.1 17S3EMS1.1 17T2EMS1.1 1822EMS1.1 1824EMS1.1 1824EMS1.5 182KIMS1.1 182LIMS1.1"),
    ];

    public static (byte Mod, byte Isik, byte Yuksek)? Bul(string surum)
    {
        if (surum.Length < 10) return null;
        surum = surum[..10]; // Son iki hane yalnızca ara sürümdür.
        foreach (var t in Tablo) if (t.Surumler.Split(' ').Contains(surum, StringComparer.Ordinal)) return (t.Mod, t.Isik, t.Yuksek);
        return null;
    }

    public static byte Mod(GucModu m, byte yuksek) => m switch { GucModu.Ofis => 0xC2, GucModu.Oyun => 0xC1, _ => yuksek };
    public static GucModu? ModCoz(byte b) => b switch { 0xC2 => GucModu.Ofis, 0xC1 => GucModu.Oyun, 0xC0 or 0xC4 => GucModu.Performans, _ => null };
    /// <summary>Beklenen aralığın dışındaki değer adresin başka bir şeye ait olduğunu gösterir.</summary>
    public static int? Kademe(byte b) => b is >= 0x80 and <= 0x83 ? b - 0x80 : null;
}

/// <summary>Yardımcının (KadaMod) yazdığı, KADA'nın okuduğu durum.</summary>
public sealed record MarkaDurumu(int Istek, string? Ad, bool Mod, int EnParlak, bool Renkli, GucModu? SimdikiMod, int? Kademe, bool Oldu);

/// <summary>KADA'dan yönetici haklı yardımcıya giden istek. Yalnızca sayılardan oluşur ve sınırları burada denetlenir.</summary>
public readonly record struct MarkaIstegi(int No, GucModu? Mod, int? Kademe, Renk Renk)
{
    public override string ToString() => Mod is { } m ? $"{No} mod {(int)m}" : Kademe is { } k ? $"{No} isik {k} {Renk}" : $"{No} oku";

    public static MarkaIstegi? Coz(string? s)
    {
        if (s is not { Length: <= 40 } || s.Split(' ') is not [var no, .. var g] || !int.TryParse(no, System.Globalization.NumberStyles.None, null, out var n)) return null;
        return g switch
        {
            ["oku"] => new(n, null, null, Core.Renk.Beyaz),
            ["mod", "0" or "1" or "2"] => new(n, (GucModu)(g[1][0] - '0'), null, Core.Renk.Beyaz),
            ["isik", "0" or "1" or "2" or "3" or "4", var r] when Core.Renk.Coz(r) is { } renk => new(n, null, g[1][0] - '0', renk),
            _ => null
        };
    }
}
