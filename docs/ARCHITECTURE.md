# Project Free – Mimari

## 1. Genel bakış

Project Free katmanlı bir Windows masaüstü uygulamasıdır. WPF yalnızca sunum katmanındadır. Steam algılama, kalıcılık ve tercih mantığı WPF'ten bağımsız `net10.0` kütüphanelerindedir; bu sayede Linux dahil her ortamda birim ve entegrasyon testleri çalıştırılabilir.

```text
ProjectFree.App (WinExe, net10.0-windows)
   │  DI kompozisyonu, açılış, hata sınırları
   ├── ProjectFree.UI (WPF görünümleri, net10.0-windows)
   │        │
   │        ▼
   │   ProjectFree.Presentation (view model'ler, WPF'siz, net10.0)
   ├── ProjectFree.Steam ──────┐
   ├── ProjectFree.Library ────┤
   ├── ProjectFree.Infrastructure ─┤
   │                               ▼
   └──────────────► ProjectFree.Core (soyutlamalar + tercih/yerelleştirme)
                              │
                              ▼
                     ProjectFree.Domain (modeller)
```

Bağımlılık yönü her zaman içeri doğrudur:

- **Domain:** Çerçeveden bağımsız modeller (`SteamInstallation`, `SteamLibrary`, `SteamDetectionResult`, `UserPreferences`, `OperationRecord`). Hiçbir projeye bağımlı değildir.
- **Core:** Domain'e bağımlıdır. Arayüzler (`ISteamDetectionService`, `ISteamLibraryReader`, `ISettingsStore`, `IOperationLogStore`, `ILocalizationService`), `UserPreferencesService` ve `LocalizationService` buradadır. Yerelleştirme kaynakları (`Resources/Strings.resx`, `Strings.tr.resx`) Core derlemesine gömülüdür.
- **Infrastructure:** Core ve Domain'e bağımlıdır. `AppPaths`, SQLite bağlantı fabrikası, şema geçişleri, ayar ve işlem depoları, mağaza metaverisi önbelleği (`SqliteStoreGameCache`), dosya günlükçüsü ve `LogSanitizer` buradadır.
- **Steam:** Core ve Domain'e bağımlıdır. Kayıt defteri/klasör sağlayıcıları, VDF ayrıştırıcı, kütüphane okuyucu, süreç yoklayıcı, `SteamDetectionService`, Steam mağaza API istemcisi (`SteamStoreApiClient`) ve önbellek/çevrimdışı mantığıyla `StoreGameService` buradadır. Infrastructure'a bağımlı değildir.
- **Library:** Core, Domain ve Steam'e (VDF ayrıştırıcı ve yol doğrulayıcı için) bağımlıdır. `AppManifestParser`, `GameLibraryService` ve `SteamGameLauncher` buradadır. Yalnızca yerel dosyaları okur; oyunları `steam://rungameid/<appid>` ile başlatır ve yalnızca kütüphane sınırı içindeki kurulum klasörünü açar.
- **Presentation:** Core ve Domain'e bağımlıdır; WPF'e bağımlı değildir. `MainViewModel`, `DashboardViewModel`, `SteamStatusViewModel`, `StoreSearchViewModel`, `LibraryViewModel`, `SettingsViewModel` dahil tüm view model'ler, `RelayCommand`/`AsyncRelayCommand` ve `IThemeService` soyutlaması buradadır. Linux'ta birim testleri çalıştırılabilir.
- **UI:** Core, Domain ve Presentation'a bağımlıdır. WPF görünümleri, `ThemeService` (tema uygulama), `Loc` işaretleme uzantısı, `HexToBrushConverter` ve tasarım sistemi buradadır. Infrastructure'ı tanımaz; veri klasörünü `IAppDataLocation` soyutlamasıyla alır.
- **App:** Tümünü birleştiren tek giriş noktasıdır. Başka hiçbir proje App'e bağımlı değildir.

## 2. Açılış akışı

