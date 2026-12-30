using NAudio.CoreAudioApi;

namespace Kada.Services;

/// <summary>Bilgisayardaki bütün mikrofonları Windows düzeyinde birlikte kapatır ve açar. Ses kaydedilmez.</summary>
public static class MikrofonServisi
{
    /// <summary>Hepsi kapalıysa true, en az biri açıksa false, mikrofon yoksa null.</summary>
    public static bool? Sessiz()
    {
        try
        {
            bool? sonuc = null;
            Her(c => sonuc = (sonuc ?? true) && c.AudioEndpointVolume.Mute);
            return sonuc;
        }
        catch (Exception e) { Gunluk.Yaz("Mikrofon okuma", e); return null; }
    }

    /// <summary>Yeni durumu döner. Uygulama başka mikrofon seçmiş olabileceği için yalnızca varsayılana dokunmak yetmez.</summary>
    public static bool? Degistir()
    {
        if (Sessiz() is not { } eski) return null;
        try { Her(c => c.AudioEndpointVolume.Mute = !eski); }
        catch (Exception e) { Gunluk.Yaz("Mikrofon kapatma", e); }
        return Sessiz(); // Yazılana değil, gerçekte olana güven.
    }

    static void Her(Action<MMDevice> is_)
    {
        using var n = new MMDeviceEnumerator();
        foreach (var c in n.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            using (c) is_(c);
    }
}
