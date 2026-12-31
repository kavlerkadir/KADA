using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kada.Core;
using Kada.Services;

namespace Kada.Views;

/// <summary>Şarkının kendi sesi ve şarkı kısayolları. Buradaki hiçbir şey genel sesi değiştirmez.</summary>
public partial class AdaPenceresi
{
    const int SarkiTusu = 100; // 1 ve 2 açma ve mikrofon kısayollarıdır.
    readonly HashSet<SarkiIsi> _alinamayan = [];
    bool _tuslarBekliyor, _sarkiYaziliyor;
    double? _sarkiSesi, _oncekiSes, _istenenSes;
    int _sarkiOkuma;

    public IReadOnlySet<SarkiIsi> AlinamayanTuslar => _alinamayan;

    void SarkiTuslariniKur()
    {
        _alinamayan.Clear();
        foreach (var (i, _) in SarkiKisayollari.Hepsi)
            if (!KisayolKur(SarkiTusu + (int)i, _u.Ayarlar.SarkiTuslari.GetValueOrDefault(i.ToString()), i is SarkiIsi.Kis or SarkiIsi.Ac)) _alinamayan.Add(i);
    }

    /// <summary>Ayarlarda yeni tuş beklenirken eski kısayollar çalışmaz, yoksa basılan tuş ayara ulaşmaz.</summary>
    public void TuslariBeklet(bool beklet)
    {
        if (_tuslarBekliyor == beklet) return;
        _tuslarBekliyor = beklet;
        KisayolCalisiyor = KisayolKur(1, _u.Ayarlar.Kisayol);
        MikrofonKisayoluCalisiyor = KisayolKur(2, _u.Ayarlar.MikrofonKisayolu);
        SarkiTuslariniKur();
    }

    string SarkiKaynagi => _medya.Kaynak ?? _u.Muzik?.Kaynak ?? "";

    async Task SarkiIsiYapAsync(SarkiIsi i)
    {
        switch (i)
        {
            case SarkiIsi.Durdur: await _medya.OynatDuraklat(); return;
            case SarkiIsi.Sonraki: await (_gizliIstek && !KendiSayfasi ? _medya.Sonraki() : SiradakineGecAsync()); return;
            case SarkiIsi.Onceki: await _medya.Onceki(); return;
        }
        var a = _u.Ayarlar;
        var ses = await _u.SarkiSesi.AyarlaAsync(SarkiKaynagi, s => SarkiKisayollari.YeniSes(i, s, a.SarkiAdimi, a.SarkiSeviyeleri) ?? s);
        _sarkiOkuma++;
        SarkiSesiYaz(ses);
        if (Kip == Kip.Acik || _gizli || _uyari is { Oran: null }) return;
        Goster(ses is { } y ? new("\uE8D6", "", $"%{y * 100:0}", 1.5, Colors.White, y) : new("\uE783", "Şarkının sesi bulunamadı", "", 2.5, Colors.White));
    }

    async Task SarkiSesiOkuAsync()
    {
        if (_onizleme || _sarkiYaziliyor || _medya.Parca is null) return;
        var no = ++_sarkiOkuma;
        var ses = await _u.SarkiSesi.OkuAsync(SarkiKaynagi);
        if (no == _sarkiOkuma && !_sarkiYaziliyor) SarkiSesiYaz(ses);
    }

    void SarkiSesiYaz(double? ses)
    {
        _sarkiSesi = ses;
        MuzikSesDugme.IsEnabled = MuzikSesCubuk.IsHitTestVisible = ses is not null;
        MuzikSesCubuk.Opacity = ses is null ? 0.4 : 1;
        MuzikSesDugme.Content = ses is null or < 0.005 ? "\uE74F" : ses < 0.34 ? "\uE993" : ses < 0.67 ? "\uE994" : "\uE995";
        MuzikSesDeger.Text = ses is { } s ? $"%{s * 100:0}" : "Yok";
        MuzikSes.ToolTip = ses is null ? "Bu uygulamanın sesi ayrı ayarlanamıyor" : "Yalnızca şarkının sesi";
        if (!MuzikSesCubuk.Surukleniyor) MuzikSesCubuk.Deger = ses ?? 0;
    }

    /// <summary>Çubuk sürüklenirken yalnızca son istenen değer yazılır.</summary>
    async void SarkiSesiSuruklendi(double oran)
    {
        _istenenSes = oran;
        if (_sarkiYaziliyor) return;
        _sarkiYaziliyor = true;
        try { while (_istenenSes is { } i) { _istenenSes = null; SarkiSesiYaz(await _u.SarkiSesi.AyarlaAsync(SarkiKaynagi, _ => i)); } }
        finally { _sarkiYaziliyor = false; }
    }

    void MuzikSesTikla(object s, RoutedEventArgs e)
    {
        if (_sarkiSesi is not { } ses) return;
        if (ses > 0.005) { _oncekiSes = ses; SarkiSesiSuruklendi(0); } else SarkiSesiSuruklendi(_oncekiSes ?? 0.5);
    }
}