1. `LocalizationService.Current` oluşturulur; XAML işaretleme uzantısı bu örneği kullanır.
2. `AppPaths.CreateDefault()` veri klasörünü çözer (`%LOCALAPPDATA%\ProjectFree` veya `PROJECTFREE_DATA_DIR`). Klasör yoksa oluşturulur.
3. `FileLoggerProvider` günlük klasörüyle kurulur ve `Microsoft.Extensions.Logging` hattına eklenir.
4. `ServiceCollection` üzerinden Infrastructure, Steam, Core, Presentation view model'leri ve UI'daki tema servisi kaydedilir.
5. `DatabaseInitializer.InitializeAsync()` veritabanını açar, WAL modunu etkinleştirir ve bekleyen geçişleri işlem içinde uygular. Veritabanı bozuksa dosya silinmez; zaman damgalı bir yedek adına taşınır ve yeni veritabanı oluşturulur.
6. Kayıtlı tercihler okunur; dil ve tema ana pencere gösterilmeden uygulanır (açılışta renk sıçraması olmaz).
7. Başlangıç işlemi `operations` tablosuna yazılır. Bu yazma başarısız olsa bile uygulama açılmaya devam eder.
8. `MainWindow` gösterilir. Ardından `MainViewModel.InitializeAsync(preferences)` çağrılır: ayarlar sayfası doldurulur ve Steam algılama asenkron başlatılır.
9. Kontrol paneli algılama tamamlanınca işlem geçmişini yeniden yükler.

Başlangıçta kritik bir hata olursa `ILogger.LogCritical` çağrılır, kullanıcıya yerelleştirilmiş mesaj gösterilir ve uygulama çıkış kodu 1 ile kapanır. Arayüz iş parçacığındaki yakalanmamış hatalar `DispatcherUnhandledException` ile kaydedilir; gözlenmeyen görev hataları `TaskScheduler.UnobservedTaskException` ile işaretlenir.

## 3. MVVM ve veri akışı

- View model'ler `src/ProjectFree.Presentation/ViewModels` altındadır ve WPF derlemelerine başvurmaz. Görünümler bu sınıflara `DataTemplate` ile bağlanır; tema uygulama işi UI katmanındaki `ThemeService : IThemeService` içindedir.
- `MainViewModel` navigasyonu ve `CurrentPage` özelliğini yönetir. Sayfalar `DataTemplate` eşlemeleriyle `ContentControl` içinde gösterilir.
- `SteamStatusViewModel` tek örnektir ve hem kontrol paneli hem Steam sayfası tarafından paylaşılır. Böylece iki sayfa aynı algılama sonucunu gösterir ve iki kez algılama yapılmaz.
- `SteamStatusViewModel.RefreshAsync()` beklendiği gibi hataları dışarı fırlatmaz. Beklenen hatalar görünür duruma dönüşür (`Checking`, `Found`, `NotFound`, `Error`); iptal `Idle` durumuna döner.
- `DashboardViewModel` son işlemleri `IOperationLogStore` üzerinden yükler. `SteamStatusViewModel.DetectionCompleted` olayı yeni işlemleri tetikler. İlk açılışta çift yükleme olmaması için bir `_initializing` bayrağı kullanılır.
- `SettingsViewModel` değişikliği önce görünürde uygular, sonra SQLite'a yazar. Yazma başarısız olursa görünür durumu geri alır ve hata mesajı gösterir.
- `AsyncRelayCommand` işlem sürerken yeniden girişi engeller; `RelayCommand` navigasyon gibi anlık işlemler içindir.
- View model'ler kendi hatalarını yakalar ve kullanıcıya/ günlüğe bildirir. Komutlar hata yutmaz.

### Sayfa durumu

| Sayfa | Durum |
| --- | --- |
| Kontrol Paneli | Çalışır: canlı Steam özeti, işlem geçmişi, yol haritası |
| Steam Algılama | Çalışır: durum, ayrıntılar, kütüphaneler, yeniden algılama |
| Oyun Arama | Çalışır: AppID doğrulama, herkese açık Steam mağaza bilgisi, SQLite önbelleği ve çevrimdışı gösterim |
| Oyun Kütüphanesi | Çalışır: `appmanifest_*.acf` tarama, arama, filtre, sıralama, onaylı oyun başlatma ve klasör açma |
| Ayarlar | Çalışır: tema, vurgu rengi, dil, veri klasörü |
| Hakkında | Çalışır: sürüm ve kapsam bilgisi |
| İndirmeler, Yedekleme, Kayıtlar | Bilgilendirme sayfası; işlevsel değil |

### Oyun arama (Aşama 3)

