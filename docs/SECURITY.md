# Project Free – Güvenlik

Bu belge, ilk teslimde **uygulanan** güvenlik kontrollerini, henüz uygulanmayanları ve kalan riskleri açıkça ayırır.

## 1. Temel ilkeler

- **En az yetki:** Uygulama `asInvoker` bildirimiyle normal kullanıcı haklarıyla çalışır. Yönetici izni istemez, sistem genelinde değişiklik yapmaz. Tüm yazılabilir veriler `%LOCALAPPDATA%\ProjectFree` altındadır (gerekirse `PROJECTFREE_DATA_DIR` ile mutlak bir klasöre taşınır).
- **Kimlik bilgisi yok:** Steam şifresi, Steam Guard kodu, çerez, oturum belirteci veya API anahtarı istenmez, okunmaz, saklanmaz ve günlüğe yazılmaz. `settings` tablosu yalnızca tema, vurgu rengi, dil ve son Steam klasörü gibi tercihleri tutar; `store_game_cache` yalnızca herkese açık mağaza metaverisini tutar.
- **Yetkisiz erişim yok:** Lisans, DRM, sahiplik veya içerik dağıtım kontrollerini atlatan hiçbir mekanizma yoktur. Lua veya başka bir betik dosyası çalıştırılmaz; VDF ve yapılandırma dosyaları yalnızca veri olarak ayrıştırılır.
- **HTTPS:** Ağ isteği yalnızca AppID aramasında sabit `https://store.steampowered.com/api/appdetails` adresine yapılır. Yönlendirmeler izlenmez, çerez kullanılmaz, sertifika doğrulaması açıktır ve istek hedefi kullanıcı girdisinden kurulmaz.

## 2. Uygulanan kontroller

### 2.1 Dosya yolları ve yol geçişi (path traversal)

`SteamPathValidator` (Steam modülü):

- Yalnızca mutlak yolları kabul eder: Windows sürücü yolu (`C:\...`), UNC (`\\server\share`) veya kök ile başlayan POSIX yolu (testler ve platformlar arası kullanım için).
- `..` içeren her yolu reddeder. Göreli yolları (`Steam`, `..\Steam`, `C:Steam`) reddeder.
- NUL ve kontrol karakterlerini, 1024 karakterden uzun yolları reddeder.
- `/` ve `\` karışıklığını normalize eder; sürücü harfini büyütür; `.` parçalarını atar; sondaki ayırıcıları kaldırır.
- Tekrarları büyük/küçük harf duyarsız anahtarla birleştirir.

Kullanıldığı yerler:

- `libraryfolders.vdf` içindeki her `path` değeri.
- Kayıt defteri, ortam değişkeni, kayıtlı tercih ve standart klasör adayları.

`UserPreferencesService`, son Steam yolu kaydedilirken/okunurken yalnızca tam nitelikli ve `..` içermeyen yolları kabul eder. `AppPaths.Create` göreli veri klasörü isteklerini reddeder.

### 2.2a Güvenilmeyen appmanifest verisi

`AppManifestParser` (`ProjectFree.Library`):

- Dosya adı yalnızca `appmanifest_<rakamlar>.acf` biçimindeyse kabul edilir; AppID içerikte varsa dosya adıyla eşleşmelidir.
- En fazla 1 MiB dosya okunur; içerik `VdfParser` ile veri olarak ayrıştırılır.
- `installdir` tek bir klasör adı olmalıdır: `/`, `\\`, `:`, `..`, `.`, `< > " | ? *`, NUL ve kontrol karakterleri reddedilir. Kurulum yolu bu adla `steamapps/common` altında oluşturulur; geçiş yolu mümkün değildir.
- Ad ve alanlar kısaltılır/doğrulanır; bozuk, geçersiz veya yinelenen manifestler atlanır ve diğerleri taranmaya devam eder.
- Manifeste veya oyun dosyalarına yazılmaz.

### 2.2b Güvenilmeyen Steam mağaza API verisi

`SteamStoreApiClient` ve `StoreGameService` (`ProjectFree.Steam`):

