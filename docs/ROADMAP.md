# Project Free – Yol Haritası ve Durum

Bu belge, geliştirme aşamalarının hangi bölümünün tamamlandığını, hangisinin kısmi olduğunu ve sıradaki işlerin ne olduğunu gösterir. "Tamamlandı" ifadesi yalnızca gerçekten uygulanan ve test edilen işler için kullanılır.

## Aşama durumu

| Aşama | Kapsam | Durum |
| --- | --- | --- |
| 1 | Proje temeli ve mimari | **Tamamlandı** |
| 2 | Ana arayüz ve tasarım sistemi | **İlk sürüm tamamlandı**; planlanan sayfalar henüz yer tutucu |
| 3 | Steam algılama ve AppID arama | **Kısmi**: Steam algılama tamamlandı; AppID arama yapılmadı |
| 4 | Yerel oyun kütüphanesi | Başlanmadı |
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
- Türkçe ve İngilizce; çalışma zamanında dil değiştirme; 219 kaynak anahtarı.
- Kontrol Paneli: gerçek Steam özeti, işlem geçmişi, yol haritası, güvenlik notu.
- Steam Algılama sayfası: durum, ayrıntılar, kütüphaneler, yardım.
- Ayarlar, Hakkında ve planlanan modüller için dürüst bilgilendirme sayfaları.
- Tasarım sistemi: düğmeler, kartlar, girdiler, gezinme, rozetler, tipografi, odak stilleri, simgeler.
- View model'ler WPF'ten bağımsız `ProjectFree.Presentation` projesine ayrıldı; Steam durum ve ayarlar view model'leri için 21 birim testi eklendi (birim testleri toplamı 68).
- Gerçek `ProjectFree.exe` dosyasını UI Automation ile başlatıp dokuz ana sayfayı gezen duman testi (`tests/ProjectFree.UiSmokeTests`) ve Windows CI iş akışı (`.github/workflows/windows-ci.yml`) eklendi. Duman testi bu geliştirme ortamında (Linux) yalnızca derlendi; Windows'ta ilk çalıştırması henüz yapılmadı.

Sonraki işler (Arayüz):

- Windows CI'da eklenen duman testinin ilk çalıştırmasını gözlemlemek ve Windows'a özgü sorun çıkarsa düzeltmek.
- Windows'ta gerçek açılış, yerleşim, yazı tipi, yüksek DPI ve klavye gezinmesi kontrolü.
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

## Aşama 4 – Yerel oyun kütüphanesi (planlandı)

- `appmanifest_*.acf` dosyalarından yüklü oyunları okuma (AppID, ad, kurulum klasörü, boyut, durum).
- Proje `ProjectFree.Library` olarak eklenecek.
- Arama, filtreleme, isme/kurulum durumuna göre sıralama.
- Oyunu Steam üzerinden başlatma (`steam://rungameid/<appid>`) ve klasörü açma; kullanıcı onayı ve yol doğrulamasıyla.
- Eksik/hasarlı kurulum tespiti (dosya listesiyle karşılaştırma yalnızca güvenilir yerel manifestler üzerinden).
- Sahiplik kayıtlarını değiştirmeme, sahte lisans üretmeme.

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
- Güvenlik testleri (36).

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

1. WPF arayüzü Linux'ta çalıştırılamadı; gerçek ekran görüntüsü yoktur. XAML derlendi ve kaynak anahtarları denetlendi, ancak görsel doğrulama Windows'ta yapılmalıdır.
2. Gerçek Steam istemcisiyle algılama denenmedi; kayıt defteri ve süreç yoklayıcı kodu Windows'ta ilk kez çalışacaktır.
3. Steam hesap entegrasyonu, AppID arama ve diğer planlanan modüller yoktur.
4. Güncelleme imzalama, yükleyici ve tanılama dışa aktarma yoktur.
5. Kullanıcı verilerini silen/değiştiren işlemler bu sürümde yoktur; bu nedenle onay akışı gerektiren bir işlem de yoktur.

## Sonraki adım için öneri

Windows üzerinde `dotnet run --project src/ProjectFree.App -c Release` ile uygulamayı açın; kontrol paneli, Steam sayfası, ayarlar (tema/vurgu/dil) ve Steam'in kurulu olduğu makinede "Tekrar Algıla" akışını kontrol edin. Bulunan görsel veya davranış sorunları Aşama 2 kapanışında düzeltilmeli; ardından Aşama 3'ün AppID arama kısmına geçilmelidir.
