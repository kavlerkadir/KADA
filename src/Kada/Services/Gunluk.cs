namespace Kada.Services;

static class Gunluk
{
    public static readonly string Klasor = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Kada");
    static readonly string Dosya = Path.Combine(Klasor, "gunluk.txt");
    static readonly Lock Kilit = new();

    public static void Yaz(string yer, Exception e) => Yaz($"{yer}: {e.GetType().Name} 0x{e.HResult:X8} {e.Message}\n{e.StackTrace}");

    public static void Yaz(string satir)
    {
        try
        {
            lock (Kilit)
            {
                Directory.CreateDirectory(Klasor);
                if (File.Exists(Dosya) && new FileInfo(Dosya).Length > 512 * 1024) File.Delete(Dosya);
                File.AppendAllText(Dosya, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {satir}\n");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
