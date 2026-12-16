# Project Free – Yol Haritası ve Durum

Bu belge, geliştirme aşamalarının hangi bölümünün tamamlandığını, hangisinin kısmi olduğunu ve sıradaki işlerin ne olduğunu gösterir. "Tamamlandı" ifadesi yalnızca gerçekten uygulanan ve test edilen işler için kullanılır.

## Aşama durumu

| Aşama | Kapsam | Durum |
| --- | --- | --- |
| 1 | Proje temeli ve mimari | **Tamamlandı** |
| 2 | Ana arayüz ve tasarım sistemi | **İlk sürüm tamamlandı**; planlanan sayfalar henüz yer tutucu |
| 3 | Steam algılama ve AppID arama | **Kısmi**: Steam algılama tamamlandı; AppID arama yapılmadı |
| 4 | Yerel oyun kütüphanesi | **Kısmi**: manifest okuma, klasör varlık kontrolü, listeleme, arama, filtre, sıralama, onaylı başlatma ve klasör açma var; depot manifest dosya listesiyle tam doğrulama yok |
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
- Türkçe ve İngilizce; çalışma zamanında dil değiştirme; 264 kaynak anahtarı.
- Kontrol Paneli: gerçek Steam özeti, işlem geçmişi, yol haritası, güvenlik notu.
- Steam Algılama sayfası: durum, ayrıntılar, kütüphaneler, yardım.
- Ayarlar, Hakkında ve planlanan modüller için dürüst bilgilendirme sayfaları.
- Tasarım sistemi: düğmeler, kartlar, girdiler, gezinme, rozetler, tipografi, odak stilleri, simgeler.
- View model'ler WPF'ten bağımsız `ProjectFree.Presentation` projesine ayrıldı; Steam durum ve ayarlar view model'leri için 21 birim testi eklendi (birim testleri toplamı 68).
- Gerçek `ProjectFree.exe` dosyasını UI Automation ile başlatıp dokuz ana sayfayı gezen duman testi (`tests/ProjectFree.UiSmokeTests`) ve Windows CI iş akışı (`.github/workflows/windows-ci.yml`) eklendi. Duman testi Windows CI'da ilk kez 16 Aralık 2026'da çalıştı ve geçti (run #2). Kütüphane boş başlığını doğrulayan güncellenmiş duman testi 16 Aralık 2026'da run #3'te geçti. CI'daki "Verify test results" adımı ana testlerin hatasız olmasını ve duman testi TRX sonucunun en az bir geçen test içermesini zorunlu kılar. Bu Linux ortamında duman testi yalnızca derlenir.

Sonraki işler (Arayüz):

- Windows'ta gerçek açılış, yerleşim, yazı tipi, yüksek DPI ve klavye gezinmesi kontrolü (duman testi geçti; görsel kontrol henüz yapılmadı).
- Küçük pencere genişliklerinde taşma/kesilme düzeltmeleri.
- Koyu kaydırma çubuğu ve ince geçiş animasyonları (isteğe bağlı).
- Ekran okuyucu etiketlerinin kapsamlı gözden geçirilmesi.

## Aşama 3 – Steam algılama ve AppID arama (kısmi)

Tamamlananlar:

- Kurulum algılama (kayıtlı yol, ortam değişkeni, kayıt defteri, standart klasörler).
- Kütüphane klasörleri ve erişilebilirlik durumu.
- İstemci çalışma durumu.
- Hata sınıfları, işlem geçmişi, günlükleme.
- Simülasyon testleri ve birim testleri.

Kalanlar:

- Steam mağaza API'sinden herkese açık oyun bilgisi (AppID doğrulama, ad, kapak, açıklama, desteklenen işletim sistemleri, metaveri).
- Yalnızca HTTPS, zaman aşımı, geçici hatalarda sınırlı yeniden deneme, yanıt boyutu sınırı.
- Oyun metaverisi için SQLite önbelleği (geçiş 2) ve çevrimdışı gösterim.
- Sahiplik bilgisinin yalnızca yasal olarak erişilebilen yollarla ve açık bir etiketle gösterilmesi.
- Oyun detayları sayfası ve arama sayfası.
- Ağ hataları için birim testleri; gerçek Steam API'sine karşı isteğe bağlı entegrasyon testi (ortam değişkeniyle açılır).

## Aşama 4 – Yerel oyun kütüphanesi (kısmi)

Tamamlananlar:

- `ProjectFree.Library` projesi eklendi.
- `AppManifestParser`: `appmanifest_<AppID>.acf` dosyalarından AppID, ad, kurulum klasörü, disk boyutu, `StateFlags` ve son güncelleme zamanı okunur. AppID dosya adıyla eşleşmelidir; `installdir` tek güvenli klasör adı olmalıdır, geçiş yolları ve ayraçlar reddedilir.
- `GameLibraryService`: erişilebilir kütüphanelerin `steamapps` klasörlerini tarar; bozuk, büyük, geçersiz veya yinelenen manifestleri atlar; kütüphane başına en fazla 5000 manifest ve 1 MiB dosya sınırı uygular.
- Oyun Kütüphanesi sayfası: oyun listesi, ad/AppID arama, Tümü/Kurulu/İlgi gerektiriyor filtresi, Ad A–Z/Ad Z–A/En büyük önce sıralaması, boş ve hata durumları.
- `SteamGameLauncher`: oyunu `steam://rungameid/<appid>` ile başlatır; kurulum klasörünü yalnızca kütüphanenin `steamapps/common` klasörü içindeyse ve klasör varsa açar.
- Her iki işlem öncesi kullanıcı onayı istenir (`IConfirmationService`, WPF'te `DialogConfirmationService`).
- `StateFlags` bayraklarına göre Kurulu / Güncelleme gerekli / Eksik veya hasarlı durumu gösterilir.
- Kurulum klasörü denetimi: her oyunun `steamapps/common/<installdir>` klasörünün diskte var ve boş olmaması kontrol edilir. Klasör yoksa veya boşsa oyun "Kurulum klasörü eksik" olarak işaretlenir ve eksik/hasarlı sayılır. Klasör okunamazsa yanlış sonuç vermemek için kontrol atlanır.
- Birim, entegrasyon ve güvenlik testleri eklendi (manifest ayrıştırma, tarama, eksik/boş klasör, view model, geçiş yolu reddi); toplam 160 test.
- Duman testi kütüphane sayfasında boş kütüphane başlığını doğrular; 16 Aralık 2026'da Windows CI run #3'te geçti.

Kalanlar:

- Eksik/hasarlı dosya tespiti için Steam'in yerel depot manifest dosyalarındaki (`depotcache` veya kütüphane altındaki `depotcache`) dosya listesiyle karşılaştırma (şu an yalnızca manifest bayrakları ve klasör varlığı/boş olmama kontrolü kullanılır; şifreli dosya adları ve eksik depot manifestleri ayrıca ele alınmalıdır).
- Gerçek Steam kurulumunda ve gerçek oyunlarla manuel doğrulama.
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
- Güvenlik testleri (44).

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

1. WPF arayüzü Linux'ta çalıştırılamadı; gerçek ekran görüntüsü yoktur. Windows CI'daki duman testi gerçek EXE'yi başlatıp dokuz sayfayı gezdi ve geçti; ancak görsel yerleşim, yazı tipleri ve yüksek DPI hâlâ Windows'ta bir insan tarafından kontrol edilmelidir.
2. Gerçek Steam istemcisiyle algılama ve gerçek oyun manifestleriyle kütüphane taraması denenmedi; kütüphane testleri geçici sahte klasörlerle, Windows CI'daki duman testi ise boş sahte bir Steam klasörüyle çalışır. Klasör denetimi yalnızca varlık ve boş olmama durumuna bakar; dosya bazında doğrulama yoktur.
3. Steam hesap entegrasyonu, AppID arama ve diğer planlanan modüller yoktur.
4. Güncelleme imzalama, yükleyici ve tanılama dışa aktarma yoktur.
5. Kullanıcı verilerini silen/değiştiren işlemler bu sürümde yoktur; bu nedenle onay akışı gerektiren bir işlem de yoktur.

## Sonraki adım için öneri

Windows üzerinde `dotnet run --project src/ProjectFree.App -c Release` ile uygulamayı açın; kütüphane sayfasında gerçek Steam oyunlarının listelendiğini, arama/filtre/sıralamayı, onaylı başlatma ve klasör açmayı, Steam kapalıyken davranışı ve görsel yerleşimi kontrol edin. Ardından Aşama 2'nin görsel kapanışı ve Aşama 3'ün AppID arama kısmı ele alınmalıdır.
