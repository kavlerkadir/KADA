using System.ComponentModel;
using System.Diagnostics;
using System.Management;
using System.Text.Json;
using Kada.Core;
using Microsoft.Win32;

namespace Kada.Services;

public enum MarkaTuru { Lenovo, Hp, Acer, Dell, Msi, Uniwill, Clevo }

/// <param name="Sinif">Üreticinin BIOS'unun Windows'a açtığı sınıf; yoksa o markanın komutları da yoktur.</param>
public sealed record MarkaTanimi(MarkaTuru Tur, string? Sinif, params string[] Uretici)
{
    // Son ikisi üretici değil gövdedir: Türkiye'de satılan birçok yerel marka bu gövdeleri kullanır.
    static readonly MarkaTanimi[] Hepsi =
    [
        new(MarkaTuru.Lenovo, null, "LENOVO"), new(MarkaTuru.Hp, "hpqBIntM", "HP", "Hewlett"), new(MarkaTuru.Acer, "AcerGamingFunction", "Acer"),
        new(MarkaTuru.Dell, "AWCCWmiMethodFunction", "Dell", "Alienware"), new(MarkaTuru.Msi, "MSI_ACPI", "Micro-Star", "MSI"),
        new(MarkaTuru.Uniwill, "AcpiTest_MULong"), new(MarkaTuru.Clevo, "CLEVO_GET")
    ];
    static readonly string[] Baska = ["ASUS", "Samsung", "Microsoft", "Huawei", "Gigabyte", "Toshiba", "Dynabook"];

    public static IEnumerable<MarkaTanimi> Adaylar()
    {
        if (Hepsi.FirstOrDefault(t => t.Uretici.Length > 0 && Bilgisayar.Marka(t.Uretici)) is { } m) return [m];
        return Bilgisayar.Marka(Baska) ? [] : Hepsi.Where(t => t.Uretici.Length == 0);
    }

    /// <summary>Yönetici izni istemeden, sınıfın tanımlı olup olmadığına bakar.</summary>
    public bool Olabilir()
    {
        if (Sinif is null) return true;
        try { using var s = new ManagementClass($@"\\.\root\wmi:{Sinif}"); s.Get(); return true; }
        catch (Exception e) when (e is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException or PlatformNotSupportedException or TypeInitializationException) { return false; }
    }
}

/// <summary>Yönetici hakkı isteyen fan modu ve ışık komutlarını, bir kez izin alınarak kurulan yardımcıya (KadaMod) yaptırır.</summary>
public static class MarkaKoprusu
{
    public const string Anahtar = @"Software\Kada", Deger = "DonanimIstegi", GorevAdi = "Donanim";
    static readonly string Klasor = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Kada");
    static readonly string Yardimci = Path.Combine(Klasor, "KadaMod.exe");
    public static readonly string Dosya = Path.Combine(Klasor, "donanim.json");
    static readonly SemaphoreSlim Sirayla = new(1, 1);

    public static bool Kurulu => File.Exists(Yardimci);
    /// <summary>Kurulu yardımcı markaları tanıyacak kadar yeni mi.</summary>
    public static bool Yeni => Kurulu && FileVersionInfo.GetVersionInfo(Yardimci) is { FileMajorPart: var a, FileMinorPart: var b } && (a, b).CompareTo((1, 2)) >= 0;

    /// <summary>Windows'un yönetici izni penceresini açar. Kullanıcı vazgeçerse false döner.</summary>
    public static Task<bool> KurAsync() => Task.Run(() =>
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "KadaMod.exe"), "kur") { UseShellExecute = true, Verb = "runas" });
            p?.WaitForExit();
            if (p?.ExitCode != 0) Gunluk.Yaz($"Yardımcı kurulamadı: {p?.ExitCode}");
            return p?.ExitCode == 0 && Yeni;
        }
        catch (Win32Exception e) { Gunluk.Yaz($"Yardımcı: {e.Message}"); return false; }
    });

    public static async Task<bool> GorevCalistirAsync(string ad)
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), ["/run", "/tn", $@"Kada\{ad}"]) { CreateNoWindow = true })!;
        await p.WaitForExitAsync();
        if (p.ExitCode != 0) Gunluk.Yaz($"Görev çalışmadı ({ad}): {p.ExitCode}");
        return p.ExitCode == 0;
    }

    /// <summary>İsteği yardımcıya iletir ve yanıtını bekler. Yardımcı yoksa ya da yanıt vermezse null.</summary>
    public static async Task<MarkaDurumu?> IsteAsync(GucModu? mod = null, int? kademe = null, Renk? renk = null)
    {
        if (!Yeni) return null;
        await Sirayla.WaitAsync();
        try
        {
            var i = new MarkaIstegi(Random.Shared.Next(1, int.MaxValue), mod, kademe, renk ?? Renk.Beyaz);
            using (var k = Registry.CurrentUser.CreateSubKey(Anahtar)) k.SetValue(Deger, i.ToString());
            if (!await GorevCalistirAsync(GorevAdi)) return null;
            for (var t = 0; t < 120; t++)
            {
                await Task.Delay(100);
                if (Oku() is { } d && d.Istek == i.No) return d;
            }
            Gunluk.Yaz("Donanım yardımcısı yanıt vermedi");
        }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException) { Gunluk.Yaz("Donanım yardımcısı", e); }
        finally { Sirayla.Release(); }
        return null;
    }

    static MarkaDurumu? Oku()
    {
        try { return File.Exists(Dosya) ? JsonSerializer.Deserialize<MarkaDurumu>(File.ReadAllText(Dosya)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}