- `SteamStoreApiClient`, sabit `https://store.steampowered.com/api/appdetails?appids=<AppID>&l=<turkish|english>&cc=us` adresine GET isteği gönderir. Yalnızca HTTPS ve sabit alan adı kullanılır; yönlendirmeler izlenmez, çerez kullanılmaz, Steam hesabı veya API anahtarı gerekmez. İstek hedefi kullanıcı girdisinden kurulmaz; AppID yalnızca pozitif bir tam sayıdır.
- İstek başına 10 saniye zaman aşımı vardır. Zaman aşımı, ağ hatası ve HTTP 429/500/502/503/504 yanıtlarında 200 ms ve 400 ms beklemeyle en fazla 3 deneme yapılır. Diğer HTTP hataları ve geçersiz yanıtlar yeniden denenmez.
- Yanıt en fazla 1 MiB okunur (Content-Length bilgisi olmasa da akış sınırlanır), JSON derinliği 32 ile sınırlıdır. Kök nesnedeki anahtar ve `steam_appid` istenen AppID ile eşleşmelidir. Ad zorunludur; metin alanları HTML varlıklarından ve etiketlerden temizlenir, uzunluklar ve liste sayıları sınırlanır. Kapak görselleri yalnızca HTTPS ve `steamstatic.com` ya da alt alan adı ise kabul edilir.
- `StoreGameService`, AppID sıfırsa hata döner. Dil kodu `tr`/`en` olarak normalize edilir; 24 saatten yeni önbellek kaydı ağ isteği yapmadan döner. Aksi halde API çağrılır ve başarılı sonuç `store_game_cache` tablosuna yazılır. Önbellek okuma/yazma hatası günlüğe yazılır ve başarılı API yanıtını gizlemez. API hata verirse eski önbellek `UsedStaleCache=true` ile döner; API kesin olarak "bulunamadı" derse eski önbellek kullanılmaz.
- `StoreSearchViewModel`, sayısal olmayan veya sıfır AppID'yi servis çağırmadan reddeder; yükleniyor, bulundu, bulunamadı, geçersiz giriş ve hata durumlarını gösterir. Sonuç kartında kaynak (`Steam Store API`, `Yerel önbellek`, `Yerel önbellek (çevrimdışı)`), önbellek zamanı ve açık "Sahiplik durumu: doğrulanmadı" notu bulunur. Dil değişince etiketler anında yenilenir; oyun bilgisi sonraki aramada seçili dilde istenir.
- Sahiplik veya lisans bilgisi istenmez, çıkarılmaz ve gösterilmez.

### Yerel oyun kütüphanesi (Aşama 4)

