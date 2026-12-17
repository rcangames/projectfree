# Project Free – Yol Haritası ve Durum

Bu belge, geliştirme aşamalarının hangi bölümünün tamamlandığını, hangisinin kısmi olduğunu ve sıradaki işlerin ne olduğunu gösterir. "Tamamlandı" ifadesi yalnızca gerçekten uygulanan ve test edilen işler için kullanılır.

## Aşama durumu

| Aşama | Kapsam | Durum |
| --- | --- | --- |
| 1 | Proje temeli ve mimari | **Tamamlandı** |
| 2 | Ana arayüz ve tasarım sistemi | **İlk sürüm tamamlandı**; planlanan sayfalar henüz yer tutucu |
| 3 | Steam algılama ve AppID arama | **Tamamlandı (ilk sürüm)**: Steam algılama ve AppID arama var; Windows'ta canlı mağaza ve arayüz doğrulaması bekliyor |
| 4 | Yerel oyun kütüphanesi | **Tamamlandı (ilk sürüm)**: manifest okuma, klasör varlık kontrolü, listeleme, arama, filtre, sıralama, onaylı başlatma, klasör açma ve yerel depot manifestleriyle salt okunur eksik/hasarlı dosya doğrulaması var; gerçek Steam manifestleriyle ve Windows arayüzünde manuel doğrulama bekliyor |
| 5 | İndirme yönetimi | Başlanmadı |
| 6 | Doğrulama, onarma ve yedekleme | Başlanmadı |
| 7 | Depot ve manifest bilgi ekranları | Başlanmadı |
| 8 | Güvenlik, tanılama ve yerelleştirme | **Kısmi**: temel güvenlik, günlükleme ve TR/EN yerelleştirme var; kayıt görüntüleyici ve tanılama dışa aktarma yok |
| 9 | Paketleme, imzalı güncelleme, son testler | Başlanmadı |

## Aşama 1 – Proje temeli ve mimari (tamamlandı)

- `ProjectFree.sln`, merkezî paket sürümleri (`Directory.Packages.props`), ortak derleme ayarları (uyarılar hata kabul edilir), `global.json`.
- Domain, Core, Infrastructure, Steam, UI, App projeleri; bağımlılık yönü tek yönlü.
- SQLite bağlantısı, geçiş 1 (`settings`, `operations`), bozuk veritabanı kurtarma, ayar ve işlem depoları.
- Yapılandırılmış JSON-lines dosya günlükçüsü, `LogSanitizer`, `AppPaths`.
- Tercih servisi ve doğrulama.
- Bağımlılık enjeksiyonu ve uygulama açılış/kapanış akışı.

## Aşama 2 – Ana arayüz ve tasarım sistemi (ilk sürüm tamamlandı)

Yapılanlar:

- Özel başlık çubuğu ve `WindowChrome`; simge durumuna küçültme, büyütme/geri alma, kapatma; monitör çalışma alanına sınırlı büyütme.
- Kenar çubuğu ve grup başlıkları; planlanan sayfalarda "Planlandı" rozeti.
- Koyu ve açık paletler; 6 hazır vurgu rengi + özel HEX girişi; anında tema değişimi; SQLite'ta kalıcılık.
- Türkçe ve İngilizce; çalışma zamanında dil değiştirme; 336 kaynak anahtarı.
- Kontrol Paneli: gerçek Steam özeti, işlem geçmişi, yol haritası, güvenlik notu.
- Steam Algılama sayfası: durum, ayrıntılar, kütüphaneler, yardım.
- Ayarlar, Hakkında ve planlanan modüller için dürüst bilgilendirme sayfaları.
- Tasarım sistemi: düğmeler, kartlar, girdiler, gezinme, rozetler, tipografi, odak stilleri, simgeler.
- View model'ler WPF'ten bağımsız `ProjectFree.Presentation` projesine ayrıldı; Steam durum ve ayarlar view model'leri için 21 birim testi eklendi (birim testleri toplamı 68).
- Gerçek `ProjectFree.exe` dosyasını UI Automation ile başlatıp dokuz ana sayfayı gezen duman testi (`tests/ProjectFree.UiSmokeTests`) ve Windows CI iş akışı (`.github/workflows/windows-ci.yml`) eklendi. Duman testi Windows CI'da ilk kez 16 Aralık 2026'da çalıştı ve geçti (run #2). Kütüphane boş başlığını doğrulayan güncellenmiş duman testi 16 Aralık 2026'da run #3'te geçti; arama sayfası başlangıç başlığını doğrulayan güncelleme run #5'te (`004b4f7`) geçti. Belge commit'i için run #6 (`7b17f6b`) tüm adımlarıyla başarılı oldu. Depot manifest doğrulama değişiklikleri ve yeni doğrulama arayüzü run #7'de (`5d7bb74`, 17 Aralık 2026) tüm adımlarıyla geçti; duman testi yeni düğmeyi kapsamaz. CI'daki "Verify test results" adımı ana testlerin hatasız olmasını ve duman testi TRX sonucunun en az bir geçen test içermesini zorunlu kılar. Bu Linux ortamında duman testi yalnızca derlenir.

Sonraki işler (Arayüz):

- Windows'ta gerçek açılış, yerleşim, yazı tipi, yüksek DPI ve klavye gezinmesi kontrolü (duman testi geçti; görsel kontrol henüz yapılmadı).
- Küçük pencere genişliklerinde taşma/kesilme düzeltmeleri.
- Koyu kaydırma çubuğu ve ince geçiş animasyonları (isteğe bağlı).
- Ekran okuyucu etiketlerinin kapsamlı gözden geçirilmesi.

## Aşama 3 – Steam algılama ve AppID arama (ilk sürüm tamamlandı)

Tamamlananlar:

- Kurulum algılama (kayıtlı yol, ortam değişkeni, kayıt defteri, standart klasörler).
- Kütüphane klasörleri ve erişilebilirlik durumu.
- İstemci çalışma durumu.
- Hata sınıfları, işlem geçmişi, günlükleme.
- Simülasyon testleri ve birim testleri.
- `SteamStoreApiClient`: sabit HTTPS adresi `store.steampowered.com/api/appdetails`; AppID doğrulama, ad, tür, kısa açıklama, kapak görselleri, geliştirici, yayıncı, türler, desteklenen platformlar, çıkış tarihi, fiyat ve desteklenen diller. HTML varlık/etiket temizleme, metin ve liste sınırları, yalnızca HTTPS `steamstatic.com` görselleri, 1 MiB yanıt sınırı, istek başına 10 saniye zaman aşımı, geçici hatalarda 200/400 ms beklemeyle en fazla 3 deneme, yönlendirme yok, çerez yok, JSON derinlik sınırı.
- `StoreGameService`: 24 saatlik SQLite önbelleği (geçiş 2, `store_game_cache`, dil başına), ağ hatasında eski önbellekle çevrimdışı gösterim, önbellek hatalarının başarılı yanıtı gizlememesi, API'nin kesin "bulunamadı" yanıtının eski önbelleği kullanmaması.
- Oyun Arama sayfası: AppID girişi, yükleniyor/bulunamadı/geçersiz/hata durumları, kapak, açıklama, metaveri, kaynak ve önbellek zamanı etiketi, açık "Sahiplik durumu: doğrulanmadı" notu. Kenar çubuğunda artık "Planlandı" rozeti yok.
- 48 yeni yerelleştirme anahtarı (Aşama 3 sonunda toplam 312); Türkçe ve İngilizce.
- Testler: 47 yeni birim testi (`StoreTests.cs`), 5 entegrasyon testi (`StoreCacheTests.cs`, isteğe bağlı canlı API testi dahil), 6 güvenlik testi (`StoreApiSecurityTests.cs`). Aşama 3 sonunda toplam çözüm testi 218. İsteğe bağlı canlı API testi `PROJECTFREE_LIVE_STEAM_API=1` ile AppID 620 için Linux'ta geçti (16 Aralık 2026).
- Windows CI run #5 (`004b4f7`, 16 Aralık 2026) tüm adımlarıyla başarılı; güncellenmiş duman testi arama sayfasında `StoreIdleTitleText` başlığını doğruladı.

Kalanlar:

- Windows'ta Oyun Arama sayfasının görsel, klavye, yüksek DPI ve kapak görseli yükleme kontrolü (güncellenmiş duman testi Windows CI run #5'te geçti).
- İsteğe bağlı: mağaza API'si için daha fazla canlı senaryo (ücretsiz oyun, yakında çıkacak oyun, Türkçe içerik) ve manuel doğrulama.

