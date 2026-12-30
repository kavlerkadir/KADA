using System.Windows.Threading;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace Kada.Services;

public sealed record SesCikisi(string Kimlik, string Ad, bool Secili);

public sealed class SesServisi(Dispatcher ui) : IMMNotificationClient, IDisposable
{
    MMDeviceEnumerator? _numaralayici;
    MMDevice? _cihaz;

    public double Seviye { get; private set; }
    public bool Sessiz { get; private set; }
    public bool Var => _cihaz is not null;

    /// <summary>Ses düzeyi ya da sessiz durumu gerçekten değiştiğinde gelir.</summary>
    public event Action? Degisti;

    public void Baslat()
    {
        try
        {
            _numaralayici = new();
            _numaralayici.RegisterEndpointNotificationCallback(this);
        }
        catch (Exception e) { Gunluk.Yaz("Ses başlatılamadı", e); return; }
        CihazAc();
    }

    void CihazAc()
    {
        CihazKapat();
        try
        {
            if (!_numaralayici!.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)) return;
            _cihaz = _numaralayici.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            Seviye = _cihaz.AudioEndpointVolume.MasterVolumeLevelScalar;
            Sessiz = _cihaz.AudioEndpointVolume.Mute;
            _cihaz.AudioEndpointVolume.OnVolumeNotification += Bildirim;
        }
        catch (Exception e) { Gunluk.Yaz("Ses cihazı", e); _cihaz = null; }
    }

    void CihazKapat()
    {
        if (_cihaz is null) return;
        try { _cihaz.AudioEndpointVolume.OnVolumeNotification -= Bildirim; _cihaz.Dispose(); }
        catch (Exception e) { Gunluk.Yaz("Ses cihazı kapanışı", e); }
        _cihaz = null;
    }

    void Bildirim(AudioVolumeNotificationData d)
    {
        var (seviye, sessiz) = (d.MasterVolume, d.Muted);
        ui.BeginInvoke(() =>
        {
            if (Math.Abs(seviye - Seviye) < 0.001 && sessiz == Sessiz) return;
            Seviye = seviye; Sessiz = sessiz;
            Degisti?.Invoke();
        });
    }

    public void Ayarla(double oran)
    {
        try
        {
            if (_cihaz is null) return;
            if (Sessiz) _cihaz.AudioEndpointVolume.Mute = false;
            _cihaz.AudioEndpointVolume.MasterVolumeLevelScalar = (float)Math.Clamp(oran, 0, 1);
        }
        catch (Exception e) { Gunluk.Yaz("Ses ayarı", e); }
    }

    public void SessizDegistir()
    {
        try { if (_cihaz is not null) _cihaz.AudioEndpointVolume.Mute = !Sessiz; }
        catch (Exception e) { Gunluk.Yaz("Sessiz", e); }
    }

    public static List<SesCikisi> Cikislar()
    {
        var liste = new List<SesCikisi>();
        try
        {
            using var n = new MMDeviceEnumerator();
            string? secili = null;
            if (n.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)) using (var v = n.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)) secili = v.ID;
            foreach (var c in n.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)) using (c) liste.Add(new(c.ID, c.FriendlyName, c.ID == secili));
        }
        catch (Exception e) { Gunluk.Yaz("Ses çıkışları", e); }
        return liste;
    }

    /// <summary>
    /// Windows'un ses çıkışını değiştirmek için belgelenmiş bir yolu yoktur; ses panelinin de kullandığı arayüz çağrılır.
    /// İleride kalkarsa false döner ve çağıran, ses ayarlarını açar.
    /// </summary>
    public static bool CikisSec(string kimlik)
    {
        try
        {
            var p = (IPolicyConfig)Activator.CreateInstance(Type.GetTypeFromCLSID(new("870af99c-171d-4f9e-af0d-e63df40c2bc9"), true)!)!;
            var sonuc = 0;
            foreach (var rol in new[] { Role.Console, Role.Multimedia, Role.Communications }) sonuc |= p.SetDefaultEndpoint(kimlik, rol);
            System.Runtime.InteropServices.Marshal.ReleaseComObject(p);
            return sonuc == 0;
        }
        catch (Exception e) { Gunluk.Yaz("Ses çıkışı değiştirme", e); return false; }
    }

    [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("f8679f50-850a-41cf-9c72-430f290290c8"), System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        void GetMixFormat(); void GetDeviceFormat(); void ResetDeviceFormat(); void SetDeviceFormat(); void GetProcessingPeriod(); void SetProcessingPeriod();
        void GetShareMode(); void SetShareMode(); void GetPropertyValue(); void SetPropertyValue();
        [System.Runtime.InteropServices.PreserveSig] int SetDefaultEndpoint([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string kimlik, Role rol);
    }

    /// <summary>Çıkıştaki anlık tepe düzeyi. Ses kaydedilmez.</summary>
    public double Tepe()
    {
        try { return _cihaz?.AudioMeterInformation.MasterPeakValue ?? 0; } catch { return 0; }
    }

    // Bu çağrının içinden Core Audio'ya dönmek kilitlenebilir; iş arayüz sırasına bırakılır.
    void IMMNotificationClient.OnDefaultDeviceChanged(DataFlow akis, Role rol, string id)
    {
        if (akis == DataFlow.Render && rol == Role.Multimedia) ui.BeginInvoke(CihazAc);
    }
    void IMMNotificationClient.OnDeviceStateChanged(string id, DeviceState durum) { }
    void IMMNotificationClient.OnDeviceAdded(string id) { }
    void IMMNotificationClient.OnDeviceRemoved(string id) { }
    void IMMNotificationClient.OnPropertyValueChanged(string id, PropertyKey anahtar) { }

    public void Dispose()
    {
        CihazKapat();
        try { _numaralayici?.UnregisterEndpointNotificationCallback(this); _numaralayici?.Dispose(); } catch { }
    }
}
