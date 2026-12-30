namespace Kada.Core;

/// <summary>Windows'un mikrofon ve kamera kullanım kayıtlarını yorumlar.</summary>
public static class Gizlilik
{
    /// <summary>Kullanım sürerken Windows bitiş zamanını 0 tutar.</summary>
    public static bool Kullaniliyor(object? baslangic, object? bitis) => baslangic is long b && b != 0 && bitis is long s && s == 0;

    /// <summary>Kayıt adı: "C:#Program Files#App#app.exe" ya da "Paket.Adi_yayinci".</summary>
    public static string UygulamaAdi(string kayit)
    {
        if (kayit.Contains('#')) return Path.GetFileNameWithoutExtension(kayit[(kayit.LastIndexOf('#') + 1)..]);
        var ad = kayit.Split('_')[0];
        return ad[(ad.LastIndexOf('.') + 1)..];
    }
}
