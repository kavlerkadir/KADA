using Kada.Core;
using Xunit;

public class SpringTests
{
    [Theory, InlineData(1 / 60.0), InlineData(1 / 144.0), InlineData(0.5)]
    public void Hedefe_varir_ve_durur(double dt)
    {
        var s = new Spring(84) { Target = 440 };
        for (var i = 0; i < 400 && !s.Settled; i++) { s.Step(dt); Assert.InRange(s.Value, 80, 480); }
        Assert.True(s.Settled);
        Assert.Equal(440, s.Value);
    }

    [Fact]
    public void Yarida_yon_degistirince_ziplamaz()
    {
        var s = new Spring(84) { Target = 440 };
        for (var i = 0; i < 6; i++) s.Step(1 / 60.0);
        var once = s.Value; s.Target = 84; s.Step(1 / 240.0);
        Assert.InRange(Math.Abs(s.Value - once), 0, 15);
    }

    [Theory, InlineData(0, 1), InlineData(1, 0)]
    public void Saydamlik_da_oturur(double a, double b)
    {
        var s = new Spring(a) { Target = b };
        for (var i = 0; i < 300 && !s.Settled; i++) s.Step(1 / 60.0);
        Assert.True(s.Settled);
    }
}

public class YardimciTests
{
    [Theory, InlineData(0, "0:00"), InlineData(65, "1:05"), InlineData(3725, "1:02:05"), InlineData(-5, "0:00")]
    public void Sure(int sn, string s) => Assert.Equal(s, Bicim.Sure(TimeSpan.FromSeconds(sn)));

    [Fact]
    public void Medya_konumu()
    {
        var t = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        TimeSpan S(double x) => TimeSpan.FromSeconds(x);
        Assert.Equal(S(15), MedyaKonumu.Hesapla(S(10), S(100), t, 1, true, t + S(5)));
        Assert.Equal(S(10), MedyaKonumu.Hesapla(S(10), S(100), t, 1, false, t + S(5)));
        Assert.Equal(S(100), MedyaKonumu.Hesapla(S(98), S(100), t, 1, true, t + S(50)));
        Assert.Equal(S(10), MedyaKonumu.Hesapla(S(10), S(100), default, 1, true, t));
    }

    static readonly Dikdortgen Mon = new(0, 0, 1920, 1080);

    [Theory]
    [InlineData(0, 0, 1920, 1080, "Oyun", false, false, true)]
    [InlineData(-8, -8, 1928, 1088, "Chrome_WidgetWin_1", true, true, false)]
    [InlineData(0, 0, 1920, 1080, "Chrome_WidgetWin_1", false, false, true)]
    [InlineData(0, 0, 1920, 1040, "Not", true, true, false)]
    [InlineData(0, 0, 1920, 1080, "WorkerW", false, false, false)]
    [InlineData(1920, 0, 3840, 1080, "Oyun", false, false, false)]
    public void Tam_ekran(int l, int t, int r, int b, string sinif, bool zoom, bool baslik, bool sonuc) =>
        Assert.Equal(sonuc, TamEkran.Mi(new(l, t, r, b), Mon, sinif, zoom, baslik));

    [Fact]
    public void Pil_olaylari_bir_kez_gelir()
    {
        var p = new PilTakip();
        Assert.Equal(PilOlay.Yok, p.Guncelle(false, 22));
        Assert.Equal(PilOlay.Dusuk, p.Guncelle(false, 20));
        Assert.Equal(PilOlay.Yok, p.Guncelle(false, 19));
        Assert.Equal(PilOlay.SarjBasladi, p.Guncelle(true, 19));
        Assert.Equal(PilOlay.SarjKesildi, p.Guncelle(false, 25));
    }