- İstek yalnızca HTTPS ile sabit alan adına (`store.steampowered.com`) gider; AppID pozitif bir tam sayıdır ve URL'ye yalnızca sayı olarak eklenir. Yönlendirmeler izlenmez (`AllowAutoRedirect=false`), çerez kullanılmaz (`UseCookies=false`).
- İstek başına 10 saniye zaman aşımı vardır. Geçici hatalarda (zaman aşımı, ağ hatası, HTTP 429/5xx) 200/400 ms beklemeyle en fazla 3 deneme yapılır; diğer hatalar yeniden denenmez.
- Yanıt en fazla 1 MiB okunur; `Content-Length` olmasa da akış sınırı aşılırsa yanıt reddedilir. JSON derinliği 32 ile sınırlıdır.
- Kök anahtar ve `steam_appid` istenen AppID ile eşleşmelidir; ad zorunludur. HTML varlıkları ve etiketleri temizlenir, metin uzunlukları ve liste sayıları sınırlanır.
- Görsel adresleri yalnızca HTTPS ve `steamstatic.com` ya da alt alan adıysa kabul edilir; kullanıcı bilgisi içeren adresler reddedilir.
- Yalnızca herkese açık mağaza verisi işlenir; sahiplik veya lisans bilgisi istenmez, çıkarılmaz ve gösterilmez. Önbellekte bozuk JSON veya geçersiz zaman damgası olan satırlar yok sayılır.

### 2.2c Güvenilmeyen depot manifest verisi

`AppManifestParser`, `DepotManifestParser` ve `GameFileVerifier` (`ProjectFree.Library`):

- `appmanifest_*.acf` en fazla 1 MiB okunur. `InstalledDepots` bloğundan yalnızca sayısal depot ve manifest kimlikleri kabul edilir (en fazla 1000 kayıt); geçersiz veya yinelenen kayıtlar atlanır. Manifest dosya yolu yalnızca bu sayılardan `steamapps/depotcache/<depot>_<manifest>.manifest` olarak kurulur.
- Depot manifesti en fazla 16 MiB okunur; ZIP sarmalı bellek içinde en fazla 64 MiB'a açılır ve yalnızca tek bir girdi kabul edilir. Diske çıkarma yapılmaz. Bölüm uzunlukları, protobuf varint değerleri ve alan sınırları kontrol edilir; en fazla 200.000 dosya girdisi işlenir.
- Dosya yolları katı UTF-8 olarak okunur ve en fazla 1024 karakter, parça başına 255 karakter olabilir. Mutlak yollar, `..` veya `.` parçaları, sürücü harfi/iki nokta, ters eğik çizgi dışındaki kontrol karakterleri, Windows'ta geçersiz karakterler (`< > : " | ? *`), sondaki nokta/boşluk ve büyük/küçük harf farklı yinelenen yollar reddedilir. Böyle bir girdi manifestin tamamını geçersiz kılar.
- Metadata'daki depot ve manifest kimlikleri dosya adıyla eşleşmelidir. 20 bayt olmayan dosya özetleri geçersiz sayılır.
- Eski Steam3 v4 ikili manifest biçimi desteklenmez. Şifreli dosya adları olan manifestler için depot anahtarı istenmez veya çözülmez; bu depotlar "kontrol edilemedi" olarak raporlanır.
- Doğrulama salt okunurdur. Her dosya yalnızca kurulum klasörü `Path.GetFullPath` ile çözülüp kök klasör öneki kontrol edildikten sonra açılır. Dizinler yok sayılır; sembolik bağlantı veya reparse point içeren girdiler izlenmeden atlanır. Okunamayan dosyalar sorun olarak raporlanır. Rapor en fazla 50 sorun ayrıntısı saklar, toplam sayı korunur.

### 2.2 Güvenilmeyen VDF verisi

`VdfParser` bir betik yorumlayıcısı değildir; yalnızca sınırlı bir KeyValues dilini ayrıştırır:

- En fazla 4 MiB girdi, 32 seviye iç içe blok ve 500.000 belirteç.
- Kapanmamış tırnak, satır sonu içeren tırnak, eksik değer, kapanmamış blok ve beklenmeyen ayraçlar `VdfParseException` fırlatır.
- `#base`, `$koşul`, Lua veya makro gibi yapılar yorumlanmaz; düz anahtar/değer olarak kalır.
- `libraryfolders.vdf` en fazla 1 MiB okunur; kitaplık sayısı 128 ile sınırlıdır.
- Bozuk VDF algılamayı çökertmez; günlüğe uyarı yazılır ve yalnızca kurulum klasörü kullanılır.

