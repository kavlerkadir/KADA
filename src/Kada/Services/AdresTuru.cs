using System.Runtime.InteropServices;
using System.Text;

namespace Kada.Services;

/// <summary>"spotify:" gibi bir adresi açacak uygulama kurulu mu. Kurulu değilken açmayı denemek Windows'un uyarı penceresini çıkarır.</summary>
static class AdresTuru
{
    public static bool Kurulu(string tur)
    {
        using (var k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(tur)) if (k?.GetValue("URL Protocol") is not null) return true;
        var (sb, boy) = (new StringBuilder(260), 260);
        return AssocQueryStringW(0x1000 /* adres türü */, 20 /* kayıtlı uygulama */, tur, null, sb, ref boy) == 0 && sb.Length > 0;
    }

    [DllImport("shlwapi", CharSet = CharSet.Unicode)] static extern int AssocQueryStringW(int bayrak, int ne, string tur, string? ek, StringBuilder cikti, ref int boy);
}