    [Fact]
    public void Vurgu_canli_rengi_secer_ve_gri_kapakta_beyaza_doner()
    {
        byte[] kirmizi = [20, 20, 120, 255, 40, 40, 40, 255, 60, 60, 60, 255];
        var v = Vurgu.Bul(kirmizi); Assert.True(v.R > v.G && v.R > 200);
        var gri = Vurgu.Bul(new byte[] { 90, 90, 90, 255 }); Assert.Equal(235, gri.R);
        var lacivert = Vurgu.Bul(new byte[] { 120, 0, 0, 255 }); Assert.True(lacivert.G > 60 && lacivert.B > lacivert.R);
    }
}

public class AramaTests
{
    const string Ornek = """
    {"contents":{"x":[{"musicShelfRenderer":{"contents":[
     {"musicResponsiveListItemRenderer":{"playlistItemData":{"videoId":"_CgHTNuEUHc"},
      "thumbnail":{"musicThumbnailRenderer":{"thumbnail":{"thumbnails":[{"url":"https://a/60"},{"url":"https://a/120"}]}}},
      "flexColumns":[{"musicResponsiveListItemFlexColumnRenderer":{"text":{"runs":[{"text":"Kuzu Kuzu"}]}}},
       {"musicResponsiveListItemFlexColumnRenderer":{"text":{"runs":[{"text":"Tarkan"},{"text":" • "},{"text":"3:54"}]}}}]}},
     {"musicResponsiveListItemRenderer":{"flexColumns":[]}},
     {"musicResponsiveListItemRenderer":{"playlistItemData":{"videoId":"kotu&kimlik"},"flexColumns":[]}},
     {"musicResponsiveListItemRenderer":{"playlistItemData":{"videoId":"zfkzSJHKdhg"},
      "flexColumns":[{"musicResponsiveListItemFlexColumnRenderer":{"text":{"runs":[{"text":"Dudu"}]}}}]}}]}}]}}
    """;

    [Fact]
    public void Sonuclar_okunur_bozuk_satirlar_atlanir() => Assert.Equal(
        [new SarkiSonucu("_CgHTNuEUHc", "Kuzu Kuzu", "Tarkan • 3:54", "https://a/120"), new SarkiSonucu("zfkzSJHKdhg", "Dudu", "", null)],
        YtArama.Coz(Ornek, 4));

    [Fact] public void Sinir_uygulanir() => Assert.Single(YtArama.Coz(Ornek, 1));
    [Fact] public void Bos_yanit() => Assert.Empty(YtArama.Coz("{}", 4));

    [Fact]
    public void Adresler_kacirilir()
    {
        Assert.Throws<ArgumentException>(() => YtArama.CalmaAdresi("x\" --kotu"));
    }
}

public class ExcaliburTests
{
    static byte[] Y(ushort a0, ushort a1, params uint[] v)
    {
        var p = new byte[32]; BitConverter.TryWriteBytes(p.AsSpan(0), a0); BitConverter.TryWriteBytes(p.AsSpan(2), a1);
        for (var i = 0; i < v.Length; i++) BitConverter.TryWriteBytes(p.AsSpan(4 + i * 4), v[i]);
        return p;
    }

    [Theory, InlineData(GucModu.Performans, 0), InlineData(GucModu.Oyun, 1), InlineData(GucModu.Ofis, 2)]
    public void Mod_paketi(GucModu m, uint deger) => Assert.Equal(Y(0xFB00, 0x0300, deger), ExcaliburPaketi.ModYaz(m));

    [Fact]
    public void Taninmayan_deger_yazilmaz() => Assert.Throws<ArgumentOutOfRangeException>(() => ExcaliburPaketi.ModYaz((GucModu)3));