### 2.3 SQLite

- Tüm sorgular parametrelidir; kullanıcı verisi SQL metnine eklenmez. Enjeksiyon metinleri düz veri olarak saklanır (test: `SqliteInjectionTests`).
- Tablolarda `CHECK` kısıtları vardır (anahtar/değer/olay kodu/ayrıntı uzunlukları, düzey değerleri, mağaza önbelleği AppID/dil/metin boyutları). Depolar ayrıca girişleri doğrular.
- Geçişler işlem (transaction) içinde çalışır; hata olursa geri alınır.
- Bozuk veritabanı dosyası **silinmez**; `*.corrupt-<zaman damgası>` adıyla korunur. Yeni veritabanı oluşturulur.
- Uygulamadan yeni şema sürümüne sahip veritabanına yazılmaz; açık hata verilir.
- Ayrıntı alanı 500 karaktere kısaltılır. İşlem kayıtlarına parola, belirteç veya dosya yolu yazılmaz.

### 2.4 Günlük maskeleme

`LogSanitizer`, dosyaya yazılmadan önce her mesaj ve istisna metnine uygulanır:

- `password`, `passwd`, `pwd`, `token`, `access_token`, `refresh_token`, `client_secret`, `api_key`, `secret`, `authorization`, `cookie`, `set-cookie`, `sessionid`, `steamLoginSecure`, `steamRememberLogin`, `webapi_token` gibi anahtarlardan sonra gelen değerler `[REDACTED]` olur. `Bearer <değer>` kalıbı da maskelenir.
- Windows (`C:\Users\<ad>`) ve Unix (`/home/<ad>`, `/Users/<ad>`) kullanıcı klasörlerindeki kullanıcı adı `[user]` olur.
- E-postalar `[email]`, 17 haneli Steam kimlikleri (`7656119…`) `[steamid]` olur.
- Bu filtre bir savunma katmanıdır; gizli bilgilerin hiç toplanmaması asıl kuraldır. Testler `LogSecurityTests` içindedir.

### 2.5 Süreç ve dosya çalıştırma

- Uygulama kendi başına hiçbir EXE, DLL, BAT, PowerShell veya Lua dosyasını çalıştırmaz. Oyun başlatma yalnızca `steam://rungameid/<appid>` URI'si ile Steam'e devredilir; AppID sıfır olamaz.
- Kurulum klasörü açılmadan önce yolun kütüphanenin `steamapps/common` klasörü içinde olduğu ve klasörün var olduğu kontrol edilir. Her iki işlem öncesi kullanıcıdan onay istenir.
- `SystemSteamProcessProbe` yalnızca `steam` adlı işlemlerin varlığını sorgular ve döndürdüğü `Process` nesnelerini bellekten temizler.
- Kayıt defteri yalnızca okunur (`OpenSubKey(..., writable: false)`); yazma yapılmaz.
- Steam kitaplıklarına, oyun dosyalarına, depot manifestlerine veya Steam yapılandırmasına yazma yoktur. Dosya doğrulaması yalnızca okuma yapar.

### 2.6 Kullanıcı onayı

Bu sürümde kullanıcı verisini, oyun dosyalarını veya sahiplik kayıtlarını silen/değiştiren bir işlem yoktur. Oyun başlatma ve kurulum klasörü açma işlemleri kullanıcı onayı olmadan çalıştırılmaz. Gelecekteki silme, geri yükleme ve onarma işlemleri de kullanıcı onayı olmadan çalıştırılmayacaktır.

### 2.7 Hata sınırları

- Başlangıç hataları kritik olarak kaydedilir; kullanıcıya gösterilir ve uygulama kontrollü kapanır.
- Arayüz iş parçacığı hataları yakalanır, kaydedilir ve tekrar tekrar ileti kutusu açılmasını önleyen bir bayrak kullanılır.
- Steam algılama hataları kullanıcıya anlamlı durumlar olarak döner; işlem geçmişine yazma başarısız olsa bile algılama sonucu değişmez.

## 3. Testlerle doğrulananlar

