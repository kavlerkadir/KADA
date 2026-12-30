using System.Globalization;

namespace Kada.Core;

/// <summary>Klavyenin kendi efektleri; değerler Excalibur Control Center'dakilerle aynıdır.</summary>
public enum IsikEtkisi { Sabit = 1, Nefes = 3, Dongu = 6, Dinamik = 7 }

public enum IsikBolgesi { C = 3, B = 4, A = 5, Klavye = 6, Govde = 7 }

/// <summary>Bir ışık profili. Renkler #RRGGBB, parlaklık 0-1.</summary>
public sealed class KlavyeProfili
{
    public string A { get; set; } = "#FFFFFF";
    public string B { get; set; } = "#FFFFFF";
    public string C { get; set; } = "#FFFFFF";
    public string Govde { get; set; } = "#FFFFFF";
    public IsikEtkisi Etki { get; set; } = IsikEtkisi.Sabit;
    public double Parlaklik { get; set; } = 1;

    public static readonly string[] Adlar = ["Oyun", "Verim", "Ofis", "Kendi"];

    /// <summary>Üreticinin varsayılanları. Sıra: logo; gövde; A; B; C.</summary>
    static readonly string[] Varsayilanlar =
    [
        "61FF0080;61FF0080;61FF0080;61FF0080;61FF0080", "12FF0000;12FF0000;12FF0000;12FF0000;12FF0000",
        "1000FFFF;1000FFFF;10FF0000;1000FF00;100000FF", "1100FFFF;1100FFFF;1100FFFF;1100FFFF;1100FFFF"
    ];
    const string TekBolgeOfis = "1000FFFF;1000FFFF;10FFFFFF;10FFFFFF;10FFFFFF";

    public static KlavyeProfili Varsayilan(int sira, bool ucBolge) => Coz(sira == 2 && !ucBolge ? TekBolgeOfis : Varsayilanlar[sira])!;

    /// <summary>Control Center'ın kayıt defterindeki yazımı: beş bölge, her biri onaltılık efekt+kademe+renk.</summary>
    public static KlavyeProfili? Coz(string? yazi)
    {
        var parca = yazi?.Split(';');
        if (parca is not { Length: 5 }) return null;
        var d = new uint[5];
        for (var i = 0; i < 5; i++)
            if (!uint.TryParse(parca[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out d[i])) return null;
        string Renk(uint v) => $"#{v & 0xFFFFFF:X6}";
        var etki = (IsikEtkisi)(d[4] >> 28);
        // En düşük kademe çoğu modelde sönüktür; alınan profil seçilince ışık görünsün.
        var kademe = Math.Clamp((int)(d[4] >> 24 & 0xF), 1, 2);
        return new()
        {
            Govde = Renk(d[1]), A = Renk(d[2]), B = Renk(d[3]), C = Renk(d[4]),
            Etki = Enum.IsDefined(etki) ? etki : IsikEtkisi.Sabit, Parlaklik = kademe / 2.0
        };
    }

    public string Renk(IsikBolgesi b) => b switch { IsikBolgesi.B => B, IsikBolgesi.C => C, IsikBolgesi.Govde => Govde, _ => A };

    public void RenkYaz(IsikBolgesi? b, string renk)
    {
        if (b is null or IsikBolgesi.Klavye or IsikBolgesi.A) A = renk;
        if (b is null or IsikBolgesi.Klavye or IsikBolgesi.B) B = renk;
        if (b is null or IsikBolgesi.Klavye or IsikBolgesi.C) C = renk;
        if (b is null or IsikBolgesi.Govde) Govde = renk;
        if (Etki is IsikEtkisi.Dongu or IsikEtkisi.Dinamik) Etki = IsikEtkisi.Sabit; // Bu efektler rengi kendisi seçer.
    }

    public KlavyeProfili Duzelt()
    {
        if (!Enum.IsDefined(Etki)) Etki = IsikEtkisi.Sabit;
        Parlaklik = double.IsFinite(Parlaklik) ? Math.Clamp(Parlaklik, 0, 1) : 1;
        (A, B, C, Govde) = (Gecerli(A), Gecerli(B), Gecerli(C), Gecerli(Govde));
        return this;
    }

    static string Gecerli(string? r) => RenkOku(r) is null ? "#FFFFFF" : r!;
    static uint? RenkOku(string? r) => r is { Length: 7 } && r[0] == '#' && uint.TryParse(r.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : null;

    /// <summary>Bu profili gösterecek komutlar.</summary>
    public IEnumerable<byte[]> Paketler(KlavyeModeli m, bool acik)
    {
        IsikBolgesi[] bolgeler = m.UcBolge ? [IsikBolgesi.A, IsikBolgesi.B, IsikBolgesi.C] : [IsikBolgesi.Klavye];
        if (m.Govde) bolgeler = [.. bolgeler, IsikBolgesi.Govde];
        foreach (var b in bolgeler)
        {
            var v = RenkOku(Renk(b)) ?? 0xFFFFFF;
            // Gövde şeridinde dinamik ışık yoktur.
            var etki = b == IsikBolgesi.Govde && Etki == IsikEtkisi.Dinamik ? IsikEtkisi.Sabit : Etki;
            yield return ExcaliburPaketi.IsikYaz(b, etki, (byte)(v >> 16), (byte)(v >> 8), (byte)v, acik ? Parlaklik : 0);
        }
    }
}

/// <summary>Hangi modelde kaç bölge olduğu; numara BIOS yanıtından gelir (Control Center'daki tabloya göre).</summary>
public readonly record struct KlavyeModeli(uint No)
{
    public bool UcBolge => No is 49 or 50 or 52 or 54 or 56 or 59;
    public bool Govde => No is 50 or 51 or 54 or 55;
}
