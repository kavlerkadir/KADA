namespace Kada.Services;

/// <summary>Yönetici haklarıyla çalışırken yalnızca yöneticinin yazabildiği klasöre kayıt tutar; Kada bu dosyayı okuyabilir.</summary>
static class Gunluk
{
    static readonly string Dosya = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Kada", "mod.txt");

    public static void Yaz(string yer, Exception e) => Yaz($"{yer}: {e.GetType().Name} 0x{e.HResult:X8} {e.Message}");

    public static void Yaz(string satir)
    {
        try
        {
            if (File.Exists(Dosya) && new FileInfo(Dosya).Length > 64 * 1024) File.Delete(Dosya);
            File.AppendAllText(Dosya, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {satir}\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
