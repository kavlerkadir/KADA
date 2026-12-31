using System.ComponentModel;
using Kada.Core;

namespace Kada.Services;

/// <summary>Game Garaj Slayer gibi Tongfang/Uniwill gövdelerin klavye ışığı. Sürücü ve yönetici izni istemez.</summary>
public sealed class IteServisi
{
    readonly Lock _kilit = new();
    public bool Var { get; private set; }

    static HidAygit? Bul() => HidAygit.Bul(ItePaketi.Uretici, d => ItePaketi.Urunler.Contains(d.Urun) && d.KullanimSayfasi == 0xFF03 && d.OzellikBoyu == 9);

    public void Hazirla()
    {
        using var d = Bul();
        Var = d is not null;
        if (Var) Gunluk.Yaz($"Klavye ışığı: ITE 8291 ({d!.Urun:X4})");
    }

    /// <summary>Aygıt uykudan sonra değişebildiği için her yazmada yeniden açılır.</summary>
    public bool Yaz(int kademe, Renk renk)
    {
        lock (_kilit)
            try
            {
                using var d = Bul();
                if (d is null) return false;
                foreach (var p in ItePaketi.Yaz(kademe, renk)) { d.OzellikYaz(p); Thread.Sleep(2); }
                return true;
            }
            catch (Win32Exception e) { Gunluk.Yaz("ITE 8291", e); return false; }
    }
}