    [Fact]
    public void Yanitlar_denetlenir()
    {
        Assert.Equal(GucModu.Oyun, ExcaliburPaketi.ModCoz(Y(0xFA00, 0x0300, 1)));
        Assert.Null(ExcaliburPaketi.ModCoz(Y(0xFA00, 0x0300, 7)));
        Assert.Null(ExcaliburPaketi.ModCoz(Y(0xFA00, 0x0200, 1)));
        Assert.True(ExcaliburPaketi.BiosUygun(Y(0x010D, 0x0201, 49)));
        Assert.False(ExcaliburPaketi.BiosUygun(Y(261, 0x0201)));
        Assert.False(ExcaliburPaketi.BiosUygun(Y(0xFA00, 0x0201)));
        Assert.Equal(new Sicaklik(65, 58, 5133, 4418), ExcaliburPaketi.IsiCoz(Y(0xFA00, 0x0200, 65, 58, 5133, 4418)));
        Assert.Null(ExcaliburPaketi.IsiCoz(new byte[32]));
    }
}

public class AyarlarTests
{
    [Fact]
    public void Kaydet_yukle_ve_bozuk_dosya()
    {
        var d = Directory.CreateTempSubdirectory().FullName; var y = Path.Combine(d, "a", "x.json");
        new Ayarlar { Olcek = 9, GizlenecekUygulamalar = ["Game.exe", "game", " obs64 "] }.Kaydet(y);
        var a = Ayarlar.Yukle(y);
        Assert.Equal(1.5, a.Olcek); Assert.Equal(["Game", "obs64"], a.GizlenecekUygulamalar);
        File.WriteAllText(y, "{bozuk"); Assert.Equal(1, Ayarlar.Yukle(y).Olcek);
        Assert.Equal(1, Ayarlar.Yukle(Path.Combine(d, "yok.json")).Olcek);
    }
}

public class PanoTests
{
    [Fact]
    public void Tekrar_basa_gelir_ve_sinir_asilmaz()
    {
        var g = new PanoGecmisi();
        for (var i = 0; i < 30; i++) g.Ekle(PanoGecmisi.Metin("m" + i)!);
        Assert.Equal(PanoGecmisi.EnCok, g.Ogeler.Count);
        g.Ekle(PanoGecmisi.Metin("m15")!);
        Assert.Equal("m15", g.Ogeler[0].Ozet);
        Assert.Single(g.Ogeler, o => o.Ozet == "m15");
        for (var i = 0; i < 8; i++) g.Ekle(new(PanoTuru.Resim, "r:" + i, "", i));
        Assert.Equal([7, 6, 5, 4, 3], g.Ogeler.Where(o => o.Tur == PanoTuru.Resim).Select(o => (int)o.Icerik));
    }

    [Fact]
    public void Ozetler()
    {
        Assert.Null(PanoGecmisi.Metin(" \n ")); Assert.Null(PanoGecmisi.Dosyalar([]));
        var m = PanoGecmisi.Metin("bir\r\n\t iki")!;
        Assert.Equal("bir iki", m.Ozet); Assert.Equal("bir\r\n\t iki", m.Icerik);
        Assert.EndsWith("ve 1 dosya daha", PanoGecmisi.Dosyalar(["a.txt", "b"])!.Ozet);
    }
}

public class GizlilikTests
{
    [Fact]
    public void Kullanim_ve_ad()
    {
        Assert.True(Gizlilik.Kullaniliyor(5L, 0L));
        Assert.False(Gizlilik.Kullaniliyor(5L, 6L)); Assert.False(Gizlilik.Kullaniliyor(0L, 0L)); Assert.False(Gizlilik.Kullaniliyor(5L, null));
        Assert.Equal("Discord", Gizlilik.UygulamaAdi("C:#Users#x#AppData#Local#Discord#app-1.0.9#Discord.exe"));
        Assert.Equal("WindowsCamera", Gizlilik.UygulamaAdi("Microsoft.WindowsCamera_8wekyb3d8bbwe"));
    }
}

