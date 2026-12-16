# Project Free – Steam Entegrasyonu

Bu belge, ilk teslimdeki Steam algılama modülünü anlatır. Modül `src/ProjectFree.Steam` projesindedir ve yalnızca yerel, salt okunur verileri kullanır.

## 1. Kapsam

**Bu sürümde var:**

- Steam kurulum klasörünü otomatik algılama.
- Kayıtlı son yolu öncelikli deneme.
- Kütüphane klasörlerini `libraryfolders.vdf` üzerinden bulma.
- Her kütüphanenin erişilebilirliğini ve listelenen uygulama sayısını raporlama.
- Steam istemcisinin çalışıp çalışmadığını kontrol etme.
- Anlamlı hata durumları ve günlükleme.

**Bu sürümde yok:**

- Steam hesabı, oturum açma, Steam Guard, çerez veya belirteç çıkarma.
- AppID ile oyun arama (Steam mağaza API'si) – Aşama 3'ün kalanı.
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
- Üçüncü taraf kaynaklar "resmî sahiplik doğrulaması" gibi gösterilmez. Gelecekte AppID arama yalnızca herkese açık Steam mağaza verilerini kullanacak; sahiplik bilgisi ayrı ve açıkça etiketlenecektir.

## 7. Test durumu

### Otomatik ve çalıştırılmış (simülasyon)

- `VdfParserTests`: iç içe bloklar, kaçış dizileri, yorumlar, bozuk girdi, boyut/derinlik sınırları.
- `LibraryFoldersParserTests`: güncel/eski biçim, geçersiz yolların atılması, yinelenenlerin birleştirilmesi, 128 sınırı.
- `SteamLibraryReaderTests`: gerçek geçici klasörlerle erişilebilirlik, uygulama sayısı, bozuk/eksik VDF.
- `SteamDetectionServiceTests`: bulundu, bulunamadı, geçersiz kurulum, erişim reddi, G/Ç hatası, süreç yoklayıcı hatası, işlem Deposu hatası, iptal.
- `CompositeSteamInstallationLocatorTests`: öncelik sırası, geçersiz adaylar, sağlayıcı hatası.
- `SimulatedSteamDetectionTests` (entegrasyon): geçici sahte Steam klasörü, gerçek VDF, SQLite işlem geçmişi ve gerçek `CompositeSteamInstallationLocator` ile uçtan uca algılama.

Bu testler **gerçek Steam istemcisi kullanmaz**. Geçici klasörlerde `steam.exe` adlı boş bir dosya ve `steamapps/libraryfolders.vdf` oluşturulur.

### Çalıştırılamayan (gerçek Windows / Steam gerekli)

Aşağıdakiler bu Linux ortamında doğrulanamadı:

- Windows Kayıt Defteri'nden gerçek `SteamPath` / `InstallPath` okuma.
- Windows'ta gerçek `steam.exe` sürecinin algılanması.
- Gerçek bir Steam kurulumunun `libraryfolders.vdf` dosyasının okunması (biçim uyumu simülasyonla sınırlı).
- Yükseltilmiş kurulumlar ve farklı sürücü harfleri.
- WPF arayüzünde durum kartlarının gerçek görünümü.

Windows'ta ilk manuel doğrulama adımları:

1. Steam kurulu bir makinede uygulamayı açın; kontrol panelinde "Steam kurulumu bulundu" durumunu ve kurulum klasörünü görün.
2. Steam'i kapatıp açın, "Tekrar Algıla" ile istemci durumunun değiştiğini doğrulayın.
3. İkinci bir kütüphane klasörü ekleyip listede "Erişilebilir" olarak göründüğünü kontrol edin.
4. `PROJECTFREE_STEAM_PATH` değişkenini yanlış bir klasöre ayarlayıp hata/geri dönüş davranışını gözlemleyin.
5. Kayıt defterinde Steam anahtarı olmayan bir kullanıcıyla "bulunamadı" mesajını doğrulayın.
6. Oyun Kütüphanesi sayfasında gerçek oyunların listelendiğini, arama/filtre/sıralamayı ve onaylı başlatma/klasör açmayı kontrol edin.

## 8. Yerel oyun kütüphanesi bağlantısı (Aşama 4)

`ProjectFree.Library`, `SteamLibraryReader` tarafından bulunan erişilebilir kütüphanelerin `steamapps` klasörlerini tarar. `appmanifest_*.acf` dosyaları `VdfParser` ile ayrıştırılır; AppID dosya adıyla eşleşmeli, `installdir` güvenli tek bir klasör adı olmalıdır. Oyun durumu manifestin `StateFlags` bayrağından türetilir; ayrıca kurulum klasörünün diskte var olup olmadığı ve boş olmadığı kontrol edilir (yoksa veya boşsa "Kurulum klasörü eksik"). Dosya listesiyle (depot manifestleriyle) doğrulama henüz yoktur. Oyun başlatma `steam://rungameid/<appid>` URI'si ile Steam'e devredilir, kurulum klasörü yalnızca doğrulama ve kullanıcı onayıyla açılır. Ayrıntı ve testler için [README](../README.md) ve [ARCHITECTURE](ARCHITECTURE.md) belgelerine bakın.