- `AppManifestParser`, `AppManifestParser.TryGetAppIdFromFileName` ile `appmanifest_<AppID>.acf` adını doğrular; içerik `VdfParser` ile veri olarak ayrıştırılır. Manifest içindeki AppID dosya adıyla eşleşmelidir. `installdir` tek bir güvenli klasör adı olmalıdır; ayraç, `..`, sürücü harfi, NUL ve kontrol karakterleri reddedilir. Böylece kurulum yolu kütüphanenin `steamapps/common` klasöründen dışarı çıkamaz.
- `GameLibraryService`, yalnızca erişilebilir kütüphanelerin `steamapps` klasörlerini tarar. 1 MiB'tan büyük, bozuk, geçersiz veya yinelenen manifestler atlanır ve günlüğe yazılır; bir kütüphane okunamazsa diğerleri taranmaya devam eder. `StateFlags` bitlerine göre durum: `4` (FullyInstalled) Kurulu, `2` (UpdateRequired) Güncelleme gerekli, diğerleri (ör. `32` FilesMissing) Eksik veya hasarlı. Ayrıca her oyunun kurulum klasörünün diskte var olup olmadığı ve boş olmadığı kontrol edilir; klasör yoksa veya boşsa oyun "Kurulum klasörü eksik" olarak işaretlenir ve eksik/hasarlı sayılır (`IsFolderMissing`). Klasör okunamazsa (izin/disk hatası) yanlış sonuç vermemek için bu kontrol atlanır ve günlüğe yazılır. Bu tarama hızlıdır; dosya listesi karşılaştırması kullanıcı istediğinde ayrı doğrulama işlemiyle yapılır.
- `LibraryViewModel`, `SteamStatusViewModel.CurrentInstallation` üzerinden algılanan kütüphaneleri kullanır. Uygulama açılışında bir kez taranır; "Yeniden Tara" önce Steam algılamayı yeniler, sonra tarar. Arama oyun adında ve AppID'de çalışır; filtre Tümü/Kurulu/İlgi gerektiriyor; sıralama Ad A–Z, Ad Z–A ve En büyük önce seçenekleridir.
- `SteamGameLauncher.LaunchGame` Steam URI'sini başlatır. `OpenFolder` hedef yolun `steamapps/common` altında olduğunu ve var olduğunu kontrol eder. Her iki işlem öncesi `IConfirmationService` ile kullanıcı onayı istenir; WPF uygulaması `DialogConfirmationService` ile yerel Evet/Hayır ileti kutusu gösterir. Hatalar kullanıcıya durum mesajı ve günlüğe yazılır.
- `AppManifestParser` ayrıca `InstalledDepots` bloğundan sayısal depot kimliklerini ve `manifest` değerlerini okur (`InstalledDepot`). Geçersiz, sıfır, yinelenen veya sayısal olmayan kayıtlar atlanır; en fazla 1000 kayıt tutulur. `SharedDepots` yok sayılır.
- `DepotManifestParser`, `steamapps/depotcache/<depot>_<manifest>.manifest` dosyalarını güvenilmeyen veri olarak ayrıştırır. Güncel biçim, küçük-endian bölümlerden (payload, metadata, imza, bitiş işareti) ve protobuf gövdelerinden oluşur; isteğe bağlı ZIP sarmalı bellek içinde açılır, diske çıkarılmaz. Sınırlar: 16 MiB ham dosya, 64 MiB açılmış veri, tek ZIP girdisi, 200.000 dosya girdisi, 1024 karakter yol, 255 karakter parça, katı UTF-8. Metadata'daki depot ve manifest kimlikleri dosya adıyla eşleşmelidir. Yol doğrulaması mutlak yolları, `..`/`.`, sürücü harfini, iki noktayı, kontrol karakterlerini, geçersiz Windows karakterlerini, sondaki nokta/boşluğu ve büyük/küçük harf farklı yinelenen yolları reddeder; böyle bir girdi manifesti geçersiz kılar. Eski Steam3 v4 ikili biçimi `UnsupportedFormat` döner. Şifreli dosya adları çözülmez ve depot anahtarı istenmez.
- `GameFileVerifier` (`IGameFileVerifier`), oyunun `InstalledDepots` kayıtlarını `depotcache` manifestleriyle eşleştirir. Her normal dosya için varlık, boyut ve manifestte varsa 20 baytlık SHA-1 özeti karşılaştırılır. Dizinler yok sayılır; sembolik bağlantı/reparse point girdileri izlenmeden atlanır (`SkippedEntries`). Eksik, boyut farklı, içerik farklı ve okunamayan dosyalar ayrı sayılır; eksik/okunamayan/geçersiz/desteklenmeyen/şifreli manifestler `UnverifiedDepot` olarak raporlanır. Durumlar: `Verified` (sorun yok, atlanan depot yok), `IssuesFound` (en az bir dosya sorunu), `PartiallyVerified` (sorun yok ama bazı depotlar kontrol edilemedi), `NotVerifiable` (kurulum klasörü yok, depot bilgisi yok, kullanılabilir manifest yok veya manifestte normal dosya yok). En fazla 50 sorun ayrıntısı saklanır; toplam sayı korunur. Dosyalar yalnızca `Path.GetFullPath` ve kök klasör öneki kontrolüyle kurulum klasörü içinde okunur; işlem salt okunurdur.
- `LibraryViewModel.VerifyCommand`, seçili oyun için doğrulamayı arka planda çalıştırır; yeniden giriş `AsyncRelayCommand` ve öğe bazlı bayrakla engellenir. Sonuç satırda başlık, sayı özeti ve ilk üç sorun/depot ayrıntısı olarak gösterilir; hata durumunda kullanıcıya durum mesajı verilir. Yeni tarama doğrulama sonuçlarını temizler; dil değişince metinler yeniden çözülür.
- Oyun dosyalarına, `appmanifest_*.acf` dosyalarına, depot manifestlerine veya sahiplik kayıtlarına yazılmaz.

## 4. Veritabanı

SQLite dosyası: `<veri klasörü>/projectfree.db`. Her işlem kendi bağlantısını açar; bağlantı dizesi `Pooling=True`, `ForeignKeys=True`, 5 saniye zaman aşımı ve `busy_timeout=5000` kullanır. Tablolar: `settings`, `operations` ve `store_game_cache`.

### Geçiş 1 – initial_state

```sql
CREATE TABLE settings (
    key TEXT PRIMARY KEY NOT NULL CHECK (length(key) BETWEEN 1 AND 128),
    value TEXT NOT NULL CHECK (length(value) <= 4096),
    updated_at TEXT NOT NULL
);

CREATE TABLE operations (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    timestamp_utc TEXT NOT NULL,
    level TEXT NOT NULL CHECK (level IN ('Info', 'Warning', 'Error')),
    event_code TEXT NOT NULL CHECK (length(event_code) BETWEEN 1 AND 100),
    detail TEXT NOT NULL DEFAULT '' CHECK (length(detail) <= 500)
);
```

