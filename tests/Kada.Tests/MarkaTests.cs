using Xunit;
using Kada.Core;
using Kada.Services;

namespace Kada.Tests;

public class MarkaTests
{
    static string Hex(byte[] b) => Convert.ToHexString(b);

    [Fact]
    public void Ite_sabit_renk_ve_kapatma()
    {
        var p = ItePaketi.Yaz(4, new(0x11, 0x22, 0x33));
        Assert.Equal(8, p.Length);
        Assert.All(p, x => Assert.Equal(9, x.Length));
        Assert.Equal("001400011122330000", Hex(p[0])); Assert.Equal("001400071122330000", Hex(p[6]));
        Assert.Equal("000802010332080000", Hex(p[7]));
        Assert.Equal("000801000000000000", Hex(Assert.Single(ItePaketi.Yaz(0, Renk.Beyaz))));
        Assert.Throws<ArgumentOutOfRangeException>(() => ItePaketi.Yaz(5, Renk.Beyaz));
    }

    [Fact]
    public void Uniwill_yalnizca_taninan_kartta_mod_yazar()
    {
        Assert.True(UniwillPaketi.ModVar("POLARIS1701I2060")); Assert.False(UniwillPaketi.ModVar("polaris1701i2060")); Assert.False(UniwillPaketi.ModVar(""));
        foreach (var m in Enum.GetValues<GucModu>()) Assert.Equal(m, UniwillPaketi.ModCoz(UniwillPaketi.ModBaytlari(0xFF, m)));
        Assert.Equal(0x4F, UniwillPaketi.ModBaytlari(0xFF, GucModu.Oyun)); // Diğer bitlere dokunulmaz.
        Assert.Equal((byte)0x75, UniwillPaketi.IsikBayti(0xE5, 3)); Assert.Equal(3, UniwillPaketi.IsikKademesi(0x75));
        Assert.Null(UniwillPaketi.Deger(0xFEFEFEFE));
        Assert.Equal([1, 1, 1], UniwillPaketi.RenkBaytlari(new(0, 0, 0))); Assert.Equal([50, 0, 25], UniwillPaketi.RenkBaytlari(new(255, 0, 128)));
        Assert.Equal((0, false), UniwillPaketi.IsikTuru(0, 0xFF));
    }

    [Fact]
    public void Clevo()
    {
        Assert.Equal((false, false), ClevoPaketi.Tur(0)); Assert.Equal((false, false), ClevoPaketi.Tur(0xFFFFFFFF)); Assert.Equal((false, true), ClevoPaketi.Tur(0x00400000));
        Assert.Equal([0xF0331122, 0xF1331122, 0xF2331122], ClevoPaketi.Renkler(new(0x11, 0x22, 0x33)));
        Assert.Equal(0xF40000FF, ClevoPaketi.Parlaklik(4));
    }

    [Fact]
    public void Lenovo()
    {
        var p = LenovoPaketi.RenkliYaz(2, new(1, 2, 3));
        Assert.Equal("CC16010102" + "010203010203010203010203", Hex(p)[..34]); Assert.Equal(33, p.Length);
        Assert.Equal(0, LenovoPaketi.RenkliYaz(0, Renk.Beyaz)[2]);
        Assert.Equal(0, LenovoPaketi.BeyazEnParlak(4)); Assert.Equal(2, LenovoPaketi.BeyazEnParlak(5)); Assert.Equal(0, LenovoPaketi.BeyazEnParlak(0xFFFFFFFF));
        Assert.Throws<ArgumentOutOfRangeException>(() => LenovoPaketi.BeyazYaz(5, 3));
        foreach (var m in Enum.GetValues<GucModu>()) Assert.Equal(m, LenovoPaketi.ModCoz(LenovoPaketi.Mod(m)));
        Assert.Null(LenovoPaketi.ModCoz(255));
    }

