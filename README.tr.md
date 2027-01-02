<div align="center">

<img src="logo/stemline-banner.png" alt="Stemline" width="420">

<img src="logo/se-256.png" alt="Stemline logosu" width="96" height="96">

# Stemline

© 2027-2028 QuityRolled

**Bağımsız açık kaynaklı vokal ayrım uygulaması — Windows ve Linux için .NET 8 ve Avalonia ile yazıldı.**
[![Sürüm](https://img.shields.io/github/v/release/Phontonics/Stemline?label=s%C3%BCr%C3%BCm&color=3FA9FF&style=flat-square)](https://github.com/Phontonics/Stemline/releases)
[![Lisans](https://img.shields.io/badge/lisans-MIT-0e1320?style=flat-square)](LICENSE)
[![Derleme](https://img.shields.io/github/actions/workflow/status/Phontonics/Stemline/build.yml?branch=main&style=flat-square)](https://github.com/Phontonics/Stemline/actions/workflows/build.yml)
[![Platformlar](https://img.shields.io/badge/platformlar-Windows%20x64%20%7C%20Linux%20x64-3EE08F?style=flat-square)](#indirme)
![.NET](https://img.shields.io/badge/.NET-8.0-3FA9FF?style=flat-square)
[![English](https://img.shields.io/badge/README-English-98A4C2?style=flat-square)](README.md)

[İndirme](#indirme) · [Özellikler](#özellikler) · [Değişiklik kaydı](CHANGELOG.md)

</div>

## Genel bakış

Stemline bağımsız bir vokal ayrım uygulamasıdır. Şarkıları vokal, instrumental ve diğer stemlere ayıran insanlar için ücretsiz, açık kaynak bir masaüstü uygulamasıdır. MVSep'in canlı model kataloğundan zincirler kurar, bunları preset veya grafik preseti olarak kaydeder ve hızlı slotlardan çalıştırırsınız. Windows x64 ve Linux x64 üzerinde çalışır, kendi MVSep API anahtarınızı kullanır ve .NET kurulumu gerektirmez. Kaynak kodu MIT lisansıyla açıktır.

## Özellikler

### Ayrım

- MVSep API'siyle özel vokal ayrım zincirleri kurun. MVSep'in canlı model listesinden (şu an 141 model, kategoriye göre gruplu) model seçin ve her modelin add_opt seçeneklerini ayarlayın.
- Varsayılan **Standart vokal zinciri**: Demucs4 HT → DeEffect → Clean Vocals. 1. adım giriş ayrımıdır; sonraki her adım önceki adımın çıktısını girdi alır.
- **Şarkı ekle** ile dosya ekleyin, dosyaları pencereye sürükleyin veya dosya yolu yapıştırın. Desteklenen biçimler: MP3, WAV, FLAC, OGG, WEBM, M4A, AAC, MP4.
- Şarkılar sırayla işlenir; ilerleme ve ham log gösterilir. İş yarıda kalırsa **Kaldığın yerden devam et** tamamlanan adımları atlar ve yarım kalan MVSep işini sürdürür.
- Ayarlar'dan sunucu (varsayılan Global otomatik yönlendirme), istek zaman aşımı ve çıktı klasörü seçilir. Model listesi önbelleğe alınır; ağ başarısız olursa dahili listeye düşer.

### Presetler

- **Preset maker:** adımları sırayla ekleyin. Her adım bir model, add_opt seçenekleri ve çıktı biçimidir (WAV 16-bit veya FLAC 16-bit). Kaydetme, yeniden adlandırma, kopyalama, silme, sıralama ve yeni kaydetme vardır.
- **Hızlı slotlar 1–9:** boş slota tıklamak seçili preseti atar. Dolu slota tıklamak o preseti seçip kuyruğu başlatır.
- Presetler ve slotlar `%APPDATA%\Stemline\presets.json` içinde saklanır.
- Presetler MVSep grafik JSON dosyalarıyla paylaşılır. Stemline, MVSep web preset editörünün kullandığı biçimin aynısını içe ve dışa aktarır; MVSep `preset_id` bağlantılarını da kabul eder. Eski `stemline-preset` adım dosyaları hâlâ içe aktarılır.

### Grafik editörü

- Her grafik presetinin ve her lineer presetinin bir **Düzenle** düğmesi vardır; görsel düğüm editörünü açar. Editör MVSep grafik v1 JSON'unu okur ve yazar; **JSON dışa aktar** dosyası MVSep editöründe ve Stemline'da yeniden açılabilir.
- Düğüm tipleri: `input`, `algorithm`, `ensemble` ve `output`. Paralel dallar bağımlılık sırasıyla çalışır; `ensemble` düğümü girişleri örnek örnek ağırlıklı ortalama ile 16-bit WAV'a birleştirir.
- Noktalı ızgaralı tuval, yakınlaştırma, kaydırma, düğüm taşıma, kutu seçimi, düğüm ekleme, port bağlama, Delete, geri/ileri, kopyala/yapıştır. Hatalı düğüm kırmızı şerit gösterir ve grafik kaydedilemez veya çalıştırılamaz.
- MVSep `preset_id` presetleri salt okunur kalır, çünkü tanımları MVSep'te saklanır.

### Çıktı

- Her şarkı çıktı kökü altında kendi klasörünü alır. Ara adım dosyaları `temps\` içinde `NN - <model>.<uzantı>` adıyla kalır; final `Vocal` ve `Instrumental` dosyaları şarkı klasöründe olur.
- Grafik presetlerde her `output` düğümü `<etiket>.<uzantı>` olarak yazılır (örneğin `vocals.wav`).
- Aynı adlı ikinci şarkı `(2)`, `(3)`… alır; mevcut klasörlerin üzerine yazılmaz.
- **Ayarlar → Başarılı işten sonra temps klasörünü temizle** seçeneği başarılı işten sonra `temps\` klasörünü siler. Varsayılan olarak kapalıdır.
- Eski sürümlerin düz çıktıları korunur, dokunulmaz.

### Güncellemeler

- Stemline'ın kendi güncelleyicisi vardır. GitHub Releases (`Phontonics/Stemline`) ve SHA256 sağlama toplamını okur, günde bir kez sessizce kontrol eder ve indirmeden veya kurmadan önce sorar.
- **Ayarlar → Güncellemeler** bölümünde otomatik kontrol anahtarı, **Şimdi kontrol et** ve mevcut sürüm vardır. İndirme yalnızca **Şimdi güncelle** seçilince başlar; ardından **Yeniden başlat** güncellemeyi uygular.
- Kurulumlar: Windows (`stemline-setup.exe`) ve Linux (`install.sh` ve `.deb`) için Rust/egui kurulum sihirbazı. İngilizce/Türkçe dil seçimi, hedef klasör, kısayollar ve **Kurulumdan sonra Stemline'ı başlat** seçeneği vardır.

## İndirme

Derlemeleri [GitHub Releases](https://github.com/Phontonics/Stemline/releases/latest) sayfasından alın. Her sürüm iki masaüstü paketi sunar:

| Platform | Paket | Başlatma |
| --- | --- | --- |
| Windows x64 (kurulum) | `stemline-setup.exe` | Sihirbazı çalıştırın. İngilizce veya Türkçe dil, kurulum klasörü, kısayollar ve kurulum sonrası Stemline'ı başlatma seçilir. .NET kurulumu gerekmez. |
| Windows x64 (taşınabilir) | `Stemline-win-x64.zip` | Zip'i açın ve `Stemline.exe` dosyasını çalıştırın. |
| Linux x64 (kurulum) | `Stemline-linux-x64.tar.gz` | Arşivi açın ve `./Stemline-linux-x64/install.sh` betiğini çalıştırın. |
| Linux x64 (.deb) | `Stemline-linux-amd64.deb` | `sudo apt install ./Stemline-linux-amd64.deb` ile kurun. |

Gerekli tüm dosyalar paketin içindedir. .NET kurmanız gerekmez.
Kurulum dosyaları imzasız olduğu için Windows SmartScreen uyarı gösterebilir. **Daha fazla bilgi → Yine de çalıştır** seçin.
MVSep modelleri sizin API anahtarınız ve kredinizle MVSep hizmetinde çalışır.

## İlk adımlar

1. <https://mvsep.com/en/user-api> adresinden API anahtarınızı alın. Anahtarı `MVSEP_API_KEY` ortam değişkeni olarak tanımlayın (önerilen) veya **Ayarlar → MVSep API anahtarı** alanına yapıştırın. **Bağlantıyı test et** ile doğrulayın.
2. **Şarkı ekle** ile şarkı ekleyin veya ses dosyalarını pencereye sürükleyin.
3. **PRESET** listesinden bir preset seçin ya da **Presetler** ekranından kendi zincirinizi kurun. Varsayılan **Standart vokal zinciri**: Demucs4 HT → DeEffect → Clean Vocals.
4. **Ayrımı başlat**'a basın. İş yarıda kalırsa **Kaldığın yerden devam et** tamamlanan adımları atlar ve yarım kalan MVSep işini sürdürür.

Kurulum ve kullanım dokümanı: [docs/SETUP.tr.md](docs/SETUP.tr.md).

## API anahtarı güvenliği

- `MVSEP_API_KEY` ortam değişkeni tanımlıysa anahtar oradan okunur. Bu durumda ayarlardaki alan kilitlenir ve anahtar hiçbir dosyaya yazılmaz.
- Ortam değişkeni yoksa anahtar `%APPDATA%\Stemline\settings.json` içine Windows DPAPI (geçerli kullanıcı) ile şifrelenerek kaydedilir.
- Anahtar loglara, presetlere veya dışa aktarılan dosyalara yazılmaz. Bir dosyaya, komut satırına veya depoya anahtar değeri yazmayın.

## Presetler

- **Canlı model listesi:** uygulama `GET https://mvsep.com/api/app/algorithms?scopes=single_upload,no_upload,matchering_upload` adresinden tüm modelleri çeker (token gerekmez, şu an 141 model). Modeller gruplara ayrılır (Vokal / Enstrümantal, Çok stemli, Ensemble, Temizleme / Efektler, Davul, Bas ve Synth, MIDI, Restorasyon / Yükseltme, Deneysel / Diğer, Konuşma / ASR / TTS, Eski modeller, Diğer). Modelin add_opt1/2/3+ alanları açılır liste olur (sabit seçenek yoksa metin kutusu). Liste `%LOCALAPPDATA%\Stemline\models-cache.json` içine önbelleklenir; canlı istek başarısız olursa önce önbelleğe, sonra dahili kısa listeye düşer ve durum preset düzenleyicide gösterilir.
- **Preset maker:** adımları sırayla ekleyin. Her adım: model + add_opt seçenekleri + çıktı biçimi (`WAV 16-bit` = 1 veya `FLAC 16-bit` = 2). Ad verip kaydedin. 1. adım giriş ayrımıdır; sonraki her adım önceki adımın çıktısını girdi alır.
- **Hızlı slotlar 1–9:** boş slota tıklamak seçili preseti atar. Dolu slota tıklamak o preseti seçip kuyruğu başlatır (liste boşsa preseti seçip uyarı gösterir).
- **Preset yönetimi:** kopyalama, silme, sıralama (yukarı/aşağı taşıma), yeniden adlandırma (adı düzenleyip **Değişiklikleri kaydet**), **Yeni kaydet**, slota atama. Presetler ve slotlar `%APPDATA%\Stemline\presets.json` içinde saklanır.
- **Preset dosyaları (MVSep grafiği JSON):** **JSON dışa aktar**, MVSep web preset editörünün dışa aktardığı grafik biçiminin aynısını yazar; dosya Stemline'a veya MVSep'e geri aktarılabilir, MVSep grafikleri de buraya aktarılabilir:

  ```json
  {
    "name": "Zincirim",
    "graph": {
      "version": 1,
      "nodes": {
        "n0": { "type": "input", "pos": [40, 300], "params": {} },
        "n1": { "type": "algorithm", "pos": [320, 80], "params": { "render_id": 20, "options": { "model_type": "0" } } },
        "n2": { "type": "algorithm", "pos": [320, 300], "params": { "render_id": 138, "options": [] } },
        "n3": { "type": "ensemble", "pos": [680, 180], "params": { "inputs": 2, "weights": "1 1", "mode": "avg_wave" } },
        "n4": { "type": "output", "pos": [960, 180], "params": { "label": "vocals" } }
      },
      "edges": [
        { "from": ["n0", "out"], "to": ["n1", "in"] },
        { "from": ["n1", "vocals"], "to": ["n2", "in"] },
        { "from": ["n2", "vocals"], "to": ["n3", "in1"] },
        { "from": ["n1", "instrum"], "to": ["n3", "in2"] },
        { "from": ["n3", "out"], "to": ["n4", "in"] }
      ]
    }
  }
  ```

  Lineer Stemline zinciri eşdeğer bir grafiğe dönüştürülerek dışa aktarılır (input → algoritma adımları → `Vocal` / `Instrumental` çıktıları). FLAC adımları algoritma parametrelerinde `output_format: 2` değerini korur. `pos` yalnızca editör yerleşimidir. Dışa aktarılan dosya yeniden içe aktarıldığında eşdeğer grafik oluşur (round-trip). Eski Stemline `stemline-preset` adım dosyaları içe aktarmada hâlâ kabul edilir. Bozuk veya eksik dosyalarda anlaşılır hata gösterilir: geçersiz JSON, bilinmeyen düğüm türü, eksik input/output, eksik veya geçersiz port, çift bağlantı, ağırlık/mod hataları, döngü veya geçersiz çıktı etiketi.

### Grafik presetler (paralel dallar ve ensemble)

- MVSep web preset editöründen dışa aktarılan grafik JSON'unu içe aktarın (`{ "name": "...", "graph": { "version": 1, "nodes": {...}, "edges": [...] } }`).
- Düğüm tipleri: `input` (kaynak, çıkış portu `out`), `algorithm` (`params.render_id` = MVSep `sep_type`, `params.options` nesne veya `[]`; seçenekler `model_type` gibi MVSep sunucu anahtarlarını kullanır ve API için `add_opt1…` alanına eşlenir), `ensemble` (`inputs`, boşlukla ayrılmış `weights`, `mode: avg_wave`; girişler `in1…inN`, çıkış `out`), `output` (`label`; giriş `in`).
- Paralel dallar bağımlılık sırasıyla çalışır; `ensemble` düğümü girişleri örnek örnek ağırlıklı ortalama (`avg_wave`) ile 16-bit WAV'a birleştirir. Ensemble girişleri aynı örnekleme hızı, kanal sayısı ve uzunlukta WAV (16/24/32-bit PCM veya 32-bit float) olmalıdır; FLAC girişler ensemble için desteklenmez.
- Her `output` düğümü şarkı klasörüne `label` adıyla yazılır (örneğin `vocals.wav`, `instrumental.wav`); uzantı kaynak dosyadan gelir (`.wav` veya `.flac`).
- Preset listesinde her grafik presetinin ve her lineer presetinin bir **Düzenle** düğmesi vardır. Bu düğme görsel grafik editörünü açar (aşağıya bakın). MVSep `preset_id` presetleri salt okunur kalır, çünkü tanımları MVSep'te saklanır.

### Görsel grafik editörü

Bir preset için **Düzenle** düğmesine tıklayın; düğüm editörü açılır. Editör MVSep grafik v1 JSON'unun aynısını okur ve yazar; **JSON dışa aktar** dosyası MVSep editöründe ve Stemline'da yeniden açılabilir.

- **Tuval:** koyu noktalı ızgara. Fare tekerleğiyle yakınlaştırın. Boş tuvali sürükleyerek kaydırın. Düğümü başlığından tutup sürükleyin. Boş tuvalde Shift+sürükleme kutu seçimi yapar; Ctrl+tıklama düğümü seçime ekler veya çıkarır. Seçili düğümler birlikte taşınır.
- **Düğüm ekleme:** araç çubuğu düğmelerini kullanın, boş tuvale sağ tıklayın veya boş tuvale çift tıklayın. Yeni düğüm imlecin bulunduğu yere gelir.
- **Bağlama:** bir yuvadan karşı yuvaya sürükleyin. Çıkışlar sağda (Vocals sarı, Instrumental/Instrum yeşil, Other turuncu vb.), girişler soldadır. Bağlantı çizgisine tıklayıp Delete'e basın veya çift tıklayın: silinir. Delete seçili düğümleri de siler (Input düğümü korunur).
- **Geri/ileri/kopyala/yapıştır:** Ctrl+Z, Ctrl+Y, Ctrl+C, Ctrl+V. Kaydedilmemiş değişiklikle kapatınca **Kaydet / Kaydetme / İptal** sorulur.
- **Input düğümü:** `Yüklenen dosya` gösterir ve tek çıkışı vardır. Her grafikte bir Input düğümü bulunur.
- **Algorithm düğümü:** model açılır listesi (canlı MVSep listesi, 141 modele kadar) ve her model seçeneği için bir açılır liste (`Vocal model type`, `Overlap` vb.). Çıkış portları modelin çıktılarına göre gelir.
- **Ensemble düğümü:** −/+ ile **Girişler** sayısı (en az 2), her giriş için bir ağırlık (%) alanı, toplam, ağırlık geçersizse kırmızı uyarı, **Mod** (`Ortalama (dalga biçimi)` = `avg_wave`) ve tek çıkış.
- **Output düğümü:** **Etiket** (`vocals`, `instrumental`, …) ve **Yeniden kodlama** (`Yeniden kodlama yok (WAV/16-bit)` = `output_format: 1`, `FLAC (16-bit)` = `2`). Boş/çift etiket ve geçersiz ağırlık düğümün üstünde kırmızı şerit gösterir. Hatalı grafik kaydedilemez veya çalıştırılamaz.
- **Konumlar:** düğüm konumları `pos` alanına yazılır. İçe aktarılan düğümde `pos` yoksa editör otomatik yerleştirir.
- **Lineer presetler:** **Düzenle** lineer preseti eşdeğer grafiğe çevirip gösterir. Kaydetmek bir kez dönüşüm onayı ister; sonrasında preset grafik preseti olarak saklanır. MVSep `preset_id` / `?load=` içe aktarma aynen çalışmaya devam eder.

![Grafik editörü](artifacts/ui-graph-editor.png)

### MVSep preset uyumluluğu

- **MVSep web preset grafiği JSON'u (içe ve dışa aktarma):** yukarıda anlatıldığı gibi desteklenir. İçe aktarılan algoritma seçenekleri MVSep anahtarlarını (`model_type` vb.) korur ve iş çalışırken API alanına (`add_optN`) eşlenir. Grafik presetler Stemline içinde yerel olarak yürütülür: her algoritma düğümü hesabınızda bir MVSep işi oluşturur ve kredinizi kullanır.
- **MVSep `preset_id`:** `https://mvsep.com/presets?load=1628` gibi bir bağlantıyı veya `{"preset_id": 1628}` / `{"preset_id": 2221, "name": "MVSep presetim"}` gibi JSON'u içe aktarın. Preset `mvsepPresetId` ile kaydedilir; çalıştırılırken Stemline ses dosyasıyla `/api/separation/create` isteğine `preset_id` gönderir (API dokümanına göre `sep_type`, `add_opt*`, `output_format` gönderilmez) ve dönen her stem'i şarkı klasörüne kaydeder. MVSep presetleri yalnızca sahibi olan MVSep hesabına özeldir ve o hesabın kredisiyle çalışır. Bu davranış değişmedi.
- Bilinen sınırlar: MVSep grafiğinde `avg_wave` dışındaki `ensemble` modları anlaşılır mesajla reddedilir; desteklenmeyen düğüm türü veya eksik port içeren grafik preseti içe aktarmada reddedilir.

## Çıktı düzeni

Her şarkı çıktı kökü altında kendi klasörünü alır:

```
<çıktı kökü>\
  Fist Bump\
    Vocal.wav                 ← final vokal (son adım)
    Instrumental.wav          ← final instrumental (ilk adım)
    temps\
      01 - Demucs4 HT.wav
      01 - Demucs4 HT (instrumental).wav
      02 - DeEffect vocals by gilliaan.wav
      03 - DeNoise by aufr33 and gabox.wav
  Fist Bump (2)\              ← aynı adlı ikinci şarkı; üzerine yazılmaz
    ...
```

- Ara adım çıktıları `temps\` içinde `NN - <model>.<uzantı>` adıyla tutulur (adımın çıktı biçimine göre `.wav` veya `.flac`).
- Grafik presetlerde ara algoritma dosyaları `temps\` içinde `NN - <model>.<uzantı>` olarak kalır (ek portlar için ` (instrumental)` veya ` (other)` gibi bir son ek gelir), ensemble sonuçları `NN - ensemble - <çıktı etiketi>.wav` adıyla kaydedilir.
- Final `Vocal.<uzantı>` ve `Instrumental.<uzantı>` şarkı klasöründe, `temps\` dışında saklanır. Grafik presetlerde bunun yerine her `output` düğümü `<etiket>.<uzantı>` yazar (örneğin `vocals.wav`, `instrumental.wav`).
- Aynı adlı şarkı klasörü zaten varsa `(2)`, `(3)`… eklenir; mevcut klasörlerin üzerine yazılmaz.
- **Ayarlar → Başarılı işten sonra temps klasörünü temizle** seçeneği başarılı işten sonra `temps\` klasörünü siler. Varsayılan olarak kapalıdır.
- Eski sürümlerin düz çıktı düzeni (`<çıktı kökü>\<şarkı adı> - Vocal.wav` / `- Instrumental.wav`) korunur, dokunulmaz; yeni işler şarkı başına klasör düzenini kullanır.
- İş sürdürülürken kayıtlı şarkı klasörü ve checkpoint (`%LOCALAPPDATA%\Stemline\work\`) kullanılır.

## Dil

Varsayılan arayüz dili İngilizcedir. **Ayarlar → Dil** bölümünden **English** / **Türkçe** seçilebilir. Seçim `%APPDATA%\Stemline\settings.json` içinde tutulur. Eski `%APPDATA%\MVSepZinciri\settings.json` dosyası ilk açılışta taşınır.

## Ekran görüntüleri

| Ana pencere | Preset yöneticisi | Ayarlar |
|---|---|---|
| ![Ana](artifacts/ui-main.png) | ![Presetler](artifacts/ui-presets.png) | ![Ayarlar](artifacts/ui-settings.png) |
| ![Grafik editörü](artifacts/ui-graph-editor.png) | ![Hakkında](artifacts/ui-about.png) | ![Güncelleme](artifacts/ui-update.png) |

Tüm ekran görüntüleri başsız UI testinin yakaladığı 1920×1080 doğal PNG'lerdir (upscale yok).

## Marka

Stemline, VokalEdit marka ailesinin ikinci uygulamasıdır ve ortak koyu palet üzerinde kendi mavi → yeşil kimliğini taşır (`#3FA9FF` → `#3EE08F`). Uygulama ikonu, başlık çubuğu, üst bar banner'ı, tüm pencere başlıkları ve **Hakkında** penceresi logoyu gösterir. Marka dosyaları `logo/` altındadır: `stemline-logo.svg`, `stemline-banner.svg`, `se-256.png`, `se-512.png`, `se-1024.png`, `stemline-banner.png`. Windows exe ikonu (`src/Stemline.App/Assets/app.ico`) `se-256.png` dosyasından üretilir.

## Veri klasörleri

- Ayarlar: `%APPDATA%\Stemline\settings.json` (API anahtarı DPAPI ile şifreli)
- Presetler ve hızlı slotlar: `%APPDATA%\Stemline\presets.json`
- Model listesi önbelleği: `%LOCALAPPDATA%\Stemline\models-cache.json`
- Çalışma checkpoint'leri: `%LOCALAPPDATA%\Stemline\work\`
- Varsayılan çıktı kökü: `Music\Stemline` (eski varsayılan `Music\MVSep Zinciri` ayarlar yüklenirken buna taşınır; özel klasör korunur. **Ayarlar → Varsayılana dön** varsayılan yola geri döndürür)

## Geliştirme ve test

Gereksinim: **.NET 8 SDK**.

```powershell
# Kaynaktan çalıştırma
dotnet run --project src\Stemline.App -c Release

# Testler
dotnet test tests\Stemline.Core.Tests\Stemline.Core.Tests.csproj -c Release
dotnet test tests\Stemline.UiSmokeTests\Stemline.UiSmokeTests.csproj -c Release

# Windows tek dosya exe
dotnet publish src\Stemline.App\Stemline.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o dist\win-x64
```

Hepsini sırayla yapmak için: `.\build.ps1` (Linux: `./build.sh`; arayüz testleri için `libfontconfig1` gerekir, yoksa `SKIP_UI_TESTS=1 ./build.sh`).

GitHub Actions **Build** iş akışı her `main` push'unda iki test projesini çalıştırır, Windows ve Linux uygulamalarını yayınlar ve Rust kurulumlarını `installer-windows` ile `installer-linux` işlerinde üretir. Her push'ta yüklenen artifact'ler: `Stemline-win-x64` (zip), `Stemline-win-x64-exe`, `Stemline-setup-windows` (`stemline-setup.exe`), `Stemline-linux-app`, `Stemline-linux-x64` (tar.gz), `Stemline-linux-deb`. Release işi yalnızca commit mesajı `[release v1.5.0]` içerirse çalışır.

Proje yapısı:

- `src/Stemline.Core`: API istemcisi, ayarlar, yerelleştirme, model kataloğu, preset deposu ve içe/dışa aktarma, işlem hattı, çıktı düzeni, checkpoint, güncelleyici (GitHub Releases, SHA256, uygulama helper'ı)
- `installer/`: Rust/egui kurulum sihirbazı (`stemline-setup`), Windows payload footer betiği (`SLSETUP1`), Linux `install.sh` ve tar.gz/.deb paketleme
- `src/Stemline.App`: Avalonia 11 masaüstü arayüzü
- `tests/Stemline.Core.Tests`: çekirdek/API/preset/çıktı düzeni testleri
- `tests/Stemline.UiSmokeTests`: başsız arayüz ve ekran görüntüsü testleri
- `artifacts/`: 1920×1080 arayüz ekran görüntüleri
- `logo/`: Stemline logo ve banner dosyaları (SVG + PNG)

## Notlar ve sınırlar

- Gerçek MVSep anahtarıyla ağ çağrıları ve gerçek Windows arayüzü yapı dizini olan Linux sandbox'ta çalıştırılmadı. API istek biçimleri, model listesi, presetler ve çıktı düzeni sahte API ve gerçek 141 modellik liste ayrıştırmasıyla otomatik test edildi; toplu işten önce Windows'ta tek şarkılık deneme yapın.
- Her adım bir MVSep işi ve kredi harcar. Uzun bir presetten önce kredi bakiyenizi kontrol edin.
- Lineer preset çalıştırmasında final vokal son adımın ana çıktısıdır. Instrumental, ilk model instrumental döndürüyorsa ilk adımın instrumental çıktısıdır; instrumental üretmeyen presetlerde yalnızca ana çıktı kaydedilir.
- Grafik presetlerde her algoritma düğümü ayrı bir MVSep işidir (paralel dallar da ayrı işlerdir, Stemline bunları sırayla yürütür) ve her ensemble düğümü bilgisayarınızda yerel olarak hesaplanır.
- Özel girdi gerektiren MVSep modelleri (matchering hedef/referans, dosya yüklemeyen modeller) katalogda görünür; ancak Stemline tek ses dosyası gönderir, ikinci bir referans dosyası veya dosya yüklemeyen modeller için metin istemi sağlamaz.

## Katkı ve lisans

Hata bildirimleri, düzeltmeler, çeviriler ve öneriler issue ve pull request yoluyla memnuniyetle karşılanır. Değişiklikleri dar tutun ve pull request açmadan önce derlemeyi deneyin. İngilizce ve Türkçe metni eşit tutun.

Stemline MIT lisansıyla yayınlanır; ayrıntılar için [LICENSE](LICENSE) dosyasına bakın.

© 2027-2028 QuityRolled