- Şema sürümü `PRAGMA user_version` içinde tutulur. Her geçiş tek bir transaction içinde çalışır; hata olursa geri alınır.
- Uygulamadan daha yeni bir şema sürümü bulunursa veritabanına dokunulmaz ve açık bir hata verilir.
- Bozuk veritabanı (`SQLITE_CORRUPT`, `SQLITE_NOTADB`) algılanınca bağlantı havuzu temizlenir, `.db`, `-wal`, `-shm` dosyaları `*.corrupt-<UTC zaman damgası>` adıyla korunur, yeni bir veritabanı oluşturulur ve kritik kayıt yazılır.
### Geçiş 2 – store_game_cache

```sql
CREATE TABLE IF NOT EXISTS store_game_cache (
    app_id INTEGER NOT NULL CHECK (app_id > 0 AND app_id <= 4294967295),
    language_code TEXT NOT NULL CHECK (length(language_code) BETWEEN 2 AND 16),
    name TEXT NOT NULL CHECK (length(name) BETWEEN 1 AND 300),
    short_description TEXT NOT NULL CHECK (length(short_description) <= 4000),
    details_json TEXT NOT NULL CHECK (length(details_json) <= 65536),
    fetched_at_utc TEXT NOT NULL,
    PRIMARY KEY (app_id, language_code)
);
```

- Yalnızca herkese açık mağaza metaverisi saklanır; hesap, sahiplik veya oturum verisi yoktur. Kayıtlar dil başına tutulur ve 24 saat sonra tazelenir. Bozuk JSON veya geçersiz zaman damgası içeren satırlar güvenle yok sayılır.
- Gelecek aşamalarda indirme geçmişi ve yedekleme kayıtları yeni geçişler (3, 4, …) olarak eklenecektir. Mevcut geçişler değiştirilmez.

`operations` tablosu yalnızca kısa, güvenli işlem kodları ve önemsiz ayrıntılar (ör. algılama kaynağı `registry`, ayar adı `theme`) tutar. Dosya yolu, kullanıcı adı, belirteç veya parola bu tabloya yazılmaz.

## 5. Tema sistemi

- `Themes/Palette.Dark.xaml` ve `Palette.Light.xaml` renk fırçalarını tanımlar: yüzeyler, kenarlıklar, metin, başarı/uyarı/tehlike/bilgi renkleri, kahraman gradyanı ve marka gradyanı.
- `Themes/Controls.xaml` tüm stilleri içerir. Stiller renkleri `DynamicResource` ile okur.
- `ThemeService.Apply(theme, accentHex)` palet sözlüğünü `Application.Resources.MergedDictionaries` içinde değiştirir ve vurgu renklerini türetir:
  - `AccentBrush`
  - `AccentHoverBrush` (beyaza %16 yaklaştırma)
  - `AccentPressedBrush` (siyaha %16 yaklaştırma)
  - `AccentForegroundBrush` (parlaklığa göre koyu veya beyaz metin)
  - `AccentSoftBrush` (yarı saydam yumuşak zemin)
  - `AccentBorderBrush` (yarı saydam kenarlık)
- Vurgu rengi `#RRGGBB` olarak doğrulanır. Geçersiz değerler kaydedilmez.

## 6. Yerelleştirme

- Kaynaklar: `src/ProjectFree.Core/Resources/Strings.resx` (nötr/İngilizce) ve `Strings.tr.resx` (Türkçe). Toplam 336 anahtar; iki dosyada aynı anahtar kümesi bir testle doğrulanır.
- `LocalizationService` `ResourceManager` kullanır, seçili kültürü tutar ve dizinleyici (`this[string key]`) sunar.
- Dil değişince `PropertyChanged("Item[]")` ve `PropertyChanged("Item")` yayılır; `LanguageChanged` olayı tetiklenir. `SetLanguage` global `CultureInfo.CurrentUICulture` değerini değiştirmez; böylece testler ve diğer bileşenler etkilenmez.
- XAML'de sabit anahtarlar `{loc:Loc Anahtar}` biçimindedir. `LocExtension` dizinleyiciye `OneWay` bağlama döndürür; dil değişince metin anında yenilenir.
- Durum başlığı, işlem adı gibi dinamik metinler view model'de çözülür ve `LanguageChanged` olayında özellik değişikliği bildirilir.
- `XamlLocKeys_AllExistInResources` testi, XAML'de kullanılan tüm sabit anahtarların kaynaklarda bulunduğunu doğrular. Kaynak kodda eksik anahtar için dizinleyici anahtarın kendisini döndürür.

