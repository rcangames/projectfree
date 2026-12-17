# Project Free

Project Free, Steam istemcisiyle çalışan bağımsız bir Windows masaüstü oyun yönetimi uygulamasıdır.
Bu depo, ürünün aşamalı geliştirmesinin ilk teslimlerini içerir: çözüm mimarisi, temel altyapı, modern arayüz, Steam kurulumu ve kütüphane algılama, AppID ile oyun arama, yerel oyun kütüphanesi, salt okunur dosya doğrulaması ve otomatik testler.

> Project Free, Valve Corporation ile bağlantılı değildir ve Steam'in resmî bir ürünü değildir.
> Steam, Valve Corporation'ın ticari markasıdır.

## Bu sürümde gerçekten çalışanlar

- **Çözüm ve katmanlar:** Domain, Core, Infrastructure, Steam, Library, Presentation, UI ve App projeleri; MVVM, dependency injection, async/await. View model'ler WPF'ten bağımsız `Presentation` projesindedir.
- **Yerel veri:** SQLite veritabanı, sıralı ve işlemsel şema geçişleri (`PRAGMA user_version`), bozuk veritabanını silmeden kenara alma ve yeniden oluşturma.
- **Ayarlar:** Tema (koyu/açık), vurgu rengi (6 hazır renk + özel HEX), dil (Türkçe/İngilizce) ve son Steam yolu SQLite'ta saklanır.
- **Tema sistemi:** Tüm renkler `DynamicResource` ile bağlıdır. Tema veya vurgu rengi değişince uygulamanın tamamı anında güncellenir.
- **Yerelleştirme:** 336 anahtarlık gömülü `.resx` kaynakları; dil uygulama yeniden başlatılmadan değişir. XAML'deki sabit metinler `{loc:Loc Anahtar}` ile bağlanır.
- **Steam algılama:** Kayıt defteri (HKCU `SteamPath`, HKLM `InstallPath`), standart klasörler ve `PROJECTFREE_STEAM_PATH` ortam değişkeni; kayıtlı son yolun öncelikli denenmesi.
- **Kütüphane algılama:** `steamapps\libraryfolders.vdf` dosyasını güvenli bir KeyValues ayrıştırıcıyla okur; hem güncel hem eski biçimi destekler. Kurulum klasörü her zaman listeye eklenir; her klasörün erişilebilirliği ve listelenen uygulama sayısı raporlanır.
- **İstemci durumu:** `steam` işlemi üzerinden çalışıyor/çalışmıyor bilgisi.
- **AppID ile oyun arama:** Steam'in herkese açık mağaza API'sinden (`store.steampowered.com/api/appdetails`) AppID doğrulanır; ad, tür, kısa açıklama, kapak görseli, geliştirici, yayıncı, türler, desteklenen platformlar, çıkış tarihi, fiyat ve desteklenen diller gösterilir. İstekler yalnızca HTTPS ile sabit alan adına gider; yönlendirme izlenmez, çerez kullanılmaz, zaman aşımı 10 saniyedir, geçici hatalarda en fazla 3 deneme yapılır ve yanıt 1 MiB ile sınırlıdır. Sonuçlar dil başına SQLite önbelleğinde (`store_game_cache`) 24 saat taze tutulur; ağ hatasında eski önbellek açıkça "çevrimdışı önbellek" etiketiyle gösterilir. Oyun sahipliği doğrulanmaz ve bu durum ekranda açıkça yazılır.
- **Yerel oyun kütüphanesi:** Erişilebilir Steam kütüphanelerindeki `appmanifest_*.acf` dosyalarından yüklü oyunlar (AppID, ad, klasör, disk boyutu, `StateFlags` durumu) okunur. Arama, kurulum durumuna göre filtreleme, isme/boyuta göre sıralama, kullanıcı onayıyla Steam üzerinden başlatma (`steam://rungameid/<appid>`) ve doğrulanmış kurulum klasörünü açma vardır. Bozuk, geçersiz veya geçiş yolu içeren manifestler atlanır; tam kurulu görünen bir oyunun klasörü diskte yoksa veya boşsa "Kurulum klasörü eksik" olarak işaretlenir. Her oyun için isteğe bağlı **Dosyaları doğrula** işlemi, `appmanifest` içindeki `InstalledDepots` kayıtlarından depot ve manifest kimliklerini okur; `steamapps/depotcache` altındaki yerel depot manifestlerindeki dosya listesiyle diskteki dosyaları boyut ve SHA-1 ile karşılaştırır. Eksik, boyutu farklı, içeriği farklı veya okunamayan dosyalar raporlanır. Eksik, geçersiz, desteklenmeyen veya şifreli dosya adları içeren manifestler açıkça "kontrol edilemedi" olarak gösterilir. Doğrulama salt okunurdur; oyun dosyalarına ve sahiplik kayıtlarına yazılmaz.
- **Hata durumları:** Bulunamadı, erişim reddedildi, geçersiz kurulum ve beklenmeyen hata ayrı mesajlarla gösterilir.
- **Kayıtlar:** Günlük JSON-lines dosyaları; gizli bilgi, e-posta, Steam kimliği ve kullanıcı klasörü adlarını maskeleyen filtre. Yazma işlemi arka plan kanalında yapılır.
- **İşlem geçmişi:** Uygulama başlangıcı, Steam algılama sonuçları ve ayar değişiklikleri SQLite'ta tutulur; kontrol panelinde son 8 işlem görünür.
- **Arayüz:** Özel başlık çubuğu, kenar çubuğu, kontrol paneli, Steam algılama sayfası, ayarlar ve hakkında sayfaları; planlanan modüller için açıkça "işlevsel değil" diyen bilgilendirme sayfaları.