public class KlavyeIsigiTests
{
    [Fact]
    public void Paket()
    {
        uint A(byte[] p, int i) => BitConverter.ToUInt32(p, i);
        var p = ExcaliburPaketi.IsikYaz(IsikBolgesi.Klavye, IsikEtkisi.Sabit, 255, 128, 0, 1);
        Assert.Equal((0x0100FB00u, 6u, 0x12FF8000u), (A(p, 0), A(p, 4), A(p, 8)));
        Assert.Equal(0x32804000u, A(ExcaliburPaketi.IsikYaz(IsikBolgesi.Klavye, IsikEtkisi.Nefes, 255, 128, 0, 0.5), 8));
        Assert.Equal(0x61FF0080u, A(ExcaliburPaketi.IsikYaz(IsikBolgesi.Klavye, IsikEtkisi.Dongu, 255, 0, 128, 0.5), 8));
        Assert.Equal(0u, A(ExcaliburPaketi.IsikYaz(IsikBolgesi.Klavye, IsikEtkisi.Dongu, 255, 255, 255, 0), 8));
        Assert.Throws<ArgumentOutOfRangeException>(() => ExcaliburPaketi.IsikYaz((IsikBolgesi)0, IsikEtkisi.Sabit, 1, 1, 1, 1));
    }

    static uint[] Bolgeler(KlavyeProfili p, uint model, bool acik = true) => [.. p.Paketler(new(model), acik).Select(x => BitConverter.ToUInt32(x, 4))];
    static uint[] Veriler(KlavyeProfili p, uint model, bool acik = true) => [.. p.Paketler(new(model), acik).Select(x => BitConverter.ToUInt32(x, 8))];

    [Fact]
    public void Bolgeler_modele_gore()
    {
        var p = KlavyeProfili.Varsayilan(2, true);
        Assert.Equal(("#FF0000", "#00FF00", "#0000FF"), (p.A, p.B, p.C));
        p.Parlaklik = 1;
        Assert.Equal([5u, 4u, 3u], Bolgeler(p, 49)); Assert.Equal([0x12FF0000u, 0x1200FF00u, 0x120000FFu], Veriler(p, 49));
        Assert.Equal([5u, 4u, 3u, 7u], Bolgeler(p, 50));
        Assert.Equal([6u], Bolgeler(p, 61)); Assert.Equal([6u], Bolgeler(p, 0));
        Assert.All(Veriler(p, 50, false), v => Assert.Equal(0u, v));
        p.Etki = IsikEtkisi.Dinamik;
        Assert.Equal([7u, 7u, 7u, 1u], Veriler(p, 50).Select(v => v >> 28));
    }

    [Fact]
    public void Control_Center_kaydi()
    {
        var p = KlavyeProfili.Coz("0;12aabbcc;31112233;31445566;31778899")!;
        Assert.Equal(("#AABBCC", "#112233", "#445566", "#778899", IsikEtkisi.Nefes, 0.5), (p.Govde, p.A, p.B, p.C, p.Etki, p.Parlaklik));
        foreach (var kotu in new[] { null, "", "NULL", "1;2;3", "a;b;c;d;zz" }) Assert.Null(KlavyeProfili.Coz(kotu));
    }

    [Fact]
    public void Renk_secimi_ve_onarim()
    {
        var p = KlavyeProfili.Varsayilan(0, true);
        Assert.Equal(IsikEtkisi.Dongu, p.Etki);
        p.RenkYaz(IsikBolgesi.B, "#010203");
        Assert.Equal(("#FF0080", "#010203", "#FF0080", IsikEtkisi.Sabit), (p.A, p.B, p.C, p.Etki));
        var a = new Ayarlar { KlavyeProfil = 9, KlavyeProfilleri = [new() { A = "kötü", Etki = (IsikEtkisi)5, Parlaklik = double.NaN }, null!, new()] }.Duzelt();
        Assert.Empty(a.KlavyeProfilleri); Assert.Equal(3, a.KlavyeProfil);
        Assert.Equal(("#FFFFFF", IsikEtkisi.Sabit, 1.0), new KlavyeProfili { A = "kötü", Etki = (IsikEtkisi)5, Parlaklik = double.NaN }.Duzelt() is var d ? (d.A, d.Etki, d.Parlaklik) : default);
    }
}