## 7. Günlükleme

- `FileLoggerProvider`, `System.Threading.Channels` ile sınırlı (2048 satır) bir kanal kullanır. `Log` çağrıları yalnızca kuyruğa yazar; dosya giriş/çıkışı tek bir arka plan görevinde yapılır.
- Günlük dosyası UTC tarihine göre `projectfree-YYYYMMDD.log` adıyla açılır. Her satır tek bir JSON nesnesidir: zaman damgası, düzey, kategori, olay kimliği, mesaj, istisna.
- Minimum düzey bilgi (`Information`) olarak ayarlanmıştır. 7 günden eski günlük dosyaları açılışta silinir.
- Her mesaj ve istisna `LogSanitizer` üzerinden geçer. Kanal doluysa en yeni günlük satırı düşebilir; bu, arayüzü bloke etmemek için bilinçli bir tercihtir.
- `Dispose` kanalı kapatır ve yazıcı görevinin bitmesini en fazla 5 saniye bekler.

## 8. Arayüz ve tasarım sistemi

- Pencere: `WindowStyle=None` + `WindowChrome`. Özel başlık çubuğu sürüklenebilir, çift tıklama büyütür. `WM_GETMINMAXINFO` kancası büyütülen pencereyi geçerli monitörün çalışma alanına sınırlar (görev çubuğunu kapatmaz). Simge durumuna küçültme, büyütme/geri alma ve kapatma düğmeleri gerçek pencere işlemleri yapar.
- Renkler değişkenlerden gelir; tipografi ölçeği (gösterim 31, sayfa başlığı 26, kart başlığı 16.5, gövde 13, açıklama 12, etiket 10.5), 10–20 piksel köşe yarıçapları ve tutarlı boşluklar kullanılır.
- Simgeler `Segoe Fluent Icons` / `Segoe MDL2 Assets` yazı tiplerinden gelir; ek simge paketi yoktur.
- Klavye odağı görünür kenarlıkla gösterilir; düğmelerde `FocusVisualStyle` kapatılıp özel odak stili uygulanmıştır. Simge içeren pencere düğmelerinde `AutomationProperties.Name` yerelleştirilmiş olarak atanır.
- Kaydırma alanları sayfa kökündedir; içerik pencere yüksekliğine göre kaydırılır. Pencere en küçük boyutu 1080 × 700'dür.
- `manifest` dosyası `PerMonitorV2` DPI farkındalığı ve `longPathAware` ister. `asInvoker` ile yönetici yetkisi istemez.

## 9. Hata yönetimi ve performans

- Ağ çağrısı yalnızca AppID aramasında sabit Steam mağaza API uç noktasına yapılır. Tüm dosya okumaları, HTTP istekleri ve SQLite çağrıları asenkron API'lerle yapılır (`ReadAllTextAsync`, `SendAsync`, `OpenAsync`, `ExecuteReaderAsync`, vb.). Manifest dosyaları en fazla 1 MiB okunur; kütüphane başına en fazla 5000 manifest taranır. Depot manifestleri en fazla 16 MiB okunur; doğrulama dosyaları sırayla ve iptal edilebilir biçimde SHA-1 ile okur.
- Steam algılama sırasında `libraryfolders.vdf` en fazla 1 MiB okunur; ayrıştırıcı 4 MiB girdi, 32 iç içe blok ve 500.000 belirteç sınırı uygular. Bozuk VDF tüm algılamayı düşürmez; yalnızca kurulum klasörüyle devam edilir.
- `operations` tablosu yalnızca son 8 kaydı okuyacak şekilde sınırlandırılmıştır.
- `SteamStatusViewModel` aynı anda yalnızca bir algılama çalıştırır.
- Mağaza API'si istekleri `SteamStoreApiClient` içinde ele alınır: HTTPS ve sabit alan adı, yönlendirme yok, çerez yok, istek başına 10 saniye zaman aşımı, 1 MiB yanıt sınırı, geçici hatalarda (zaman aşımı, ağ hatası, HTTP 429/5xx) 200 ms ve 400 ms beklemeyle en fazla 3 deneme. `SocketsHttpHandler` bağlantı zaman aşımı 5 saniyedir. Hata ayrıntıları yalnızca günlüğe yazılır.