- `ProjectFree.SecurityTests` (62 test): günlük maskeleri, dosya günlükçüsünün filtrelenmesi, kullanıcı adı/e-posta/Steam kimliği temizliği, yol doğrulama, VDF içindeki geçiş yollarının reddi, appmanifest `installdir` geçiş yollarının ve kontrol karakterlerinin reddi, depot manifestlerinde geçiş yolu/mutlak yol/iki nokta/kontrol karakteri reddi, büyük manifest dosyasının okunmadan reddi, çoklu ZIP girdisi ve bozuk ZIP reddi, büyük/küçük harf farklı yinelenen yolların reddi, betik metninin çalıştırılmaması, `AppPaths` doğrulaması, SQL enjeksiyonu denemeleri, mağaza API'sinde güvenilmeyen görsel adreslerinin reddi, HTML temizleme, metin/liste sınırları, Content-Length olmadan büyük yanıtın reddi, yönlendirmenin izlenmemesi ve sabit istek hedefi.
- `ProjectFree.UnitTests`: VDF boyut/derinlik/belirteç sınırları, bozuk VDF davranışı, tercih doğrulaması, hatalı ayarların güvenli varsayılana dönmesi, mağaza API'sinde zaman aşımı/yeniden deneme/yanıt sınırı ve AppID doğrulaması, depot manifest bölüm/protobuf/yol doğrulama ve dosya karşılaştırma davranışı.

## 4. Henüz uygulanmayanlar

| Konu | Durum | Plan |
| --- | --- | --- |
| Dijital olarak imzalanmış güncellemeler | Yok | Aşama 9: ayrı imzalama anahtarı, imza doğrulaması, sürüm/kanal denetimi |
| Güncelleme indirme | Yok | Aşama 9: yalnızca HTTPS, imza doğrulandıktan sonra çalıştırma değil, kullanıcı onayı |
| Tanılama raporu dışa aktarma | Yok (kayıt dosyaları maskeli yazılıyor) | Aşama 8: ikinci bir maskeleme geçişi ve önizleme |
| Bağımlılık güvenlik taraması | Elle/yok | CI'da `dotnet list package --vulnerable` ve merkezî sürüm kilidi |
| Steam hesap entegrasyonu | Yok | Yalnızca resmî/desteklenen yöntemler; parola veya belirteç saklama yok |
| Mağaza API ağı | Var (yalnızca AppID araması) | Sabit HTTPS alan adı, yönlendirme/çerez yok, zaman aşımı, 1 MiB sınırı ve sınırlı yeniden deneme |
| İndirme/güncelleme ağı | Yok | Aşama 9: yalnızca HTTPS, imza doğrulaması |
| Yedek/geri yükleme dosya işlemleri | Yok | Aşama 6: hedef yol doğrulaması, atomik yazma, bütünlük kontrolü, kullanıcı onayı |
| Kod imzalama (Authenticode) | Yok | Paketleme aşamasında dağıtım sertifikasıyla |

## 5. Kalan riskler ve sorumluluk sınırı

- Steam üzerinden indirilen veya Steam kitaplığında bulunan dosyaların kötü amaçlı yazılım içermediği garanti edilemez. Project Free yalnızca Steam'in desteklenen mekanizmalarını kullanmayı amaçlar; oyunların veya üçüncü taraf bileşenlerin güvenliğinden sorumlu değildir.
- Yerel kullanıcının yazma izni olan klasörlerdeki veritabanı ve günlük dosyaları, aynı kullanıcı hesabıyla çalışan başka bir kötü amaçlı yazılım tarafından değiştirilebilir. Bu sürüm dosya şifreleme veya kurcalama tespiti uygulamaz.
- Günlük maskesi kalıp tabanlıdır. Bilinmeyen biçimdeki gizli bilgileri kaçırabilir; bu nedenle gizli bilgi hiç toplanmamalıdır.
- Simülasyon testleri gerçek bir Steam istemcisinin güvenlik davranışını doğrulamaz.
- `StateFlags` tabanlı kurulum durumu yalnızca manifestteki bayrağa dayanır; oyun dosyalarının bütünlüğünü doğrulamaz. Steam dışından değiştirilmiş oyun klasörleri tespit edilmez.
- Mağaza metaverisi Steam tarafından sağlanır; Project Free bu bilginin doğruluğunu veya güncelliğini garanti etmez. Önbellek 24 saat sonra tazelenir ve ağ hatasında eski veri açıkça işaretlenir.
