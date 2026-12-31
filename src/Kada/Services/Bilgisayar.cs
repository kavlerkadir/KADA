using Microsoft.Win32;

namespace Kada.Services;

/// <summary>Bilgisayarın üreticisi, modeli ve anakartı (BIOS'un bildirdiği adlar).</summary>
public static class Bilgisayar
{
    static string Oku(string ad)
    {
        using var b = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        return (b?.GetValue(ad) as string ?? "").Trim();
    }

    public static readonly string Uretici = Oku("SystemManufacturer"), Model = Oku("SystemProductName"), Aile = Oku("SystemFamily"), Kart = Oku("BaseBoardProduct"), KartUretici = Oku("BaseBoardManufacturer");
    public static bool Marka(params string[] adlar) => adlar.Any(a => Uretici.Contains(a, StringComparison.OrdinalIgnoreCase) || KartUretici.Contains(a, StringComparison.OrdinalIgnoreCase));
    public static string Ozet => $"{Uretici} / {Model} / {Aile}, kart {KartUretici} {Kart}";
}
