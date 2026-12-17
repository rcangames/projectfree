# Project Free – Steam Entegrasyonu

Bu belge, Steam algılama modülünü ve Aşama 3'te eklenen herkese açık Steam mağaza API'siyle AppID arama özelliğini anlatır. Modül `src/ProjectFree.Steam` projesindedir; yerel, salt okunur verileri ve herkese açık mağaza verilerini kullanır.

## 1. Kapsam

**Bu sürümde var:**

- Steam kurulum klasörünü otomatik algılama.
- Kayıtlı son yolu öncelikli deneme.
- Kütüphane klasörlerini `libraryfolders.vdf` üzerinden bulma.
- Her kütüphanenin erişilebilirliğini ve listelenen uygulama sayısını raporlama.
- Steam istemcisinin çalışıp çalışmadığını kontrol etme.
- Anlamlı hata durumları ve günlükleme.
- AppID ile oyun arama ve oyun bilgisi (herkese açık Steam mağaza API'si, SQLite önbelleği ve çevrimdışı gösterim) – Aşama 3.

**Bu sürümde yok:**

- Steam hesabı, oturum açma, Steam Guard, çerez veya belirteç çıkarma.
- Yüklü oyun listesi (`appmanifest_*.acf`) – bu sürümde `ProjectFree.Library` modülünde kısmen vardır (bkz. bölüm 8).
- İndirme başlatma, duraklatma, hız sınırı – Aşama 5.
- Doğrulama, onarma, yedekleme – Aşama 6.
- Depot/manifest indirme veya oluşturma – yasak kapsamdadır, hiçbir aşamada yapılmayacaktır.

## 2. Algılama sırası

`CompositeSteamInstallationLocator` adayları şu sırayla dener:

1. **Kayıtlı konum (`preferred`):** Son başarılı algılamanın yolu (SQLite `steam.last_path`).
2. **Ortam değişkeni (`environment`):** `PROJECTFREE_STEAM_PATH`.
3. **Windows Kayıt Defteri (`registry`):**
   - `HKCU\Software\Valve\Steam` → `SteamPath`
   - `HKLM\SOFTWARE\WOW6432Node\Valve\Steam` → `InstallPath` (64-bit ve 32-bit kayıt defteri görünümü)
   - `HKLM\SOFTWARE\Valve\Steam` → `InstallPath` (64-bit görünüm)
4. **Standart klasörler (`default_path`):** `%ProgramFiles(x86)%\Steam`, `%ProgramFiles%\Steam`, `%SystemDrive%\Steam`.

Kurallar:

- Aday yolu `SteamPathValidator` ile doğrulanır. Göreli yollar ve `..` içeren yollar sessizce atlanır (yalnızca hata ayıklama günlüğüne yazılır).
- Aday klasörde `steam.exe` dosyası yoksa aday kabul edilmez.
- Aynı normalize yol ikinci kez denenmez.
- Bir sağlayıcı hata verirse günlüğe uyarı yazılır, diğer sağlayıcılar denenmeye devam eder.
- Hiçbir aday geçerli değilse `null` döner; bu "Steam yok" anlamına gelir ve arayüzde açık bir mesajla gösterilir.

Kayıt defteri sağlayıcısı Windows dışında hiçbir sorgu yapmaz. Tüm okumalar salt okunurdur.

## 3. Kurulum doğrulaması ve hata durumları

`SteamDetectionService` aday bulunduktan sonra `<kurulum>\steamapps` klasörünün varlığını kontrol eder. Sonuçlar:

| Durum | Anlamı | Arayüz mesajı |
| --- | --- | --- |
| `Found` | `steam.exe` ve `steamapps` mevcut, kütüphaneler okundu | Kurulum ayrıntıları ve kütüphaneler gösterilir |
| `NotFound` | Geçerli aday yok | "Steam kurulumu bulunamadı" ve üç adımlı yardım |
| `Error` / `InvalidInstallation` | `steam.exe` var ama `steamapps` yok | Kurulumun geçersiz olduğu açıklanır |
| `Error` / `AccessDenied` | `UnauthorizedAccessException` | Erişim reddedildi mesajı |
| `Error` / `Unexpected` | G/Ç veya beklenmeyen hata | Genel hata mesajı; ayrıntı günlükte |

`Process.GetProcessesByName("steam")` bir hata verirse algılama başarısız sayılmaz; istemci "çalışmıyor" olarak raporlanır ve uyarı günlüğe yazılır.

Algılama sonucu ne olursa olsun `operations` tablosuna bir kayıt denenir (`steam.detection.found`, `steam.detection.not_found`, `steam.detection.error`). Başarılı algılamada ayrıntı olarak yalnızca kaynak adı (`registry`, `environment`, `preferred`, `default_path`) yazılır; dosya yolu yazılmaz. Geçmiş yazma başarısız olursa algılama sonucu yine de döndürülür.

## 4. Kütüphane klasörleri

`SteamLibraryReader.ReadLibrariesAsync(installPath)`:

1. Kurulum klasörünü listeye ekler (uygulama sayısı 0).
2. `<kurulum>\steamapps\libraryfolders.vdf` varsa ve 1 MiB'tan küçükse okur.
3. `LibraryFoldersParser` güncel biçimi ve eski biçimi ayrıştırır:

```text
"libraryfolders"
{
    "0"
    {
        "path"  "C:\\Program Files (x86)\\Steam"
        "label" ""
        "apps" { "228980" "Steamworks Common Redistributables" }
    }
    "1" { "path" "D:\\SteamLibrary" }
}
```

Eski biçim:

```text
"libraryfolders"
{
    "0" "C:\\Steam"
    "1" "D:\\SteamLibrary"
}
```

4. Her yol `SteamPathValidator` ile doğrulanır; geçersiz yollar atlanır. Yinelenen yollar (büyük/küçük harf duyarsız) birleştirilir; kurulum klasörüyle aynı olan girdinin uygulama sayısı korunur.
5. En fazla 128 kütüphane döndürülür.
6. Her kütüphane için `<yol>\steamapps` klasörünün varlığına bakılır. Erişilemiyorsa `IsAccessible=false` olur; arayüz bunu "Erişilemiyor" olarak işaretler ve taşınmış olabileceğini söyler.

VDF ayrıştırılamazsa uyarı günlüğe yazılır ve yalnızca kurulum klasörü döndürülür.

## 5. Süreç durumu

`SystemSteamProcessProbe`, `Process.GetProcessesByName("steam")` çağrısını yapar. Süreç adı Windows'ta `steam.exe` olduğundan uzantısız `steam` kullanılır. Listelenen tüm `Process` nesneleri serbest bırakılır. Bu yöntem yalnızca "çalışıyor / çalışmıyor" bilgisini verir; Steam hesabının oturum açıp açmadığını göstermez.

## 6. Güvenlik sınırları

- Steam kurulumuna, kayıt defterine, `loginusers.vdf`, `config.vdf` veya `ssfn*` dosyalarına yazma yapılmaz.
- Kullanıcıdan Steam şifresi veya Steam Guard kodu istenmez. Bu sürümde hesap oturumu açılmaz.
- Lua dosyaları çalıştırılmaz; `libraryfolders.vdf` yalnızca veri olarak okunur.
- Yetkisiz manifest/depot indirme, lisans atlatma veya DRM kaldırma yoktur ve eklenmeyecektir.
- AppID arama yalnızca herkese açık Steam mağaza verilerini kullanır: sabit `https://store.steampowered.com/api/appdetails` adresi, yönlendirme yok, çerez yok, Steam hesabı veya API anahtarı yok. Sahiplik bilgisi istenmez, çıkarılmaz ve gösterilmez; sonuç ekranında "Sahiplik durumu: doğrulanmadı" etiketi bulunur.
- Mağaza API'si yanıtı güvenilmeyen veri olarak işlenir: 1 MiB boyut sınırı, JSON derinlik sınırı, AppID eşleşmesi, HTML temizleme, metin/liste sınırları ve yalnızca HTTPS `steamstatic.com` görselleri.
- Yerel depot manifestleri güvenilmeyen veri olarak ayrıştırılır: 16 MiB ham / 64 MiB açılmış sınır, tek ZIP girdisi, 200.000 dosya sınırı, katı UTF-8, güvenli göreli yol zorunluluğu ve kimlik eşleşmesi. Şifreli dosya adları için depot anahtarı istenmez; eski Steam3 v4 biçimi desteklenmez. Dosya doğrulaması salt okunurdur ve sembolik bağlantıları izlemez.

## 7. Test durumu

### Otomatik ve çalıştırılmış (simülasyon)

- `VdfParserTests`: iç içe bloklar, kaçış dizileri, yorumlar, bozuk girdi, boyut/derinlik sınırları.
- `LibraryFoldersParserTests`: güncel/eski biçim, geçersiz yolların atılması, yinelenenlerin birleştirilmesi, 128 sınırı.
- `SteamLibraryReaderTests`: gerçek geçici klasörlerle erişilebilirlik, uygulama sayısı, bozuk/eksik VDF.
- `SteamDetectionServiceTests`: bulundu, bulunamadı, geçersiz kurulum, erişim reddi, G/Ç hatası, süreç yoklayıcı hatası, işlem Deposu hatası, iptal.
- `CompositeSteamInstallationLocatorTests`: öncelik sırası, geçersiz adaylar, sağlayıcı hatası.
- `SimulatedSteamDetectionTests` (entegrasyon): geçici sahte Steam klasörü, gerçek VDF, SQLite işlem geçmişi ve gerçek `CompositeSteamInstallationLocator` ile uçtan uca algılama.
- `SteamStoreApiClientTests`, `StoreGameServiceTests`, `StoreSearchViewModelTests`: gerçek API kullanmadan sahte HTTP yanıtlarıyla ayrıştırma, HTML temizleme, HTTPS hedefi, yeniden deneme, zaman aşımı, 1 MiB sınırı, bulunamadı/geçersiz yanıt, taze/eski önbellek, çevrimdışı geri dönüş ve arama ekranı durumları.
- `StoreCacheTests` (entegrasyon): SQLite önbelleği, geçiş 1'den 2'ye yükseltme, bozuk satırlar, taze önbellek, süresi dolmuş önbellek ve ağ hatasında eski önbelleğe dönüş. `PROJECTFREE_LIVE_STEAM_API=1` ayarlanırsa gerçek Steam mağaza API'sine AppID 620 için istek atar; bu isteğe bağlı test Linux'ta 16 Aralık 2026'da geçti.
- `StoreApiSecurityTests`: güvenilmeyen görsel adreslerinin reddi, HTML temizleme, liste/metin sınırları, Content-Length olmadan büyük yanıtın reddi, yönlendirmenin izlenmemesi ve sabit istek hedefi.
- `AppManifestDepotTests`, `DepotManifestParserTests`, `GameFileVerifierTests`: `InstalledDepots` ayrıştırma, sentetik protobuf/ZIP depot manifestleri, kimlik/yol doğrulaması, şifreli bayrak, eski biçimin reddi, dosya varlık/boyut/SHA-1 karşılaştırması, kısmi doğrulama, kullanılamayan manifestler, sorun raporu sınırı ve iptal.
- `DepotVerificationIntegrationTests`: geçici kütüphanede `appmanifest` + ZIP sarmalı `depotcache` manifesti + gerçek oyun dosyalarıyla tarama ve doğrulama; eksik ve değiştirilmiş dosya tespiti.
- `DepotManifestSecurityTests`: geçiş yolu/mutlak yol reddi, kurulum klasörü dışındaki dosyanın okunmaması, büyük manifest dosyasının okunmadan reddi, çoklu ZIP girdisi/bozuk ZIP reddi, yinelenen yol reddi.
- Toplam çözüm testi 260 (179 birim, 19 entegrasyon, 62 güvenlik).

Bu testler normalde **gerçek Steam istemcisi kullanmaz**; yalnızca isteğe bağlı canlı mağaza API testi ağa çıkar. Geçici klasörlerde `steam.exe` adlı boş bir dosya ve `steamapps/libraryfolders.vdf` oluşturulur; depot manifest testleri sentetik manifest dosyaları üretir.

### Çalıştırılamayan (gerçek Windows / Steam gerekli)

Aşağıdakiler bu Linux ortamında doğrulanamadı:

- Windows Kayıt Defteri'nden gerçek `SteamPath` / `InstallPath` okuma.
- Windows'ta gerçek `steam.exe` sürecinin algılanması.
- Gerçek bir Steam kurulumunun `libraryfolders.vdf` dosyasının okunması (biçim uyumu simülasyonla sınırlı).
- Yükseltilmiş kurulumlar ve farklı sürücü harfleri.
- WPF arayüzünde durum kartlarının ve Oyun Arama ekranının gerçek görünümü; kapak görseli yükleme davranışı ve yüksek DPI.
- Oyun Arama ekranının Windows'ta görsel, klavye ve yüksek DPI kontrolü (güncellenmiş duman testi Windows CI run #5'te geçti, `004b4f7`, 16 Aralık 2026; görsel kontrol bir insan tarafından yapılmalıdır).
- Gerçek Steam depot manifestleriyle doğrulama: testler sentetik protobuf/ZIP manifestleri kullanır. Eski Steam3 v4 biçimi desteklenmez; şifreli dosya adları doğrulanamaz olarak raporlanır.
- Oyun Kütüphanesi "Dosyaları doğrula" düğmesinin Windows görünümü ve duman testi kapsamı (değişiklik Windows CI run #7'de, `5d7bb74`, 17 Aralık 2026, başarıyla derlendi ve duman testi geçti; ancak duman testi bu düğmeyi kapsamıyor, görünüm bir insan tarafından kontrol edilmelidir).

Windows'ta ilk manuel doğrulama adımları:

1. Steam kurulu bir makinede uygulamayı açın; kontrol panelinde "Steam kurulumu bulundu" durumunu ve kurulum klasörünü görün.
2. Steam'i kapatıp açın, "Tekrar Algıla" ile istemci durumunun değiştiğini doğrulayın.
3. İkinci bir kütüphane klasörü ekleyip listede "Erişilebilir" olarak göründüğünü kontrol edin.
4. `PROJECTFREE_STEAM_PATH` değişkenini yanlış bir klasöre ayarlayıp hata/geri dönüş davranışını gözlemleyin.
5. Kayıt defterinde Steam anahtarı olmayan bir kullanıcıyla "bulunamadı" mesajını doğrulayın.
6. Oyun Kütüphanesi sayfasında gerçek oyunların listelendiğini, arama/filtre/sıralamayı, onaylı başlatma/klasör açmayı ve "Dosyaları doğrula" düğmesini kontrol edin. Bir oyunun bir dosyasını geçici olarak yeniden adlandırıp eksik dosya raporunu, aynı boyutlu bir dosyanın içeriğini değiştirip hasarlı dosya raporunu gözlemleyin; ardından dosyaları eski haline getirin.
7. Oyun Arama sayfasında AppID 620 ve geçersiz bir AppID girin; kapak görselini, Türkçe/İngilizce içerik ve etiketleri, hata mesajlarını kontrol edin. Ağı kesip aynı AppID'yi arayarak önbellek etiketini ve çevrimdışı notu doğrulayın.

## 8. Yerel oyun kütüphanesi bağlantısı (Aşama 4)

`ProjectFree.Library`, `SteamLibraryReader` tarafından bulunan erişilebilir kütüphanelerin `steamapps` klasörlerini tarar. `appmanifest_*.acf` dosyaları `VdfParser` ile ayrıştırılır; AppID dosya adıyla eşleşmeli, `installdir` güvenli tek bir klasör adı olmalıdır. Oyun durumu manifestin `StateFlags` bayrağından türetilir; ayrıca kurulum klasörünün diskte var olup olmadığı ve boş olmadığı kontrol edilir (yoksa veya boşsa "Kurulum klasörü eksik"). `InstalledDepots` bloğundaki depot/manifest kimlikleri okunur. Kullanıcı "Dosyaları doğrula" dediğinde `GameFileVerifier`, `steamapps/depotcache/<depot>_<manifest>.manifest` dosyalarındaki güncel protobuf/ZIP dosya listelerini diskteki dosyalarla karşılaştırır: varlık, boyut ve SHA-1 kontrol edilir; eksik, hasarlı veya okunamayan dosyalar raporlanır. Dizinler ve sembolik bağlantılar izlenmeden atlanır; eksik/geçersiz/desteklenmeyen/şifreli manifestler kontrol edilemedi olarak gösterilir. İşlem salt okunurdur. Oyun başlatma `steam://rungameid/<appid>` URI'si ile Steam'e devredilir, kurulum klasörü yalnızca doğrulama ve kullanıcı onayıyla açılır. Ayrıntı ve testler için [README](../README.md) ve [ARCHITECTURE](ARCHITECTURE.md) belgelerine bakın.

## 9. AppID arama ve oyun bilgisi (Aşama 3)

- Uç nokta: `GET https://store.steampowered.com/api/appdetails?appids=<AppID>&l=<turkish|english>&cc=us`. Uygulama dili `tr` ise `l=turkish`, aksi halde `l=english` kullanılır. İstek hedefi sabittir; kullanıcı girdisi yalnızca pozitif tam sayı AppID olarak eklenir.
- `SteamStoreApiClient` istekleri: HTTPS zorunlu, yönlendirme izlenmez, çerez kullanılmaz, istek başına 10 saniye zaman aşımı. Zaman aşımı, ağ hatası ve HTTP 429/500/502/503/504 yanıtlarında 200 ms ve 400 ms beklemeyle en fazla 3 deneme yapılır. Diğer HTTP hataları ve geçersiz yanıtlar yeniden denenmez.
- Yanıt en fazla 1 MiB okunur; Content-Length bilgisi olmasa da akış sınırlanır. JSON derinliği 32'dir. Kök anahtar ve `steam_appid` istenen AppID ile eşleşmelidir; ad zorunludur. Kısa açıklama, geliştirici, yayıncı, türler, platformlar, çıkış tarihi, fiyat ve desteklenen diller okunur. HTML varlıkları ve etiketleri temizlenir; metin uzunlukları ve liste sayıları sınırlanır. Yalnızca HTTPS ve `steamstatic.com`/alt alan adı görselleri kabul edilir.
- `StoreGameService`: AppID sıfırsa `InvalidAppId` döner. 24 saatten yeni SQLite önbellek kaydı (`store_game_cache`, dil başına) ağ isteği yapmadan döner. Aksi halde API çağrılır; başarılı sonuç önbelleğe yazılır. Önbellek okuma/yazma hatası günlüğe yazılır ve başarılı yanıtı gizlemez. Ağ hatasında eski önbellek varsa `FromCache=true`, `UsedStaleCache=true` ile döner; API "bulunamadı" derse eski önbellek kullanılmaz.
- Hata kodları: `InvalidAppId`, `NotFound`, `Timeout`, `Network`, `HttpError`, `InvalidResponse`, `Unexpected`. Arayüz bunları ayrı yerelleştirilmiş mesajlarla gösterir.
- `StoreSearchViewModel` ve `SearchView`: sayısal AppID doğrulama, yükleniyor/bulundu/bulunamadı/geçersiz giriş/hata durumları, kapak görseli, ad, tür, kısa açıklama, geliştirici, yayıncı, türler, platformlar, çıkış tarihi, fiyat, desteklenen diller, kaynak etiketi (`Steam Store API`, `Yerel önbellek`, `Yerel önbellek (çevrimdışı)`), önbellek zamanı ve açık sahiplik doğrulanmadı notu.
- Test sayıları: 47 birim, 5 entegrasyon (biri isteğe bağlı canlı test), 6 güvenlik testi. Çözüm toplamı 260 test (depot manifest doğrulama testleri dahil).