public class RenkTests
{
    [Fact]
    public void Acik_renk_koyulur_koyu_renk_kalir()
    {
        Assert.Equal((0, 0, 0), Vurgu.Koyult(0, 0, 0)); Assert.Equal((20, 83, 45), Vurgu.Koyult(20, 83, 45));
        var (r, g, b) = Vurgu.Koyult(255, 255, 255); Assert.InRange(r, 90, 125); Assert.Equal(r, g); Assert.Equal(g, b);
    }

    [Fact]
    public void Eski_ayar_dosyasi_yeni_kisayola_gecer()
    {
        Assert.Equal("Alt+V", new Ayarlar { Kisayol = "Ctrl+Alt+Home" }.Duzelt().Kisayol);
        Assert.Equal("Ctrl+Alt+Home", new Ayarlar { Kisayol = "Ctrl+Alt+Home", Bicim = 3 }.Duzelt().Kisayol);
    }
}

public class YtGirisTests
{
    [Theory]
    [InlineData("https://accounts.google.com/v3/signin/rejected?x=1", true)]
    [InlineData("https://accounts.google.com/v3/signin/identifier", false)]
    [InlineData("https://ornek.com/signin/rejected", false)]
    [InlineData(null, false)]
    public void Google_reddi(string? adres, bool beklenen) => Assert.Equal(beklenen, YtArama.GirisReddi(adres));

    [Theory]
    [InlineData("LOGIN_INFO,SAPISID,PREF", true)]
    [InlineData("LOGIN_INFO,__Secure-3PAPISID", true)]
    [InlineData("LOGIN_INFO", false)]
    [InlineData("SAPISID,PREF", false)]
    [InlineData("VISITOR_INFO1_LIVE,YSC,PREF", false)]
    [InlineData("", false)]
    public void Kayitli_oturum(string cerezler, bool beklenen) => Assert.Equal(beklenen, YtArama.OturumKayitli(cerezler.Split(',')));
}

public class KullanimTests
{
    static byte[] Kayit(int acilis, uint odakMs, DateTime son)
    {
        var v = new byte[72];
        BitConverter.GetBytes(acilis).CopyTo(v, 4); BitConverter.GetBytes(odakMs).CopyTo(v, 12); BitConverter.GetBytes(son.ToFileTimeUtc()).CopyTo(v, 60);
        return v;
    }

    [Fact]
    public void Kayit_cozulur_ve_yakinda_kullanilan_one_gecer()
    {
        Assert.Equal(@"{6D809377}\Chrome.exe", Kullanim.AdCoz(@"{6Q809377}\Puebzr.rkr"));
        var simdi = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc);
        var yeni = Kullanim.Coz(Kayit(10, 600_000, simdi))!.Value;
        Assert.Equal((10, 10.0), (yeni.Acilis, yeni.Odak.TotalMinutes));
        Assert.Equal(40, yeni.Puan(simdi), 3);
        Assert.Equal(20, Kullanim.Coz(Kayit(10, 600_000, simdi.AddDays(-30)))!.Value.Puan(simdi), 3);
        Assert.Null(Kullanim.Coz(new byte[16])); Assert.Null(Kullanim.Coz(null));
        Assert.Null(Kullanim.Coz(new byte[72])!.Value.Son);
    }

    [Theory, InlineData(@"C:\Oyun\oyun.exe", true), InlineData(@"C:\Oyun\unins000.exe", false), InlineData(@"D:\Discord\Update.exe", false), InlineData("Microsoft.Windows.Explorer", false)]
    public void Yardimci_programlar_listelenmez(string yol, bool olur) => Assert.Equal(olur, Kullanim.Listelenir(yol));

    [Fact]
    public void Steam_oyunu_bulunur()
    {
        Assert.Equal((@"D:\Steam\steamapps", "Counter-Strike Global Offensive"), Kullanim.SteamOyunu(@"D:\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe"));
        Assert.Null(Kullanim.SteamOyunu(@"C:\Oyun\a.exe"));
        const string m = "\"AppState\"\n{\n\t\"appid\"\t\t\"730\"\n\t\"name\"\t\t\"Counter-Strike 2\"\n\t\"installdir\"\t\t\"Counter-Strike Global Offensive\"\n}";
        Assert.Equal(("730", "Counter-Strike 2"), (Kullanim.SteamDegeri(m, "appid"), Kullanim.SteamDegeri(m, "name")));
        Assert.Null(Kullanim.SteamDegeri(m, "yok"));
    }
}