## Bu sürümde henüz olmayanlar

Aşağıdaki özellikler için **çalışan düğme veya sahte ilerleme çubuğu yoktur**. Kenar çubuğunda "Planlandı" rozetiyle görünürler ve yalnızca bilgilendirme sayfası açar:

- İndirme kuyruğu, duraklatma/devam ettirme, hız sınırı, indirme geçmişi (Aşama 5)
- Steam'in kendi doğrulama/onarım işlemi, yedekleme ve geri yükleme (Aşama 6); yerel salt okunur dosya doğrulaması bu sürümde vardır
- Depot ve manifest bilgi ekranları (Aşama 7)
- Kayıt görüntüleyici ve tanılama raporu dışa aktarma (Aşama 8)
- Kurulum paketi / imzalı güncelleme (Aşama 9)
- Steam hesap entegrasyonu: bu sürüm yalnızca yerel Steam kurulumunu algılar; hesap, Steam Guard veya oturum belirteci işlemez.

## Neden WPF?

- **Kararlı ve desteklenen:** WPF, .NET 10 LTS'nin Windows Desktop paylaşılan çatısının parçasıdır; ayrı bir Windows App SDK sürümüyle uyumluluk sorunu çıkarmaz.
- **Tek paket, düşük karmaşıklık:** WinUI 3 genellikle Windows App SDK, MSIX paketleme ve ek dağıtım adımları ister. WPF, klasik bir Win32 masaüstü EXE'si olarak Windows 10 ve 11'de doğrudan çalışır.
- **Olgun MVVM ve veri bağlama:** `DataTemplate`, `DynamicResource`, komutlar ve doğrulama için ihtiyaç duyulan her şey çerçevede vardır; ek UI kütüphanesi gerekmez.
- **Windows Forms değildir:** Özel stiller, vektör simgeler, yüksek DPI farkındalığı (`PerMonitorV2`) ve tutarlı tasarım sistemi WPF şablonlarıyla kurulmuştur.
- **Test edilebilirlik:** İş mantığı ve view model'ler `net10.0` sınıf kütüphanelerindedir (`Presentation` dahil); WPF yalnızca görünümler, tema ve App katmanındadır.

## Teknolojiler ve bağımlılıklar

- C# / .NET 10 LTS (`net10.0`, UI ve App için `net10.0-windows`)
- WPF (özel tasarım sistemi, harici UI kütüphanesi yok)
- SQLite: `Microsoft.Data.Sqlite` 10.0.16
- DI ve günlükleme: `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.Logging` 10.0.16
- Test: xUnit 2.9.3, `Microsoft.NET.Test.Sdk` 18.13.0

Sürümler `Directory.Packages.props` içinde merkezî olarak sabitlenmiştir.

## Gereksinimler

- Windows 10 (64-bit) veya Windows 11 (64-bit)
- .NET 10 SDK (10.0.100 veya üzeri bir 10.0 özellik sürümü)

## Derleme, çalıştırma ve test

Windows PowerShell:

```powershell
dotnet build ProjectFree.sln -c Release
dotnet test ProjectFree.sln -c Release --no-build
dotnet run --project src/ProjectFree.App -c Release
```

Gerçek `ProjectFree.exe` dosyasını başlatıp ana sayfaları UI Automation ile gezen duman testi Windows'ta ayrıca çalıştırılır. Proje ana çözüme dahil değildir; Linux'ta yalnızca derlenir:

