using Tmds.DBus.Protocol;

namespace Kada.Linux;

public delegate void Yazici(ref MessageWriter w);

/// <summary>D-Bus çağrıları. Servis yoksa ya da izin verilmezse null/false döner; özellik arayüzde "yok" görünür.</summary>
public static class Veriyolu
{
    static readonly Lazy<Task<DBusConnection?>> SistemT = new(() => AcAsync(DBusAddress.System)), OturumT = new(() => AcAsync(DBusAddress.Session));
    public static Task<DBusConnection?> Sistem => SistemT.Value;
    public static Task<DBusConnection?> Oturum => OturumT.Value;

    static async Task<DBusConnection?> AcAsync(string? adres)
    {
        if (string.IsNullOrEmpty(adres)) return null;
        try { var b = new DBusConnection(adres); await b.ConnectAsync(); return b; }
        catch (Exception e) { Gunluk.Yaz($"D-Bus açılamadı: {e.GetType().Name}"); return null; }
    }

    /// <summary>Hata adı son çağrınındır; yalnızca kullanıcıya doğru açıklamayı seçmek için okunur.</summary>
    public static async Task<(T? Deger, string? Hata)> CagirAsync<T>(Task<DBusConnection?> yol, string servis, string nesne, string arayuz, string uye, string? imza, Yazici? yaz, MessageValueReader<T> oku, int saniye = 25)
    {
        if (await yol is not { } b) return (default, "yok");
        try
        {
            return (await b.CallMethodAsync(Ileti(b, servis, nesne, arayuz, uye, imza, yaz), oku).WaitAsync(TimeSpan.FromSeconds(saniye)), null);
        }
        catch (DBusErrorReplyException e)
        {
            if (!e.ErrorName.Contains("ServiceUnknown") && !e.ErrorName.Contains("UnknownObject") && !e.ErrorName.Contains("NameHasNoOwner")) Gunluk.Yaz($"D-Bus {uye}: {e.ErrorName}");
            return (default, e.ErrorName);
        }
        catch (Exception e) when (e is DBusExceptionBase or TimeoutException or IOException or ObjectDisposedException or InvalidOperationException) { Gunluk.Yaz($"D-Bus {uye}: {e.GetType().Name}"); return (default, e.GetType().Name); }
    }

    static MessageBuffer Ileti(DBusConnection b, string servis, string nesne, string arayuz, string uye, string? imza, Yazici? yaz)
    {
        var w = b.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader(servis, nesne, arayuz, uye, imza, MessageFlags.None);
            yaz?.Invoke(ref w);
            return w.CreateMessage();
        }
        finally { w.Dispose(); }
    }

    public static async Task<string?> YapAsync(Task<DBusConnection?> yol, string servis, string nesne, string arayuz, string uye, string? imza = null, Yazici? yaz = null, int saniye = 25) =>
        (await CagirAsync(yol, servis, nesne, arayuz, uye, imza, yaz, static (_, _) => true, saniye)).Hata;

    public static async Task<Dictionary<string, VariantValue>> HepsiAsync(Task<DBusConnection?> yol, string servis, string nesne, string arayuz) =>
        (await CagirAsync(yol, servis, nesne, "org.freedesktop.DBus.Properties", "GetAll", "s", (ref MessageWriter w) => w.WriteString(arayuz),
            static (m, _) => m.GetBodyReader().ReadDictionaryOfStringToVariantValue(), 5)).Deger ?? [];

    public static async Task<bool> OzellikYazAsync(Task<DBusConnection?> yol, string servis, string nesne, string arayuz, string ad, VariantValue deger) =>
        await YapAsync(yol, servis, nesne, "org.freedesktop.DBus.Properties", "Set", "ssv", (ref MessageWriter w) => { w.WriteString(arayuz); w.WriteString(ad); w.WriteVariant(deger); }) is null;

    /// <summary>Eşleşen her sinyalde çağrılır (arka plan iş parçacığında).</summary>
    public static async Task DinleAsync(Task<DBusConnection?> yol, MatchRule kural, Action<Message> olunca)
    {
        if (await yol is not { } b) return;
        try { await b.AddMatchAsync(kural, (m, _) => { olunca(m); return true; }, static (Notification<bool> _) => { }, false); }
        catch (Exception e) when (e is DBusExceptionBase or IOException or InvalidOperationException) { Gunluk.Yaz($"D-Bus dinleme: {(e as DBusErrorReplyException)?.ErrorName ?? e.GetType().Name}"); }
    }

    // Özelliklerin türü üreticiye göre değişebilir (örneğin süre int64 yerine uint64 gelir).
    public static string? Yazi(this Dictionary<string, VariantValue> d, string ad) => d.TryGetValue(ad, out var v) ? v.Type switch { VariantValueType.String => v.GetString(), VariantValueType.ObjectPath => v.GetObjectPathAsString(), _ => null } : null;
    public static bool Evet(this Dictionary<string, VariantValue> d, string ad) => d.TryGetValue(ad, out var v) && v.Type == VariantValueType.Bool && v.GetBool();
    public static double? Sayi(this Dictionary<string, VariantValue> d, string ad) => d.TryGetValue(ad, out var v) ? v.Type switch
    {
        VariantValueType.Byte => v.GetByte(), VariantValueType.Int16 => v.GetInt16(), VariantValueType.UInt16 => v.GetUInt16(), VariantValueType.Int32 => v.GetInt32(), VariantValueType.UInt32 => v.GetUInt32(),
        VariantValueType.Int64 => v.GetInt64(), VariantValueType.UInt64 => v.GetUInt64(), VariantValueType.Double => v.GetDouble(), _ => null
    } : null;
}