public class BoyutTests
{
    [Theory, InlineData(0, "0 B"), InlineData(1536, "2 KB"), InlineData(9_856_614, "9,4 MB"), InlineData(511_000_000_000, "476 GB"), InlineData(1_099_511_627_776, "1 TB")]
    public void Yazilir(double b, string s) => Assert.Equal(s, Bicim.Boyut(b));
}

public class PanoResimTests
{
    [Theory, InlineData(@"C:\a\Foto.JPG", true), InlineData("b.webp", true), InlineData("rapor.docx", false), InlineData("png", false)]
    public void Resim_dosyasi_taninir(string yol, bool olur) => Assert.Equal(olur, PanoGecmisi.ResimDosyasi(yol));
}

public class GorevTests
{
    static uint Kok(uint no, params (uint No, uint Ust, string Yol, int Sn)[] s) =>
        Gorev.Kok(no, n => s.Where(x => x.No == n).Select(x => (Surec?)new Surec(x.No, x.Ust, x.Yol, DateTime.UnixEpoch.AddSeconds(x.Sn))).FirstOrDefault());

    [Fact]
    public void Asil_surec_bulunur()
    {
        (uint, uint, string, int) kabuk = (1, 0, @"C:\Windows\explorer.exe", 0), steam = (2, 1, @"C:\Steam\steam.exe", 1);
        Assert.Equal(2u, Kok(3, kabuk, steam, (3, 2, @"C:\Steam\bin\cef\steamwebhelper.exe", 2)));
        Assert.Equal(3u, Kok(3, kabuk, steam, (3, 2, @"C:\Steam\steamapps\common\CS\cs2.exe", 2)));      // Oyunu kapatmak Steam'i kapatmaz.
        Assert.Equal(2u, Kok(4, kabuk, (2, 1, @"C:\D\Discord.exe", 1), (3, 2, @"C:\D\Discord.exe", 2), (4, 3, @"C:\D\Discord.exe", 3)));
        Assert.Equal(3u, Kok(3, kabuk, (3, 1, @"C:\Windows\System32\cmd.exe", 2)));                       // Masaüstüne çıkılmaz.
        Assert.Equal(3u, Kok(3, (2, 1, @"C:\D\a.exe", 9), (3, 2, @"C:\D\b.exe", 2)));                    // Üst sürecin numarası yeniden verilmiş.
        Assert.Equal(3u, Kok(3, (3, 2, @"C:\D\b.exe", 2)));
        Assert.True(Gorev.PencereyiKapatYeter(@"C:\Windows\Explorer.EXE")); Assert.False(Gorev.PencereyiKapatYeter(@"C:\D\iexplorer.exe"));
    }

    [Theory, InlineData("\"C:\\A b\\a.exe\",-101", @"C:\A b\a.exe", -101), InlineData(@"C:\A,b\a.ico", @"C:\A,b\a.ico", 0), InlineData(@"C:\a.exe,2", @"C:\a.exe", 2)]
    public void Simge_yeri_ayrilir(string yer, string dosya, int sira) => Assert.Equal((dosya, sira), Kullanim.SimgeYeri(yer));