## 10. Genişletme noktaları

Yeni modüller eklendiğinde izlenecek desen:

1. Model ve sabitleri `ProjectFree.Domain` içine ekleyin.
2. Gerekli soyutlamaları `ProjectFree.Core/Abstractions` altına koyun.
3. Gerçek uygulamayı kendi modül projesine (`ProjectFree.Library`, `ProjectFree.Downloads`, `ProjectFree.Backups`, `ProjectFree.Security` …) yazın.
4. Kalıcılık gerekiyorsa yeni bir SQLite geçişi ekleyin; mevcut geçişi değiştirmeyin.
5. Servisi `AddProjectFree...` uzantısıyla DI'ya kaydedin.
6. Sayfayı `MainViewModel.ResolvePage` ve `MainWindow` `DataTemplate` eşlemesine ekleyin; `IsPlanned` bayrağını kaldırın.
7. Birim testlerini ilgili test projesine ekleyin. Steam'in gerçek istemcisini gerektiren testleri simülasyon testlerinden ayrı adlandırın.

## 11. Bilinen sınırlamalar

- Arayüz bu Linux ortamında çalıştırılamadı; görsel yerleşim, yazı tipleri ve DPI davranışı gerçek Windows'ta bir insan tarafından hâlâ doğrulanmadı. Duman testi Windows CI'da geçti; test sayfa geçişlerini ve birkaç metni doğrular, görsel yerleşimi doğrulamaz.
- Kayıt defteri okuma yalnızca Windows'ta çalışır; Windows dışı testler diğer sağlayıcıları ve geçici klasörleri kullanır.
- Yükseltilmiş (yönetici) olarak başlatılan Steam kurulumları için kayıt defteri görünümü kapsamı Windows'ta ayrıca doğrulanmalıdır.
- Özel başlık çubuğu ve `WM_GETMINMAXINFO` kancası farklı DPI ve çoklu monitör düzenlerinde Windows'ta elle test edilmelidir.
- Kaydırma çubukları işletim sisteminin varsayılan görünümündedir.
- Oyun Arama ekranı ve mağaza API'si Linux'ta birim, entegrasyon, güvenlik ve isteğe bağlı canlı API testleriyle doğrulandı; güncellenmiş duman testi Windows CI run #5'te geçti. Ekranın görsel yerleşimi, kapak görseli yükleme davranışı ve yüksek DPI davranışı Windows'ta bir insan tarafından henüz kontrol edilmedi.
- Depot manifest doğrulaması ve kütüphane satırındaki "Dosyaları doğrula" düğmesi Linux'ta sentetik manifestlerle test edildi; WPF değişikliği dahil kod Windows CI run #7'de (`5d7bb74`, 17 Aralık 2026) derlendi, testler ve duman testi geçti. "Dosyaları doğrula" düğmesi duman testinde yoktur; görünümü Windows'ta henüz bir insan tarafından görülmedi. Gerçek Steam depot manifestleriyle manuel doğrulama gerekir; eski Steam3 v4 biçimi desteklenmez ve şifreli dosya adları doğrulanamaz olarak raporlanır.

## 12. Test stratejisi ve Windows CI