    [Fact]
    public void Hp_bilinmeyen_kartta_mod_yok()
    {
        Assert.Null(HpPaketi.Mod("FFFF", 1, GucModu.Performans)); Assert.Null(HpPaketi.Mod("8A15", 1, GucModu.Oyun)); Assert.Null(HpPaketi.Mod("8A43", 7, GucModu.Oyun));
        Assert.Equal((byte)0x31, HpPaketi.Mod("8A43", 1, GucModu.Performans)); Assert.Equal((byte)3, HpPaketi.Mod("8A25", 9, GucModu.Ofis));
        var t = new byte[128]; t[0] = 3; t[24] = 9; t[37] = 9;
        var y = HpPaketi.RenkTablosu(t, new(1, 2, 3))!;
        Assert.Equal("09" + "010203010203010203010203" + "09", Hex(y[24..38]));
        Assert.Null(HpPaketi.RenkTablosu(new byte[4], Renk.Beyaz)); t[0] = 200; Assert.Null(HpPaketi.RenkTablosu(t, Renk.Beyaz));
    }

    [Fact]
    public void Acer_ve_Dell_yalnizca_desteklenen_profili_yazar()
    {
        Assert.Equal((byte)4, AcerPaketi.Mod(0b110011, GucModu.Performans)); Assert.Equal((byte)5, AcerPaketi.Mod(0b100011, GucModu.Performans));
        Assert.Null(AcerPaketi.Mod(0b000010, GucModu.Performans)); Assert.Equal((byte)6, AcerPaketi.Mod(0b1000000, GucModu.Ofis));
        Assert.Null(AcerPaketi.Deger(0x0101)); Assert.Equal((byte)1, AcerPaketi.Deger(0x0100));
        Assert.Null(DellPaketi.Mod([0xA0], GucModu.Performans)); Assert.Equal((byte)0xA1, DellPaketi.Mod([0xA0, 0xA1, 0xA3], GucModu.Performans));
        Assert.Equal((5, 4), DellPaketi.Profiller(0x04010202)); Assert.Equal((0, 0), DellPaketi.Profiller(0xFF010202));
    }

    [Fact]
    public void Msi_yalnizca_taninan_surumde()
    {
        Assert.Equal((byte)0xD2, MsiPaketi.Bul("1582EMS1.107")!.Value.Mod); Assert.Null(MsiPaketi.Bul("9999EMS1.107")); Assert.Null(MsiPaketi.Bul("1582EMS1"));
        Assert.Null(MsiPaketi.Kademe(0x10)); Assert.Equal(3, MsiPaketi.Kademe(0x83));
    }

    [Theory]
    [InlineData("5 oku")] [InlineData("5 mod 2")] [InlineData("5 isik 3 00FF7F")]
    public void Istek_gidip_gelir(string s) => Assert.Equal(s, MarkaIstegi.Coz(s)!.Value.ToString());

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("5")] [InlineData("-5 oku")] [InlineData("5 mod 3")] [InlineData("5 mod 02")] [InlineData("5 isik 5 FFFFFF")] [InlineData("5 isik 1 FFFFF")]
    [InlineData("5 isik 1 GGGGGG")] [InlineData("5 oku & calc")] [InlineData("5  oku")] [InlineData("5 isik 1 FFFFFF FFFFFF FFFFFF FFFFFF FFFFFF")]
    public void Bozuk_istek_reddedilir(string? s) => Assert.Null(MarkaIstegi.Coz(s));
}

public class SiraTests
{
    static readonly SarkiSonucu A = new("aaaaaaaaaaa", "A", "", null), B = new("bbbbbbbbbbb", "B", "", null), C = new("ccccccccccc", "C", "", null);
    static TimeSpan Sn(double s) => TimeSpan.FromSeconds(s);