    [Fact] public void Bos_simge_yeri() { Assert.Null(Kullanim.SimgeYeri(",0")); Assert.Null(Kullanim.SimgeYeri(null)); }
}

public class BakimTests
{
    static readonly DateTime Simdi = new(2026, 12, 28);

    [Fact]
    public void Yeni_gelen_eski_tarihli_dosya_eski_sayilmaz()
    {
        Assert.True(Bakim.Eski(Simdi.AddDays(-8), Simdi.AddDays(-8), Simdi, Bakim.GeciciYasi));
        Assert.False(Bakim.Eski(Simdi.AddDays(-1), Simdi.AddDays(-900), Simdi, Bakim.GeciciYasi));
        Assert.False(Bakim.Eski(Simdi.AddDays(-900), Simdi.AddDays(-1), Simdi, Bakim.GeciciYasi));
    }

    [Fact]
    public void Acilis_kaydi()
    {
        Assert.True(Bakim.AcilisAcik(null)); Assert.True(Bakim.AcilisAcik([2, 0, 0])); Assert.True(Bakim.AcilisAcik([6, 0]));
        Assert.False(Bakim.AcilisAcik([3, 0, 0])); Assert.False(Bakim.AcilisAcik([7]));
        Assert.True(Bakim.MagazaAcik(2)); Assert.False(Bakim.MagazaAcik(1)); Assert.False(Bakim.MagazaAcik(0));
    }

    [Theory, InlineData("\"C:\\A b\\a.exe\" -x", @"C:\A b\a.exe"), InlineData(@"C:\Program Files\A b\a.EXE --y", @"C:\Program Files\A b\a.EXE"),
     InlineData(@"C:\a.exe.dir\b.exe -s", @"C:\a.exe.dir\b.exe"), InlineData("rundll32 x.dll,Y", "rundll32"), InlineData("\"C:\\a.exe", @"C:\a.exe")]
    public void Komuttan_yol(string komut, string yol) => Assert.Equal(yol, Bakim.KomutYolu(komut));