## Aşama 4 – Yerel oyun kütüphanesi (tamamlandı, ilk sürüm)

Tamamlananlar:

- `ProjectFree.Library` projesi eklendi.
- `AppManifestParser`: `appmanifest_<AppID>.acf` dosyalarından AppID, ad, kurulum klasörü, disk boyutu, `StateFlags`, son güncelleme zamanı ve `InstalledDepots` bloğundan depot/manifest kimlikleri okunur. AppID dosya adıyla eşleşmelidir; `installdir` tek güvenli klasör adı olmalıdır, geçiş yolları ve ayraçlar reddedilir. Geçersiz depot kayıtları atlanır; en fazla 1000 depot tutulur.
- `DepotManifestParser`: `steamapps/depotcache/<depot>_<manifest>.manifest` dosyalarını güvenilmeyen veri olarak ayrıştırır. Güncel protobuf bölüm biçimi (payload, metadata, imza, bitiş işareti) ve ZIP ile sarmalanmış biçim desteklenir; ZIP diske çıkarılmaz. En fazla 16 MiB ham / 64 MiB açılmış manifest, 200.000 dosya girdisi, 1024 karakter yol ve 255 karakter yol parçası. Mutlak yollar, `..`, sürücü harfi, iki nokta, kontrol karakterleri, geçersiz Windows karakterleri, sondaki nokta/boşluk ve büyük/küçük harf farklı yinelenen yollar reddedilir. Eski Steam3 v4 ikili biçimi desteklenmez; şifreli dosya adları çözülmeye çalışılmaz ve depot anahtarı istenmez.
- `GameFileVerifier`: oyunun `InstalledDepots` kayıtlarını `depotcache` manifestleriyle eşleştirir; her normal dosyanın varlığını, boyutunu ve SHA-1 özetini karşılaştırır. Eksik, boyut farklı, içerik farklı veya okunamayan dosyalar ayrı raporlanır; dizinler atlanır, sembolik bağlantı/reparse point girdileri izlenmeden atlanır. Eksik, okunamayan, geçersiz, desteklenmeyen veya şifreli manifestler "kontrol edilemedi" olarak listelenir. Sonuç `Verified`, `IssuesFound`, `PartiallyVerified` veya `NotVerifiable` olur; en fazla 50 sorun ayrıntısı tutulur, toplam sayı korunur. İşlem salt okunurdur.
- `GameLibraryService`: erişilebilir kütüphanelerin `steamapps` klasörlerini tarar; bozuk, büyük, geçersiz veya yinelenen manifestleri atlar; kütüphane başına en fazla 5000 manifest ve 1 MiB dosya sınırı uygular.
- Oyun Kütüphanesi sayfası: oyun listesi, ad/AppID arama, Tümü/Kurulu/İlgi gerektiriyor filtresi, Ad A–Z/Ad Z–A/En büyük önce sıralaması, boş ve hata durumları.
- `SteamGameLauncher`: oyunu `steam://rungameid/<appid>` ile başlatır; kurulum klasörünü yalnızca kütüphanenin `steamapps/common` klasörü içindeyse ve klasör varsa açar.
- Her iki işlem öncesi kullanıcı onayı istenir (`IConfirmationService`, WPF'te `DialogConfirmationService`).
- `StateFlags` bayraklarına göre Kurulu / Güncelleme gerekli / Eksik veya hasarlı durumu gösterilir.
- Kurulum klasörü denetimi: her oyunun `steamapps/common/<installdir>` klasörünün diskte var ve boş olmaması kontrol edilir. Klasör yoksa veya boşsa oyun "Kurulum klasörü eksik" olarak işaretlenir ve eksik/hasarlı sayılır. Klasör okunamazsa yanlış sonuç vermemek için kontrol atlanır.
- Oyun Kütüphanesi satırında "Dosyaları doğrula" düğmesi ve sonuç metni: doğrulanan/eksik/hasarlı/atlanan dosya sayıları, kontrol edilemeyen depot nedenleri, ilk üç dosya sorunu ve kalan sayı. Dil değişince metinler yenilenir; yeni tarama doğrulama sonuçlarını temizler.
- Birim, entegrasyon ve güvenlik testleri eklendi (manifest ayrıştırma, tarama, eksik/boş klasör, `InstalledDepots`, sentetik protobuf/ZIP depot manifestleri, boyut/SHA-1 doğrulaması, view model, geçiş yolu ve boyut sınırı reddi); toplam 260 çözüm testi (179 birim, 19 entegrasyon, 62 güvenlik).
- Duman testi kütüphane sayfasında boş kütüphane başlığını doğrular; 16 Aralık 2026'da Windows CI run #3, run #4 ve run #5'te, 17 Aralık 2026'da run #7'de geçti. Güncellenmiş duman testi arama sayfasında `StoreIdleTitleText` başlığını run #5'te doğruladı. Yeni doğrulama düğmesi henüz duman testinde yok.
- Windows CI run #7 (`5d7bb74`, 17 Aralık 2026) tüm adımlarıyla başarılı; Release derlemesi, 260 çözüm testi, duman testi derlemesi ve gerçek EXE ile duman testi geçti.

Kalanlar:

- Gerçek Steam kurulumunda ve gerçek depot manifestleriyle manuel doğrulama; testler sentetik modern protobuf/ZIP manifestleri kullanır. Eski Steam3 v4 ikili manifest biçimi desteklenmez. Şifreli dosya adlı manifestler depot anahtarı istenmeden doğrulanamaz olarak raporlanır.
- Windows'ta "Dosyaları doğrula" düğmesinin görünümü, klavye davranışı ve yüksek DPI kontrolü; gerekirse duman testine eklenmesi.
- Sahiplik kayıtlarını değiştirmeme, sahte lisans üretmeme kuralı korunur.

## Aşama 5 – İndirme yönetimi (planlandı)

- Steam'in desteklediği istemci işlevleri ve resmî arayüzlerle kuyruk yönetimi; desteklenmeyen işlemler açıkça belirtilir.
- Durumlar: Kuyrukta, Steam bekleniyor, İndiriliyor, Duraklatıldı, Kuruluyor, Doğrulanıyor, Tamamlandı, Başarısız.
- Hız/ileri dönüş/ilerleme gösterimi yalnızca gerçek veri varsa; asla sahte ilerleme yok.
- Bağlantı kesintisinden sonra yeniden deneme, hız sınırı (Steam tarafından destekleniyorsa), indirme geçmişi (yeni SQLite geçişi).
- `ProjectFree.Downloads` projesi.
- Yetkisiz manifest/depot indirme, lisans atlatma veya DRM kaldırma kesinlikle kapsam dışıdır.

## Aşama 6 – Doğrulama, onarma ve yedekleme (planlandı)

- Steam doğrulama işlemini başlatma; ilerleme yalnızca erişilebilirse gösterilir.
- `ProjectFree.Library` üzerinden eksik dosya raporu; onarma Steam'e devredilir.
- `ProjectFree.Backups`: seçili oyunları yedekleme, gerekli alan hesabı, ilerleme, bütünlük kontrolü (SHA-256), geri yükleme, geçmiş, açık hatalar.
- Yedeklere Steam hesap bilgisi/oturum sırrı eklenmez.
- Yedekleme/geri yükleme öncesi kullanıcı onayı ve hedef yol doğrulaması.

## Aşama 7 – Depot ve manifest bilgi ekranları (planlandı)

- Yetkili, salt okunur metaveri görünümü: depot kimlikleri, manifest kimlikleri, build ve içerik sürümü bilgileri (yalnızca yerel olarak erişilebilen veya herkese açık kaynaklardan gelen bilgiler).
- Lua çalıştırma yok; içe aktarılan yapılandırmalar güvenilmeyen veri olarak işlenir.
- Lisans aşma veya yetkisiz indirme amacı yoktur.

## Aşama 8 – Güvenlik, tanılama ve yerelleştirme (kısmi)

Tamamlananlar:

- Günlük maskeleme, parametreli SQL, yol doğrulama, VDF sınırları, bozuk veritabanı koruması.
- TR/EN yerelleştirme ve tema sistemi.
- Güvenlik testleri (62).

Kalanlar:

- Kayıt görüntüleyici (filtreleme, düzey seçimi).
- Kişisel bilgilerden arındırılmış tanılama raporu dışa aktarma ve önizleme.
- Bağımlılık güvenlik taramasını CI'ya ekleme.
- Güvenlik notlarının ürün içinde ilgili ekranlarda gösterilmesi (temel notlar zaten var).

## Aşama 9 – Paketleme, güncelleme ve son testler (planlandı)

- MSIX veya WiX/Inno Setup ile kurulum paketi; `installer/` klasörü bu aşamada gerçek içerikle doldurulacak.
- Kod imzalama ve dijital olarak imzalanmış güncelleme doğrulaması.
- Windows 10/11, farklı DPI ve çoklu monitör testleri.
- Performans ölçümleri (açılış süresi, bellek, büyük kütüphane).
- Sürüm notları ve dağıtım.

## Bu teslimde bilinen sınırlamalar

1. WPF arayüzü Linux'ta çalıştırılamadı; gerçek ekran görüntüsü yoktur. Windows CI'daki duman testi (run #5 ve run #7) gerçek EXE'yi başlatıp dokuz sayfayı gezdi ve geçti; güncellenmiş duman testi arama sayfasında `StoreIdleTitleText` başlığını doğruladı. Görsel yerleşim, yazı tipleri, kapak görseli yükleme, kütüphanedeki "Dosyaları doğrula" düğmesi ve yüksek DPI Windows'ta bir insan tarafından hâlâ kontrol edilmelidir.
2. Gerçek Steam istemcisiyle algılama ve gerçek oyun manifestleriyle kütüphane taraması denenmedi; kütüphane ve dosya doğrulama testleri geçici sahte klasörler ve sentetik depot manifestleriyle, Windows CI'daki duman testi ise boş sahte bir Steam klasörüyle çalışır. Dosya doğrulaması protobuf/ZIP depot manifestlerini destekler; eski Steam3 v4 biçimi desteklenmez ve şifreli dosya adları doğrulanamaz olarak raporlanır.
3. Steam mağaza API'si gerçek uç noktaya karşı isteğe bağlı testle bir kez doğrulandı (AppID 620, 16 Aralık 2026); yaygın hata senaryoları sahte HTTP yanıtlarıyla test edilir. Steam hesap entegrasyonu ve diğer planlanan modüller yoktur.
4. Güncelleme imzalama, yükleyici ve tanılama dışa aktarma yoktur.
5. Kullanıcı verilerini, oyun dosyalarını veya sahiplik kayıtlarını silen/değiştiren işlem yoktur; onay akışı yalnızca oyun başlatma ve kurulum klasörü açma içindir. Dosya doğrulaması salt okunurdur ve onay istemez.

## Sonraki adım için öneri

Windows CI run #7 (`5d7bb74`) depot manifest doğrulaması dahil tüm adımlarıyla geçti. Ardından Windows'ta `dotnet run --project src/ProjectFree.App -c Release` ile uygulamayı açın. Kütüphane sayfasında bir oyunda "Dosyaları doğrula" düğmesini deneyin; eksik bir dosya ve aynı boyutlu değiştirilmiş bir dosyayla sonucu kontrol edin. Oyun Arama sayfasında AppID 620 aramasını ve çevrimdışı önbellek etiketini, kütüphanede arama/filtre/sıralama ve onaylı başlatmayı kontrol edin. Sonraki geliştirme adımı Aşama 5 veya Aşama 2 görsel kapanışı olabilir.
