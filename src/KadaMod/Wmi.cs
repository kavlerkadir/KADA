using System.Management;

namespace Kada.Services;

/// <summary>
/// Üreticinin BIOS'unun Windows'a açtığı komutlar (root\wmi). Komutlar sınıfın içindeki numarasıyla bulunur; adlar modelden modele değişebilir.
/// </summary>
sealed class Wmi : IDisposable
{
    readonly ManagementObject _nesne;
    readonly ManagementClass _sinif;
    Wmi(ManagementObject n, ManagementClass s) => (_nesne, _sinif) = (n, s);

    /// <summary>Sınıf bu bilgisayarda yoksa ya da çalışan bir örneği bulunmuyorsa null.</summary>
    public static Wmi? Ac(params string[] siniflar)
    {
        foreach (var ad in siniflar)
            try
            {
                var s = new ManagementClass($@"\\.\root\wmi:{ad}");
                s.Get();
                using var ornekler = s.GetInstances();
                if (ornekler.Cast<ManagementObject>().FirstOrDefault() is { } n) return new(n, s);
                s.Dispose();
            }
            catch (ManagementException) { }
        return null;
    }

    string? Yontem(int no) => _sinif.Methods.Cast<MethodData>().FirstOrDefault(m => m.Qualifiers.Cast<QualifierData>().Any(q => q.Name.Equals("WmiMethodId", StringComparison.OrdinalIgnoreCase) && Convert.ToInt32(q.Value) == no))?.Name;
    public bool Var(int no) => Yontem(no) is not null;

    public ulong Sayi(int no, ulong giris) => SayiYap(Cagir(Yontem(no) ?? throw new InvalidOperationException($"Komut yok: {no}"), giris, null));
    public ulong Sayi(string yontem, ulong? giris = null) => SayiYap(Cagir(yontem, giris, null));
    public byte[] Bayt(int no, byte[] giris) => Cagir(Yontem(no) ?? throw new InvalidOperationException($"Komut yok: {no}"), null, giris) as byte[] ?? throw new InvalidOperationException("Yanıt bayt dizisi değil");

    static ulong SayiYap(object? o) => o switch
    {
        null => 0,
        byte[] b => BitConverter.ToUInt64([.. b.Take(8), .. new byte[Math.Max(0, 8 - b.Length)]]),
        int i => (uint)i, long l => (ulong)l, short s => (ushort)s, sbyte b => (byte)b,
        _ => Convert.ToUInt64(o)
    };

    object? Cagir(string yontem, ulong? sayi, byte[]? bayt)
    {
        using var g = _nesne.GetMethodParameters(yontem);
        if (g is not null && (sayi is not null || bayt is not null))
        {
            var p = g.Properties.Cast<PropertyData>().First();
            if (p.Type == CimType.Object)
            {
                using var ic = new ManagementClass($@"\\.\root\wmi:{Tur(p)}").CreateInstance();
                var dizi = ic.Properties.Cast<PropertyData>().First(x => x.IsArray);
                dizi.Value = bayt!;
                p.Value = ic;
            }
            else p.Value = p.IsArray ? bayt : Uydur(p.Type, sayi ?? BitConverter.ToUInt64([.. bayt!.Take(8), .. new byte[Math.Max(0, 8 - bayt!.Length)]]));
        }
        using var c = _nesne.InvokeMethod(yontem, g, null);
        var s = c?.Properties.Cast<PropertyData>().ToList();
        // Bazı komutlar durum baytını ve diziyi ayrı ayrı döndürür.
        var cikan = ((bayt is null ? null : s?.FirstOrDefault(x => x.IsArray && x.Value is not null)) ?? s?.FirstOrDefault(x => x.Name != "ReturnValue") ?? s?.FirstOrDefault())?.Value;
        return cikan is ManagementBaseObject o ? o.Properties.Cast<PropertyData>().First(x => x.IsArray).Value : cikan;
    }

    static string Tur(PropertyData p) => p.Qualifiers.Cast<QualifierData>().First(q => q.Name.Equals("CIMTYPE", StringComparison.OrdinalIgnoreCase)).Value.ToString()!.Split(':')[^1];

    static object Uydur(CimType t, ulong v) => t switch
    {
        CimType.UInt64 => v, CimType.SInt64 => (long)v, CimType.UInt32 => (uint)v, CimType.SInt32 => (int)(uint)v,
        CimType.UInt16 => (ushort)v, CimType.SInt16 => (short)(ushort)v, CimType.UInt8 => (byte)v, CimType.SInt8 => (sbyte)(byte)v,
        _ => throw new InvalidOperationException($"Beklenmeyen giriş türü: {t}")
    };

    /// <summary>HP'nin BIOS çağrısı: tek bir sınıf, komut numarası ve veri alır.</summary>
    public static (uint Kod, byte[] Veri) Hp(uint komut, uint tur, byte[] giris, int cikisBoy)
    {
        using var a = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM hpqBIntM");
        using var liste = a.Get();
        using var n = liste.Cast<ManagementObject>().FirstOrDefault() ?? throw new InvalidOperationException("hpqBIntM yok");
        using var v = new ManagementClass(@"\\.\root\wmi:hpqBDataIn").CreateInstance();
        (v["Sign"], v["Command"], v["CommandType"], v["Size"]) = ("SECU"u8.ToArray(), komut, tur, (uint)giris.Length);
        v["hpqBData"] = giris;
        var y = "hpqBIOSInt" + cikisBoy;
        using var g = n.GetMethodParameters(y);
        g["InData"] = v;
        using var c = n.InvokeMethod(y, g, null);
        using var o = (ManagementBaseObject)c["OutData"];
        return (Convert.ToUInt32(o["rwReturnCode"]), cikisBoy == 0 ? [] : o["Data"] as byte[] ?? []);
    }

    public void Dispose() { _nesne.Dispose(); _sinif.Dispose(); }
}