    [Theory, InlineData("Riot Vanguard", @"""C:\Program Files\Riot Vanguard\vgtray.exe""", AcilisOneri.Kilitli), InlineData("X", @"C:\Program Files\FACEIT AC\y.exe", AcilisOneri.Kilitli),
     InlineData("Steam", @"""C:\Program Files (x86)\Steam\steam.exe"" -silent", AcilisOneri.Kapatabilirsin), InlineData("OneDrive", @"C:\x\OneDrive.exe /background", AcilisOneri.SanaKalmis),
     InlineData("SecurityHealth", @"C:\Windows\system32\SecurityHealthSystray.exe", AcilisOneri.AcikKalsin), InlineData("Foo", @"C:\Users\discord\foo.exe", AcilisOneri.Bilinmiyor), InlineData("Kada", @"C:\Kada.exe", AcilisOneri.SanaKalmis)]
    public void Acilis_onerisi(string ad, string komut, AcilisOneri o) => Assert.Equal(o, Bakim.AcilisOnerisi(ad, komut).Oneri);

    [Theory, InlineData("C:", true), InlineData(@"C:\Users\a", true), InlineData(@"C:\Users\a\Desktop", true), InlineData(@"C:\Users\a\Downloads", false), InlineData(@"C:\Users\a\AppData\Local", true),
     InlineData(@"C:\Users\a\AppData\Local\Temp", false), InlineData(@"C:\Users\a\Desktop\OYUNLAR", true), InlineData(@"C:\Users\a\Desktop\OYUNLAR\X", false), InlineData(@"C:\Program Files (x86)\Steam\steamapps\common", true),
     InlineData(@"C:\Program Files (x86)\Steam\steamapps\common\CS", false), InlineData(@"D:\is\common", false)]
    public void Kapsayici(string yol, bool k) => Assert.Equal(k, KlasorHaritasi.Kapsayici(yol));

    [Theory, InlineData(@"C:\Program Files (x86)\Steam\steamapps\common\CS", KlasorTuru.Oyun), InlineData(@"C:\Users\a\Desktop\OYUNLAR\X", KlasorTuru.Oyun), InlineData(@"C:\Program Files\X", KlasorTuru.Program),
     InlineData(@"C:\Users\a\AppData\Roaming\X", KlasorTuru.ProgramVerisi), InlineData(@"C:\Users\a\Downloads", KlasorTuru.Klasor)]
    public void Tur(string yol, KlasorTuru t) => Assert.Equal(t, KlasorHaritasi.Tur(yol));

    [Fact]
    public void Windows_yalnizca_kokte_atlanir() { Assert.True(KlasorHaritasi.Atla("C:", "Windows")); Assert.False(KlasorHaritasi.Atla(@"C:\Users\a", "Windows")); }

    [Theory]
    [InlineData(false, 1, AgGuvenligi.Acik)]
    [InlineData(true, 10, AgGuvenligi.Acik)]
    [InlineData(true, 1, AgGuvenligi.Kurumsal)] // WEP: parola biçimi farklı, Windows'a bırakılır.
    [InlineData(true, 7, AgGuvenligi.Parola)]
    [InlineData(true, 9, AgGuvenligi.Parola)]
    [InlineData(true, 6, AgGuvenligi.Kurumsal)]
    public void Ag_guvenligi(bool guvenli, int d, AgGuvenligi beklenen) => Assert.Equal(beklenen, Kablosuz.Guvenlik(guvenli, d));

    [Theory]
    [InlineData("1234567", false)]
    [InlineData("12345678", true)]
    [InlineData("şifreşifre", false)]
    public void Ag_parolasi(string p, bool beklenen) => Assert.Equal(beklenen, Kablosuz.ParolaUygun(p));

    [Fact]
    public void Ag_profili_ozel_karakterleri_korur()
    {
        var x = System.Xml.Linq.XDocument.Parse(Kablosuz.ProfilXml("Ali & <Ev> ş", 7, 4, "a&b<c>\"12'"));
        string Al(string ad) => x.Descendants().First(e => e.Name.LocalName == ad).Value;
        Assert.Equal("Ali & <Ev> ş", Al("name"));
        Assert.Equal(Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes("Ali & <Ev> ş")), Al("hex"));
        Assert.Equal("a&b<c>\"12'", Al("keyMaterial"));
        Assert.Equal("WPA2PSK", Al("authentication"));
        Assert.DoesNotContain("sharedKey", Kablosuz.ProfilXml("Kafe", 1, 0, null));
    }

    [Fact]
    public void Ag_sirasi()
    {
        WifiAgi A(string ad, int s, bool b = false, string? p = null) => new(ad, s, AgGuvenligi.Parola, b, p, 7, 4);
        var l = Kablosuz.Sirala([A("zayıf", 10), A("güçlü", 90), A("kayıtlı", 20, p: "k"), A("ev", 50, true, "ev"), A("ev", 80), A("", 99)]);
        Assert.Equal(["ev", "kayıtlı", "güçlü", "zayıf"], l.Select(a => a.Ad));
        Assert.True(l[0] is { Bagli: true, Profil: "ev", Sinyal: 80 });
    }

    [Theory]
    [InlineData(4, 1, null, BtTuru.Ses)]
    [InlineData(2, 3, null, BtTuru.Telefon)]
    [InlineData(5, 0x10, null, BtTuru.Klavye)]
    [InlineData(5, 0x20, null, BtTuru.Fare)]
    [InlineData(5, 2, null, BtTuru.OyunKolu)]
    [InlineData(null, null, 0x3C2, BtTuru.Fare)]
    [InlineData(null, null, null, BtTuru.Diger)]
    public void Bluetooth_turu(int? s, int? a, int? g, BtTuru beklenen) => Assert.Equal(beklenen, Kablosuz.Tur(s, a, g));
}