- **Birim testleri (`ProjectFree.UnitTests`, 179 test):** Domain/Core/Steam/Library/Presentation kodunu WPF olmadan test eder. `ViewModelTests.cs` içinde `SteamStatusViewModel` ve `SettingsViewModel`; `LibraryTests.cs` içinde `AppManifestParser` (AppID eşleşmesi, güvenli `installdir`, durum bayrakları, büyük/geçersiz alanlar), `GameLibraryService` (gerçek geçici klasörler, bozuk/geçersiz/yinelenen manifestler, eksik veya boş kurulum klasörü) ve `LibraryViewModel` (listeleme, arama, filtre, sıralama, onaylı başlatma/klasör açma, dosya doğrulama sonuçları, eksik klasör durumu, Steam yok/boş kütüphane/hata/dil değişimi) senaryoları vardır. `DepotVerificationTests.cs` içinde `InstalledDepots` ayrıştırma, sentetik protobuf/ZIP depot manifest ayrıştırma (yol güvenliği, kimlik eşleşmesi, şifreli bayrak, eski biçim), `GameFileVerifier` (doğrulanmış dosya, eksik/boyut/içerik farkı, kısmi doğrulama, kullanılamayan manifestler, rapor sınırı, iptal) senaryoları vardır. `StoreTests.cs` içinde mağaza API'si (HTTPS hedefi, HTML temizleme, yeniden deneme, zaman aşımı, 1 MiB sınırı, geçersiz yanıt, "bulunamadı"), `StoreGameService` (taze/eski önbellek, çevrimdışı geri dönüş, önbellek hataları) ve `StoreSearchViewModel` (geçersiz AppID, bulundu/bulunamadı/hata, önbellek etiketleri, dil değişimi, yeniden giriş engeli) senaryoları vardır.
- **Entegrasyon ve güvenlik testleri (19 + 62):** SQLite, geçiş 1 ve geçiş 2 (mevcut veriyi koruyarak yükseltme), bozuk veritabanı kurtarma, bozuk önbellek satırları, mağaza önbelleği uçtan uca ve çevrimdışı geri dönüş, isteğe bağlı canlı mağaza API testi (`PROJECTFREE_LIVE_STEAM_API=1`), simüle Steam algılama, simüle oyun kütüphanesi tarama, sentetik ZIP depot manifestiyle uçtan uca tarama ve doğrulama, günlük maskeleme, yol doğrulama, manifest `installdir` ve depot dosya yollarının geçiş yollarının reddi, depot manifest boyut/parça/çoklu ZIP girdisi sınırları, SQL enjeksiyonu, güvenilmeyen görsel adreslerinin reddi, HTML temizleme, liste/boyut sınırları, yönlendirme izlememe ve sabit istek hedefi.
- **UI duman testi (`tests/ProjectFree.UiSmokeTests`):** Çözüme dahil değildir; `net10.0-windows` ve `UseWPF` gerektirir. Test, `ProjectFree.exe` dosyasını geçici bir `PROJECTFREE_DATA_DIR` ve sahte bir `PROJECTFREE_STEAM_PATH` ile başlatır; `System.Windows.Automation` ile ana pencereyi bulur, `PageTitleText` başlığını okur ve kenar çubuğundaki `dashboard`, `steam`, `search`, `library`, `downloads`, `backups`, `settings`, `logs`, `about` AutomationId'li düğmelere tıklayarak dokuz sayfayı gezer. Steam sayfasında sahte kurulumun "bulundu" durumunu, arama sayfasında başlangıç başlığını (`StoreIdleTitleText`), kütüphane sayfasında boş kütüphane başlığını (`LibraryEmptyTitleText`) doğrular. Başlıklar ilk sayfa başlığına göre Türkçe veya İngilizce beklenir. Başarısızlıkta geçici veri klasöründeki uygulama günlüğü hata iletisine eklenir.
- Duman testinin dayandığı AutomationId'ler: kenar çubuğu düğmeleri `NavigationItem.Key`, sayfa başlığı `PageTitleText`, Steam durum başlığı `SteamStatusTitleText`, arama başlangıç başlığı `StoreIdleTitleText`, yer tutucu başlığı `PlaceholderTitleText`, kütüphane boş durum başlığı `LibraryEmptyTitleText`. Yeni etkileşimli denetimler eklenirken kararlı AutomationId verilmelidir.
- **Windows CI (`.github/workflows/windows-ci.yml`):** `windows-latest` üzerinde .NET 10 kurar, çözümü Release derler, tüm çözüm testlerini çalıştırır, duman testi projesini derler ve gerçek EXE'ye karşı çalıştırır; TRX sonuçlarını artefakt olarak yükler ve "Verify test results" adımıyla ana testlerde hata olmadığını, duman testinin TRX dosyasında bulunduğunu ve geçtiğini doğrular. Windows dışı ortamlarda duman testi yalnızca derlenir. İlk başarılı çalıştırma 16 Aralık 2026'da yapıldı (run #2). Güncellenmiş duman testi kütüphane boş başlığıyla run #3'te geçti (16 Aralık 2026); son kod çalıştırması run #5 (`004b4f7`, 16 Aralık 2026) tüm adımlarıyla başarılı oldu; güncellenmiş duman testi arama sayfasında `StoreIdleTitleText` başlığını doğruladı. Belge commit'i run #6 (`7b17f6b`) da geçti. Depot manifest doğrulama değişiklikleri run #7 (`5d7bb74`, 17 Aralık 2026) tüm adımlarıyla başarılı oldu; duman testi gerçek EXE'yi başlatıp geçti, ancak yeni doğrulama düğmesini kapsamıyor.
