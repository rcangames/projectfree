# Project Free – Güvenlik

Bu belge, ilk teslimde **uygulanan** güvenlik kontrollerini, henüz uygulanmayanları ve kalan riskleri açıkça ayırır.

## 1. Temel ilkeler

- **En az yetki:** Uygulama `asInvoker` bildirimiyle normal kullanıcı haklarıyla çalışır. Yönetici izni istemez, sistem genelinde değişiklik yapmaz. Tüm yazılabilir veriler `%LOCALAPPDATA%\ProjectFree` altındadır (gerekirse `PROJECTFREE_DATA_DIR` ile mutlak bir klasöre taşınır).
- **Kimlik bilgisi yok:** Steam şifresi, Steam Guard kodu, çerez, oturum belirteci veya API anahtarı istenmez, okunmaz, saklanmaz ve günlüğe yazılmaz. `settings` tablosu yalnızca tema, vurgu rengi, dil ve son Steam klasörü gibi tercihleri tutar.
- **Yetkisiz erişim yok:** Lisans, DRM, sahiplik veya içerik dağıtım kontrollerini atlatan hiçbir mekanizma yoktur. Lua veya başka bir betik dosyası çalıştırılmaz; VDF ve yapılandırma dosyaları yalnızca veri olarak ayrıştırılır.
- **HTTPS:** Bu sürümde uzak servise istek yapılmaz. Ağ özellikleri eklendiğinde yalnızca HTTPS kullanılacak ve sertifika doğrulaması devre dışı bırakılmayacaktır.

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

### 2.2 Güvenilmeyen VDF verisi

`VdfParser` bir betik yorumlayıcısı değildir; yalnızca sınırlı bir KeyValues dilini ayrıştırır:

- En fazla 4 MiB girdi, 32 seviye iç içe blok ve 500.000 belirteç.
- Kapanmamış tırnak, satır sonu içeren tırnak, eksik değer, kapanmamış blok ve beklenmeyen ayraçlar `VdfParseException` fırlatır.
- `#base`, `$koşul`, Lua veya makro gibi yapılar yorumlanmaz; düz anahtar/değer olarak kalır.
- `libraryfolders.vdf` en fazla 1 MiB okunur; kitaplık sayısı 128 ile sınırlıdır.
- Bozuk VDF algılamayı çökertmez; günlüğe uyarı yazılır ve yalnızca kurulum klasörü kullanılır.

### 2.3 SQLite

- Tüm sorgular parametrelidir; kullanıcı verisi SQL metnine eklenmez. Enjeksiyon metinleri düz veri olarak saklanır (test: `SqliteInjectionTests`).
- Tablolarda `CHECK` kısıtları vardır (anahtar/değer/olay kodu/ayrıntı uzunlukları, düzey değerleri). Depolar ayrıca girişleri doğrular.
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
- Steam kitaplıklarına, oyun dosyalarına veya Steam yapılandırmasına yazma yoktur.

### 2.6 Kullanıcı onayı

Bu sürümde kullanıcı verisini silen veya değiştiren bir işlem yoktur. Gelecekteki silme, geri yükleme ve onarma işlemleri kullanıcı onayı olmadan çalıştırılmayacaktır.

### 2.7 Hata sınırları

- Başlangıç hataları kritik olarak kaydedilir; kullanıcıya gösterilir ve uygulama kontrollü kapanır.
- Arayüz iş parçacığı hataları yakalanır, kaydedilir ve tekrar tekrar ileti kutusu açılmasını önleyen bir bayrak kullanılır.
- Steam algılama hataları kullanıcıya anlamlı durumlar olarak döner; işlem geçmişine yazma başarısız olsa bile algılama sonucu değişmez.

## 3. Testlerle doğrulananlar

- `ProjectFree.SecurityTests` (44 test): günlük maskeleri, dosya günlükçüsünün filtrelenmesi, kullanıcı adı/e-posta/Steam kimliği temizliği, yol doğrulama, VDF içindeki geçiş yollarının reddi, appmanifest `installdir` geçiş yollarının ve kontrol karakterlerinin reddi, betik metninin çalıştırılmaması, `AppPaths` doğrulaması, SQL enjeksiyonu denemeleri.
- `ProjectFree.UnitTests`: VDF boyut/derinlik/belirteç sınırları, bozuk VDF davranışı, tercih doğrulaması ve hatalı ayarların güvenli varsayılana dönmesi.

## 4. Henüz uygulanmayanlar

| Konu | Durum | Plan |
| --- | --- | --- |
| Dijital olarak imzalanmış güncellemeler | Yok | Aşama 9: ayrı imzalama anahtarı, imza doğrulaması, sürüm/kanal denetimi |
| Güncelleme indirme | Yok | Aşama 9: yalnızca HTTPS, imza doğrulandıktan sonra çalıştırma değil, kullanıcı onayı |
| Tanılama raporu dışa aktarma | Yok (kayıt dosyaları maskeli yazılıyor) | Aşama 8: ikinci bir maskeleme geçişi ve önizleme |
| Bağımlılık güvenlik taraması | Elle/yok | CI'da `dotnet list package --vulnerable` ve merkezî sürüm kilidi |
| Steam hesap entegrasyonu | Yok | Yalnızca resmî/desteklenen yöntemler; parola veya belirteç saklama yok |
| Ağ katmanı | Yok | Yalnızca HTTPS, sertifika doğrulaması açık, zaman aşımı ve sınırlı yeniden deneme |
| Yedek/geri yükleme dosya işlemleri | Yok | Aşama 6: hedef yol doğrulaması, atomik yazma, bütünlük kontrolü, kullanıcı onayı |
| Kod imzalama (Authenticode) | Yok | Paketleme aşamasında dağıtım sertifikasıyla |

## 5. Kalan riskler ve sorumluluk sınırı

- Steam üzerinden indirilen veya Steam kitaplığında bulunan dosyaların kötü amaçlı yazılım içermediği garanti edilemez. Project Free yalnızca Steam'in desteklenen mekanizmalarını kullanmayı amaçlar; oyunların veya üçüncü taraf bileşenlerin güvenliğinden sorumlu değildir.
- Yerel kullanıcının yazma izni olan klasörlerdeki veritabanı ve günlük dosyaları, aynı kullanıcı hesabıyla çalışan başka bir kötü amaçlı yazılım tarafından değiştirilebilir. Bu sürüm dosya şifreleme veya kurcalama tespiti uygulamaz.
- Günlük maskesi kalıp tabanlıdır. Bilinmeyen biçimdeki gizli bilgileri kaçırabilir; bu nedenle gizli bilgi hiç toplanmamalıdır.
- Simülasyon testleri gerçek bir Steam istemcisinin güvenlik davranışını doğrulamaz.
- `StateFlags` tabanlı kurulum durumu yalnızca manifestteki bayrağa dayanır; oyun dosyalarının bütünlüğünü doğrulamaz. Steam dışından değiştirilmiş oyun klasörleri tespit edilmez.
