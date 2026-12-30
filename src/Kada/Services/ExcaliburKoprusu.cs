using System.ComponentModel;
using System.Diagnostics;
using Kada.Core;
using Microsoft.Win32;

namespace Kada.Services;

/// <summary>Excalibur Control Center'ın ekranını da güncelleyen yardımcı (KadaMod) ile konuşur.</summary>
public static class ExcaliburKoprusu
{
    static readonly string Yardimci = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Kada", "KadaMod.exe");

    public static bool Kurulu => File.Exists(Yardimci);

    public static bool ControlCenterVar
    {
        get { using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\CASPER EXCALIBUR\ControlCenter"); return k is not null; }
    }

    /// <summary>Control Center'da kayıtlı ışık profilleri (Oyun, Verim, Ofis, Kendi) ve seçili olan. Yalnızca okur.</summary>
    public static (KlavyeProfili?[] Profiller, int Secili, bool Acik) KlavyeOku()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\CASPER EXCALIBUR\ControlCenter");
        return ([.. new[] { "Game", "HighPerformance", "PowerSaving", "Custom" }.Select(ad => KlavyeProfili.Coz(k?.GetValue(ad) as string))],
            k?.GetValue("LEDModule") is int s and >= 0 and <= 3 ? s : 0, k?.GetValue("LEDWizard") is not 0);
    }

    static string? ControlCenterYolu
    {
        get
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\CASPER EXCALIBUR\ControlCenter");
            string?[] klasorler = [k?.GetValue("PATH") as string, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "CASPER EXCALIBUR", "EXCALIBUR CONTROL CENTER")];
            return klasorler.Where(x => !string.IsNullOrEmpty(x)).Select(x => Path.Combine(x!, "ControlCenter.exe")).FirstOrDefault(File.Exists);
        }
    }

    public static bool ControlCenterKurulu => ControlCenterYolu is not null;

    /// <summary>Açıksa kendi penceresini öne getirir.</summary>
    public static void ControlCenterAc()
    {
        if (ControlCenterYolu is { } y) Process.Start(new ProcessStartInfo(y) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(y) })?.Dispose();
    }

    /// <summary>Windows'un yönetici izni penceresini açar. Kullanıcı vazgeçerse false döner.</summary>
    public static Task<bool> KurAsync() => Task.Run(() =>
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "KadaMod.exe"), "kur") { UseShellExecute = true, Verb = "runas" });
            p?.WaitForExit();
            if (p?.ExitCode != 0) Gunluk.Yaz($"Excalibur yardımcısı kurulamadı: {p?.ExitCode}");
            return p?.ExitCode == 0 && Kurulu;
        }
        catch (Win32Exception e) { Gunluk.Yaz($"Excalibur yardımcısı: {e.Message}"); return false; }
    });

    public static async Task<bool> AyarlaAsync(GucModu m)
    {
        if (!Kurulu) return false;
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), ["/run", "/tn", $@"Kada\Mod{(int)m}"]) { CreateNoWindow = true })!;
            await p.WaitForExitAsync();
            if (p.ExitCode != 0) { Gunluk.Yaz($"Mod görevi çalışmadı: {p.ExitCode}"); return false; }
            for (var i = 0; i < 40; i++) { if (GucServisi.EtkinPlan() == m) return true; await Task.Delay(100); }
            Gunluk.Yaz("Mod görevi güç planını değiştirmedi");
        }
        catch (Win32Exception e) { Gunluk.Yaz("Mod görevi", e); }
        return false;
    }
}