```powershell
dotnet build tests/ProjectFree.UiSmokeTests/ProjectFree.UiSmokeTests.csproj -c Release
dotnet test tests/ProjectFree.UiSmokeTests/ProjectFree.UiSmokeTests.csproj -c Release --no-build
```

Duman testi, çözümün Release derlemesindeki EXE'yi bulur (`src\ProjectFree.App\bin\Release\net10.0-windows\win-x64\ProjectFree.exe`). Farklı bir konum için `PROJECTFREE_APP_EXE` ortam değişkenini kullanın. Test, geçici bir `PROJECTFREE_DATA_DIR` ve sahte bir `PROJECTFREE_STEAM_PATH` (içinde `steam.exe` ve `steamapps` bulunan bir klasör) ile çalışır; gerçek verilerinize veya Steam kurulumunuza dokunmaz.

Linux üzerinde yalnızca derleme ve çözümdeki testler çalıştırılabilir (WindowsDesktop çalışma zamanı yoktur, arayüz açılamaz):

```bash
dotnet build ProjectFree.sln -c Release
dotnet test ProjectFree.sln -c Release --no-build
```

`EnableWindowsTargeting` özelliği, WPF projelerinin Windows dışında derlenmesini sağlar. Bu bir çapraz derleme kolaylığıdır; uygulamanın çalışması için Windows gerekir.

## Bu geliştirme ortamında doğrulama

Çalışma, Linux tabanlı geliştirme ortamında .NET SDK **10.0.405** ile doğrulandı:

| Kontrol | Sonuç |
| --- | --- |
| `ProjectFree.sln` Release derlemesi | Başarılı, 0 uyarı, 0 hata |
| Birim testleri | 179 / 179 geçti (Steam durum, ayarlar, oyun kütüphanesi, depot manifest ayrıştırma, dosya doğrulama ve mağaza arama view model testleri dahil) |
| Entegrasyon testleri | 19 / 19 geçti (SQLite mağaza önbelleği, geçiş 2 ve simüle depot manifest doğrulaması dahil) |
| Güvenlik testleri | 62 / 62 geçti (mağaza API'si, depot manifest yol güvenliği ve boyut sınırları dahil) |
| Toplam çözüm testi | **260 / 260 geçti** |
| İsteğe bağlı canlı mağaza API testi | Geçti (`PROJECTFREE_LIVE_STEAM_API=1`, AppID 620, 16 Aralık 2026) |
| UI duman testi projesinin derlemesi | Başarılı, 0 uyarı, 0 hata |
| UI duman testinin çalıştırılması | **Windows CI'da geçti** (GitHub Actions run #5 ve run #7, 16–17 Aralık 2026); güncellenmiş duman testi arama sayfasında `StoreIdleTitleText` başlığını doğruladı |
| WPF arayüzünün çalıştırılması | **Windows CI'da geçti** (gerçek EXE başlatıldı, dokuz ana sayfa gezildi, run #5); arama ekranının görsel yerleşimi Windows'ta bir insan tarafından henüz görülmedi |
| Gerçek Steam istemcisiyle test | **Yapılamadı**: ortamda Steam yok; algılama mantığı geçici klasörlerle simüle edildi |
| Gerçek ekran görüntüsü | **Üretilemedi**: uygulama bu ortamda başlatılamıyor |

Windows'ta gerçek EXE'yi başlatan duman testi ve diğer tüm testler `.github/workflows/windows-ci.yml` iş akışıyla `windows-latest` üzerinde çalışır: Release derlemesi, çözüm testleri, duman testi ve sonuç artefaktı. 17 Aralık 2026'da yapılan son kod çalıştırmasında ([Windows CI #7](https://github.com/rcangames/projectfree/actions/runs/50082649235), commit `5d7bb74`, depot manifest doğrulaması dahil) tüm adımlar başarılı oldu; duman testi gerçek EXE'yi başlatıp geçti. Önceki kod çalıştırması [Windows CI #5](https://github.com/rcangames/projectfree/actions/runs/49855174583) (`004b4f7`) tüm adımlarında duman testi arama sayfasında başlangıç başlığını (`StoreIdleTitleText`) ve kütüphane sayfasında boş kütüphane başlığını (`LibraryEmptyTitleText`) doğruladı. Belge commit'i için yapılan run #6 (`7b17f6b`) da geçti. İş akışındaki "Verify test results" adımı, duman testi TRX sonucunda en az bir test bulunmasını ve tüm testlerin geçmesini şart koşar. Kütüphanedeki yeni "Dosyaları doğrula" düğmesi duman testinde yoktur; görünümü Windows'ta bir insan tarafından kontrol edilmelidir.

Kod, XAML derlemesi ve testler doğrulanmıştır. Arayüzün gerçek Windows'ta ilk açılışı, yerleşimi, yazı tipleri ve fare/klavye davranışı henüz bir insan tarafından görülmemiştir. Windows'ta ilk çalıştırmada kontrol edilmesi gerekenler için [docs/ROADMAP.md](docs/ROADMAP.md) dosyasına bakın.

## Proje yapısı

```text
ProjectFree/
├── ProjectFree.sln
├── Directory.Build.props / Directory.Packages.props / global.json
├── README.md
├── LICENSE
├── .github/workflows/windows-ci.yml # Windows derleme, test ve UI duman testi
├── docs/
│   ├── ARCHITECTURE.md
│   ├── SECURITY.md
│   ├── STEAM_INTEGRATION.md
│   └── ROADMAP.md
├── src/
│   ├── ProjectFree.Domain/          # Modeller, enum'lar, kalıcı işlem kodları
│   ├── ProjectFree.Core/            # Soyutlamalar, tercih ve yerelleştirme servisleri, .resx
│   ├── ProjectFree.Infrastructure/  # SQLite, geçişler, mağaza önbelleği, dosya günlükçüsü, maskeler, AppPaths
│   ├── ProjectFree.Steam/           # VDF ayrıştırıcı, algılama servisi, Steam mağaza API istemcisi ve oyun arama servisi
│   ├── ProjectFree.Library/         # appmanifest ve depot manifest ayrıştırıcı, oyun tarama, salt okunur dosya doğrulama, Steam ile başlatma
│   ├── ProjectFree.Presentation/    # WPF'siz view model'ler, komutlar, IThemeService (net10.0)
│   ├── ProjectFree.UI/              # WPF görünümleri, tema, dönüştürücüler ve tasarım sistemi
│   └── ProjectFree.App/             # Giriş noktası, DI kompozisyonu, manifest, uygulama simgesi
├── tests/
│   ├── ProjectFree.UnitTests/       # 179 test (view model, kütüphane, depot manifest ve mağaza API testleri dahil)
│   ├── ProjectFree.IntegrationTests/# 19 test (SQLite, simüle Steam algılama, kütüphane tarama, depot manifest doğrulaması ve mağaza önbelleği)
│   ├── ProjectFree.SecurityTests/   # 62 test (maskeleme, yol güvenliği, SQL enjeksiyonu, manifest geçişi, depot manifest sınırları, mağaza API sınırları)
│   └── ProjectFree.UiSmokeTests/    # Windows'ta gerçek EXE'yi UI Automation ile gezer (çözüm dışı)
└── installer/README.md              # Paketleme aşamasının planı (henüz yükleyici yok)
```

İstenen `ProjectFree.Downloads`, `ProjectFree.Backups` ve `ProjectFree.Security` projeleri, ilgili aşamalar başlayınca gerçek kodla oluşturulacaktır. Bu sürümde boş proje açılmamıştır. Güvenlik testleri ve günlük maskeleme gibi bu aşamada gerekli parçalar Core/Infrastructure içinde gerçek kod olarak bulunur.

## Çalışma zamanı verileri

Varsayılan konum: `%LOCALAPPDATA%\ProjectFree`

- `projectfree.db`: ayarlar, işlem geçmişi ve herkese açık mağaza metaverisi önbelleği (Steam şifresi, çerezi veya belirteci **saklanmaz**)
- `logs\projectfree-YYYYMMDD.log`: maskelenmiş JSON-lines kayıtları (7 gün saklanır)
- `backups\`: yedekleme modülü için ayrılmış klasör (henüz kullanılmıyor)

Ortam değişkenleri:

- `PROJECTFREE_DATA_DIR`: Mutlak bir klasöre ayarlanırsa yerel veriler oraya yazılır (taşınabilir kullanım ve testler).
- `PROJECTFREE_STEAM_PATH`: `steam.exe` dosyasını içeren klasöre ayarlanırsa Steam algılamada ilk sırada denenir.

## Belgeler

- [Mimari](docs/ARCHITECTURE.md)
- [Güvenlik](docs/SECURITY.md)
- [Steam entegrasyonu](docs/STEAM_INTEGRATION.md)
- [Yol haritası ve durum](docs/ROADMAP.md)

## Lisans

[MIT](LICENSE)
