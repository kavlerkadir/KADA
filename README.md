# KADA

Windows ve Linux için Dynamic Island. Ekranın üst ortasında gizli durur; imleci oraya götürünce ya da kısayola basınca açılır.

[English below](#english)

![KADA](docs/kada.png)

## İndir

Hepsi [Releases](../../releases/latest) sayfasında. .NET ya da başka bir şey kurman gerekmez.

| Bilgisayar | Dosya |
|---|---|
| Windows 10 (1809 ve üstü) ve 11 | `KADA-Windows-x64.exe` |
| ARM işlemcili Windows | `KADA-Windows-arm64.exe` |
| Ubuntu, Debian, Mint, Pop!_OS | `KADA-Linux-x64.deb`, sonra `sudo apt install ./KADA-Linux-x64.deb` |
| Fedora, Arch, openSUSE ve diğerleri | `KADA-Linux-x64.tar.gz`: aç, içindeki `./kur.sh` dosyasını çalıştır |
| ARM işlemcili Linux | Aynı dosyaların `arm64` olanı |

Windows kurulumu dijital imzalı değil. "Windows kişisel bilgisayarınızı korudu" uyarısı çıkarsa **Ek bilgi > Yine de çalıştır** de. İstersen indirdiğin dosyayı `SHA256SUMS` ile karşılaştır.

KADA ilk açılışta kendini oturumla birlikte başlayacak şekilde ayarlar; ayarlardan kapatabilirsin.

## Neler var

| | Windows | Linux |
|---|---|---|
| Ses, ses çıkışı, mikrofon, Wi-Fi, Bluetooth, parlaklık | ✓ | ✓ |
| Çalan şarkı: kapak, sarma, ileri, geri | ✓ | ✓ |
| Şarkı arama: YouTube Music, Spotify, Apple Music, Deezer, SoundCloud, TIDAL | ✓ | ✓ |
| Yazarken arama, şarkı sırası | ✓ | ✓ |
| Yalnızca şarkının sesini değiştiren kısayollar | ✓ | ✓ (Wayland'da komutla) |
| Açık pencereler, sık kullanılanlar | ✓ | ✓ (Wayland'da kısıtlı) |
| Pano geçmişi, dosya rafı, sürükle bırak | ✓ | ✓ |
| İşlemci, ekran kartı, bellek, disk, ağ | ✓ | ✓ |
| Güç modu: tasarruf, dengeli, performans | ✓ | ✓ |
| Klavye ışığı | Modele göre, aşağıda | Çekirdeğin tanıdığı klavyelerde |
| Claude, ChatGPT ya da Gemini'ye soru sorma | ✓ | ✓ |
| Ekran görüntüsü | ✓ | ✓ |
| Tam ekran oyun ve videoda gizlenme | ✓ | ✓ (Wayland'da kısıtlı) |
| Gereksiz dosya taraması (yalnızca gösterir, silmez) | ✓ | yok |

**Kısayol:** Alt+V (ayarlardan değişir). Wayland'da uygulamalar kendileri kısayol alamaz; sistem ayarlarındaki klavye kısayollarına `kada --ac` komutunu ekle.

**Linux'ta ses ayarı** için `pactl` gerekir (`pulseaudio-utils` ya da `libpulse` paketi). Çoğu dağıtımda hazır gelir.

## Müzik

Ayarlarda ya da ilk aramada kullandığın uygulamayı seç. Her uygulama dışarıdan farklı şeylere izin veriyor:

Yazarken sonuçlar kendiliğinden gelir, Enter gerekmez. Sonucun yanındaki **+** şarkıyı sıraya ekler; şarkı bitince sıradaki başlar.

| Uygulama | Şarkı arayınca | Sıra |
|---|---|---|
| YouTube Music | Sonuçlar KADA'da çıkar. Windows'ta şarkı KADA'nın içinde çalar, Linux'ta tarayıcıda açılır | Var. Eklediklerin bitince YouTube benzer şarkılarla sürdürür |
| Spotify, bağlı (Premium gerekir) | Sonuçlar KADA'da çıkar ve şarkı Spotify'da hemen çalar | Var, Spotify'ın kendi sırası. Eklenen şarkı buradan çıkarılamaz |
| Spotify, bağlı değil | Öneriler KADA'da çıkar, seçtiğin şarkı Spotify'ın aramasında açılır | Yok |
| Deezer | Sonuçlar KADA'da çıkar, seçtiğin şarkı Deezer'da açılır | Var, sırayı KADA tutar ve sonraki şarkıyı açar |
| Apple Music | Sonuçlar KADA'da çıkar, seçtiğin şarkının sayfası açılır, oynat'a sen basarsın | Var, ama her şarkıda oynat'a sen basarsın |
| SoundCloud, TIDAL | Öneriler KADA'da çıkar, seçtiğin şarkı uygulamanın aramasında açılır | Yok, bu uygulamalar izin vermiyor |
| Diğer | Arama kapalı; şarkıyı gösterme, durdurma ve ses kısayolları yine çalışır | Yok |

**Spotify'ı bağlamak:** Spotify her uygulamayı en çok 5 kişiyle sınırladığı için herkes kendi kimliğini alır.

1. [Spotify geliştirici sayfasında](https://developer.spotify.com/dashboard) bir uygulama oluştur (Create app) ve Web API'yi işaretle.
2. Redirect URI olarak `http://127.0.0.1:43217/callback` yaz.
3. Client ID'yi KADA ayarlarına yapıştırıp **Spotify'a bağlan** de. Client secret gerekmez.

**Şarkı kısayolları:** Ayarlardan şarkıyı kısma, açma, belli bir seviyeye getirme, durdurma, sonraki ve önceki için kendi tuşlarını ata. Oyundayken de çalışırlar ve yalnızca şarkıyı çalan uygulamayı etkilerler: genel ses ve oyunun sesi değişmez. Şarkı tarayıcıda çalıyorsa tarayıcının tamamının sesi değişir.

Wayland'da sistem ayarlarındaki klavye kısayollarına şu komutları ekle: `kada --sarki-kis`, `kada --sarki-ac`, `kada --sarki-seviye 20`, `kada --sarki-durdur`, `kada --sarki-sonraki`, `kada --sarki-onceki`.

## Güç modu ve klavye ışığı

Mod ve klavye bölümleri her bilgisayarda görünür. KADA modeli kendisi tanır; ışığa ulaşamadığı klavyede nedenini söyler, üreticinin uygulamasını ya da Windows'un ışık sayfasını açar.

Windows'ta mod düğmeleri her markada Windows'un güç modunu değiştirir. Aşağıdakilerde fazlası var:

| Windows bilgisayarı | Üreticinin fan profili | Klavye ışığı | İzin |
|---|---|---|---|
| Casper Excalibur | Var | Renk, efekt, bölge, parlaklık | Bir kez, isteğe bağlı |
| ASUS (ROG, TUF, Zenbook...) | Var | Parlaklık | Gerekmez |
| Game Garaj Slayer ve ITE 8291 klavyeli benzer gövdeler | Bazı modellerde | Renk ve parlaklık | Işık için gerekmez |
| Lenovo Legion, LOQ, IdeaPad Gaming | Var | Dört bölgeli klavyelerde renk, beyaz ışıklılarda parlaklık | Bir kez |
| HP OMEN, Victus | Tanınan modellerde | Açma, kapama; bazılarında renk | Bir kez |
| Acer Nitro, Predator | Var | Dört bölgeli klavyelerde renk ve parlaklık | Bir kez |
| MSI | Tanınan modellerde | Parlaklık | Bir kez |
| Dell G serisi, Alienware | Var | Yok | Bir kez |
| Clevo ve Uniwill gövdeliler (Monster gibi) | Bazı modellerde | Renk ve parlaklık | Bir kez |
| Diğerleri | Yok | Yok, yol gösterir | Gerekmez |

**Bu listeden yalnızca Casper Excalibur'un komutları gerçek bir bilgisayarda kullanıldı.** Diğerleri açık belgelere göre yazıldı ve gerçek cihazda denenmedi. KADA önce okuyarak tanır; beklediği yanıtı almazsa donanıma hiçbir şey yazmaz. Sorun görürsen modelini yazarak Issues sayfasından bildir.

"Bir kez" yazanlarda Mod ya da Klavye ışığı sayfasındaki **İzin ver** düğmesi Windows'un yönetici onayını ister ve `Program Files\Kada` klasörüne küçük bir yardımcı kurar; KADA'yı kaldırınca o da silinir. KADA hiçbir markada sürücü kurmaz.

Linux'ta her markada sistemin güç modu (`power-profiles-daemon` ya da `tuned-ppd`) ve çekirdeğin tanıdığı klavyelerde parlaklık değişir.

## Yapay zekâ

Sekmede Claude, ChatGPT ya da Gemini'yi seç ve o hizmetten aldığın API anahtarını bir kez yapıştır. Aylık Claude ya da ChatGPT aboneliği API anahtarı yerine geçmez; kullanım, anahtarın ait olduğu hesaptan ayrıca ücretlendirilir.

- Anahtar yalnızca senin bilgisayarında durur: Windows'ta Windows'un kendi şifrelemesiyle, Linux'ta yalnızca senin hesabının okuyabildiği bir dosyada.
- Soruların doğrudan seçtiğin hizmete gider, arada başka sunucu yoktur.
- Claude ve ChatGPT gerektiğinde web'de arar ve kaynağı gösterir. Gemini burada web'de aramaz.
- Claude Opus 5.6, Anthropic'in 30 günlük veri saklama koşuluyla çalışır. Sıfır veri saklama kullanan kurumlar ayarlardan başka model seçmelidir.

## Gizlilik

KADA veri toplamaz. İnternete yalnızca şarkı ararken (seçtiğin müzik uygulamasının hizmetine), şarkı kapağı yüklerken, Spotify bağlantısını kullanırken ve yapay zekâya soru sorunca çıkar. Spotify girişi tarayıcında, Spotify'ın sayfasında yapılır; KADA şifreni görmez. Pano geçmişi bellekte durur, kapanınca silinir. Oyunlara kod enjekte etmez, klavye ya da fare dinleyicisi ve sürücü kurmaz.

Ayarlar: Windows'ta `%APPDATA%\Kada`, Linux'ta `~/.config/Kada`.

## Kaldırma

Windows'ta Ayarlar > Uygulamalar, `.deb` için `sudo apt remove kada`, `tar.gz` için `~/.local/share/kada/kaldir.sh`.

## Kaynaktan derleme

.NET 10 SDK gerekir. Windows kurulumu için NSIS, `.deb` için `dpkg-deb` da gerekir. Betik Linux'ta çalışır ve Windows paketlerini de üretir.

```sh
./derle.sh                # testler ve bütün paketler
./derle.sh windows x64    # yalnızca biri
./derle.sh linux x64
```

- `src/Kada`: Windows uygulaması (WPF). `Core` ve `Ortak` klasörleri iki sistemde ortaktır
- `src/Kada.Linux`: Linux uygulaması (Avalonia)
- `src/KadaMod`: fan profili ve klavye ışığı için izin verilirse kurulan yardımcı
- `tests/Kada.Tests`: testler

Releases sayfasında `v1.2.0` gibi bir etiketle sürüm açılınca GitHub Actions paketleri derler ve o sürüme ekler. Etiket, `src/Kada/Kada.csproj` içindeki sürümle aynı olmalı.

## English

A Dynamic Island for Windows and Linux. It stays hidden at the top of the screen until you point at it or press Alt+V. It has quick settings, music with search for YouTube Music, Spotify, Apple Music, Deezer, SoundCloud and TIDAL, results as you type, a song queue, hotkeys that change only the song's volume, power modes on every PC, vendor fan profiles and keyboard backlight on supported models (only Casper Excalibur has been used on real hardware, the rest is untested), open windows, clipboard history, a file shelf, system info, and an AI tab that works with your own Claude, ChatGPT or Gemini API key. The interface is in Turkish for now.

- **Windows 10 (1809+) and 11:** run `KADA-Windows-x64.exe`. It is not code signed, so SmartScreen may ask you to choose *More info > Run anyway*.
- **Ubuntu, Debian, Mint:** `sudo apt install ./KADA-Linux-x64.deb`
- **Other Linux:** unpack `KADA-Linux-x64.tar.gz` and run `./kur.sh` (no root needed).
- **Wayland:** bind `kada --ac` to a key in your system settings. For the song, bind `kada --sarki-kis` (quieter), `--sarki-ac` (louder), `--sarki-seviye 20` (set level) or `--sarki-durdur` (pause). Only some windows can be listed there.

KADA collects no data. API keys stay on your computer and questions go straight to the service you picked.

## Lisans / Licence

[MIT](LICENSE). Kullanılan bileşenler / Components: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Claude, ChatGPT, Gemini, YouTube Music, Spotify, Apple Music, Deezer, SoundCloud, TIDAL, Windows, ASUS, Lenovo, HP, Acer, MSI, Dell, Dynamic Island ve Excalibur kendi sahiplerinin markalarıdır. KADA bu şirketlerle bağlantılı değildir. / KADA is not affiliated with any of these companies.