    [Fact]
    public void Sira_ve_atlama()
    {
        var s = new SarkiSirasi();
        Assert.Null(s.Sonraki());
        s.Ekle(A); s.Ekle(B); s.Ekle(C); s.Ekle(A);
        Assert.Equal(B, s.Atla(B)); Assert.Equal([C, A], s.Liste);
        s.Sil(C); Assert.Equal(A, s.Sonraki()); Assert.True(s.Bos);
        for (var i = 0; i < SarkiSirasi.EnFazla; i++) Assert.True(s.Ekle(A));
        Assert.False(s.Ekle(A));
    }

    [Theory] [InlineData("1", false, 199.5)] [InlineData("2", true, 0)] [InlineData("1", true, 0.5)] [InlineData(null, false, 0)]
    public void Sarki_bitince_bir_kez_haber_verir(string? parca, bool caliyor, double konum)
    {
        var s = new SarkiSirasi();
        Assert.False(s.Bitti("1", true, Sn(100), Sn(200))); Assert.False(s.Bitti("1", true, Sn(199), Sn(200)));
        Assert.True(s.Bitti(parca, caliyor, Sn(konum), Sn(200)));
        Assert.False(s.Bitti(parca, caliyor, Sn(konum), Sn(200)));
    }

    [Fact]
    public void Ortada_durdurmak_ya_da_degistirmek_bitis_sayilmaz()
    {
        var s = new SarkiSirasi();
        s.Bitti("1", true, Sn(100), Sn(200));
        Assert.False(s.Bitti("1", false, Sn(101), Sn(200))); Assert.False(s.Bitti("1", true, Sn(101), Sn(200))); Assert.False(s.Bitti("2", true, Sn(0), Sn(200)));
        Assert.False(s.Bitti("3", true, Sn(50), TimeSpan.Zero)); Assert.False(s.Bitti("4", true, Sn(0), TimeSpan.Zero)); // Süresi bilinmeyen yayın
    }

    [Fact]
    public void Yt_sirasi()
    {
        var e = System.Text.Json.JsonDocument.Parse("""[{"n":3,"id":"dQw4w9WgXcQ","b":"Ad","a":"S","s":"3:33","k":"https://i/x","e":true},{"n":4,"id":"kotu","b":"X"},{"n":5,"id":"aaaaaaaaaaa","b":"Y","k":"http://i"}]""").RootElement;
        var (sira, eklenen) = YtSira.Coz(e);
        Assert.Equal([new(3, new("dQw4w9WgXcQ", "Ad", "S • 3:33", "https://i/x")), new(5, new("aaaaaaaaaaa", "Y", "", null))], sira);
        Assert.Equal(["dQw4w9WgXcQ"], eklenen);
        Assert.Throws<ArgumentException>(() => YtSira.Gec(1, "');alert(1)//")); Assert.Throws<ArgumentException>(() => YtSira.Ekle(["x"])); Assert.Throws<ArgumentException>(() => YtSira.Ekle([]));
        Assert.Contains("list=RDAMVMdQw4w9WgXcQ", YtArama.CalmaAdresi("dQw4w9WgXcQ"));
    }

    [Fact]
    public void Spotify_sirasi()
    {
        const string id = "4uLU6hMCjMI75M1A2tKUQC";
        var j = "{\"currently_playing\":null,\"queue\":[{\"id\":\"" + id + "\",\"name\":\"Ad\",\"type\":\"track\",\"duration_ms\":61000,\"artists\":[{\"name\":\"S\"}],\"album\":{\"name\":\"Al\",\"uri\":\"spotify:album:" + id + "\",\"images\":[]}},null]}";
        var s = Assert.Single(SpotifyCevap.Sira(j));
        Assert.Equal((id, "Ad"), (s.Kimlik, s.Baslik));
        Assert.Empty(SpotifyCevap.Sira("{}")); Assert.False(SpotifyCevap.AlbumGecerli("spotify:album:x")); Assert.True(SpotifyCevap.AlbumGecerli("spotify:album:" + id));
    }
}
