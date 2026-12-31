using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using Kada.Core;
using Kada.Services;
using Microsoft.Win32;

namespace Kada;

/// <summary>
/// Fan modu ve klavye ışığı komutlarının bir kısmı yönetici hakkı ister; Excalibur Control Center da yönetici olarak çalıştığı için
/// Kada'dan gelen iletileri almaz. Bu küçük program bir kez izin alınarak Program Files'a kurulur ve zamanlanmış görevlerle çalışır.
/// Dışarıdan yalnızca mod numarası, ışık kademesi ve renk kabul eder; sınırların dışındaki istek yok sayılır.
/// </summary>
static class Program
{
    static readonly string Klasor = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Kada");
    static readonly string[] Dosyalar = ["KadaMod.exe", "KadaMod.dll", "KadaMod.deps.json", "KadaMod.runtimeconfig.json"];
    static readonly (string Ad, string Arguman)[] Gorevler = [("Mod0", "mod 0"), ("Mod1", "mod 1"), ("Mod2", "mod 2"), (MarkaKoprusu.GorevAdi, "istek")];
    const string UreticiAnahtari = @"SOFTWARE\WOW6432Node\CASPER EXCALIBUR\ControlCenter";

    static async Task<int> Main(string[] a)
    {
        try
        {
            switch (a)
            {
                case ["mod", "0" or "1" or "2"]: return await ModAsync((GucModu)int.Parse(a[1]));
                case ["istek"]: return Istek();
                case ["kur"]: Kur(); return 0;
                case ["kaldir"]: Kaldir(); return 0;
                default: return 2;
            }
        }
        catch (Exception e) { Gunluk.Yaz($"{string.Join(' ', a)}: {e}"); return 1; }
    }

    static async Task<int> ModAsync(GucModu m)
    {
        var g = new GucServisi();
        await g.HazirlaAsync();
        var sonuc = await g.AyarlaAsync(m);
        Gunluk.Yaz($"{m}: {sonuc}");
        // Üreticinin yazılımı uykudan dönünce ve şarja takınca bu değere geri döner.
        using (var k = Registry.LocalMachine.OpenSubKey(UreticiAnahtari, true)) k?.SetValue("ModeBeforeDC", (int)m, RegistryValueKind.DWord);
        PostMessageW(0xFFFF, RegisterWindowMessageW("ControlCenterMessage"), ExcaliburPaketi.IletiDegeri(m), 0);
        return sonuc == GucSonuc.Tamam ? 0 : 1;
    }

    static int Istek()
    {
        using var k = Registry.CurrentUser.OpenSubKey(MarkaKoprusu.Anahtar);
        if (MarkaIstegi.Coz(k?.GetValue(MarkaKoprusu.Deger) as string) is not { } i) return 2;
        var m = Marka.Bul();
        T? Dene<T>(Func<T> f) { try { return f(); } catch (Exception e) when (Marka.Hata(e)) { Gunluk.Yaz($"{m!.Ad} {i}", e); return default; } }
        var oldu = m is not null && (i.Mod is { } mod ? m.Mod && Dene(() => m.ModYaz(mod)) : i.Kademe is not { } kademe || kademe <= m.EnParlak && m.EnParlak > 0 && Dene(() => m.IsikYaz(kademe, i.Renk)));
        var d = new MarkaDurumu(i.No, m?.Ad, m?.Mod ?? false, m?.EnParlak ?? 0, m?.Renkli ?? false, m is { Mod: true } ? Dene(m.ModOku) : null, m is { EnParlak: > 0 } ? Dene(m.IsikOku) : null, oldu);
        Gunluk.Yaz($"{i}: {(oldu ? "tamam" : "olmadı")}");
        var gecici = MarkaKoprusu.Dosya + ".yeni";
        File.WriteAllText(gecici, System.Text.Json.JsonSerializer.Serialize(d));
        File.Move(gecici, MarkaKoprusu.Dosya, true);
        return oldu ? 0 : 1;
    }

    static void Kur()
    {
        Directory.CreateDirectory(Klasor);
        foreach (var d in Dosyalar.Concat(Bagimliliklar())) File.Copy(Path.Combine(AppContext.BaseDirectory, d), Path.Combine(Klasor, d), true);
        using var kimlik = WindowsIdentity.GetCurrent();
        foreach (var (ad, arguman) in Gorevler)
        {
            var xml = Path.Combine(Klasor, $"gorev{ad}.xml");
            File.WriteAllText(xml, GorevXml(arguman, kimlik.User!.Value, Path.Combine(Klasor, "KadaMod.exe")), System.Text.Encoding.Unicode);
            Gorev("/create", "/f", "/tn", $@"Kada\{ad}", "/xml", xml);
            File.Delete(xml);
        }
    }

    /// <summary>.NET Kada ile birlikte geldiyse çalışma dosyaları da kopyalanır; yardımcı, Kada'nın klasörüne bağlı kalmaz.</summary>
    static IEnumerable<string> Bagimliliklar()
    {
        using var b = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "KadaMod.deps.json")));
        return b.RootElement.GetProperty("targets").EnumerateObject().SelectMany(h => h.Value.EnumerateObject())
            .SelectMany(p => new[] { "runtime", "native", "runtimeTargets" }.Where(t => p.Value.TryGetProperty(t, out _)).SelectMany(t => p.Value.GetProperty(t).EnumerateObject()))
            .Select(d => Path.GetFileName(d.Name)).Append("hostfxr.dll").Append("hostpolicy.dll")
            .Where(d => File.Exists(Path.Combine(AppContext.BaseDirectory, d))).Except(Dosyalar, StringComparer.OrdinalIgnoreCase).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    static string GorevXml(string arguman, string sid, string yol) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Description>KADA'dan bilgisayarın modunu ya da klavye ışığını değiştirir.</Description></RegistrationInfo>
          <Principals><Principal id="A"><UserId>{sid}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
          <Settings><MultipleInstancesPolicy>Queue</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowStartOnDemand>true</AllowStartOnDemand><ExecutionTimeLimit>PT1M</ExecutionTimeLimit><Priority>4</Priority></Settings>
          <Actions Context="A"><Exec><Command>{SecurityElement.Escape(yol)}</Command><Arguments>{arguman}</Arguments></Exec></Actions>
        </Task>
        """;

    static void Kaldir()
    {
        foreach (var (ad, _) in Gorevler)
            try { Gorev("/delete", "/f", "/tn", $@"Kada\{ad}"); } catch (InvalidOperationException) { }
        // Çalışan program kendi dosyasını silemez; kapandıktan sonra klasörü komut satırı siler.
        Process.Start(new ProcessStartInfo(Sistem("cmd.exe"), $"/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{Klasor}\"") { CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory });
    }

    static void Gorev(params string[] a)
    {
        using var p = Process.Start(new ProcessStartInfo(Sistem("schtasks.exe"), a) { CreateNoWindow = true })!;
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"schtasks {a[0]}: {p.ExitCode}");
    }

    static string Sistem(string ad) => Path.Combine(Environment.SystemDirectory, ad);

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string ad);
    [DllImport("user32")] static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
}
