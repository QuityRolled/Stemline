# Stemline

MVSep API'siyle özel vokal ayrım zincirleri kuran bağımsız bir Windows 10/11 masaüstü uygulaması. MVSep'in canlı model listesinden model seçin, add_opt seçeneklerini ayarlayın, zincirleri preset olarak kaydedin, hızlı slotlardan çalıştırın ve JSON dosyası olarak paylaşın.

![Ana pencere](artifacts/ui-main.png)

## İndirme

1. [Releases](https://github.com/QuityRolled/Stemline/releases/latest) sayfasını açın.
2. `Stemline.exe` dosyasını indirin (v1.2.0, tek dosya, .NET kurulumu gerekmez).
3. Exe'ye çift tıklayın.

> Exe imzasız olduğu için Windows SmartScreen uyarı gösterebilir. **Daha fazla bilgi → Yine de çalıştır** seçin.

## Hızlı başlangıç

1. <https://mvsep.com/en/user-api> adresinden API anahtarınızı alın.
2. Anahtarı `MVSEP_API_KEY` ortam değişkeni olarak tanımlayın (önerilen) veya **Ayarlar → MVSep API anahtarı** alanına yapıştırın. **Bağlantıyı test et** ile doğrulayın.
3. **Şarkı ekle** ile dosya ekleyin veya dosyaları pencereye sürükleyin.
4. Bir preset seçin (varsayılan **Standart vokal zinciri**: Demucs4 HT → DeEffect → Clean Vocals) ya da **Presetler** ekranından kendi zincirinizi kurun.
5. **Ayrımı başlat**'a basın. İş yarıda kalırsa **Kaldığın yerden devam et** tamamlanan adımları atlar ve yarım kalan MVSep işini sürdürür.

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
- **JSON dışa/içe aktarma:** **JSON dışa aktar** bir `stemline-preset` dosyası yazar (biçim sürümü 1):

  ```json
  {
    "format": "stemline-preset",
    "formatVersion": 1,
    "name": "Zincirim",
    "steps": [
      { "modelId": 20, "modelName": "Demucs4 HT", "options": { "add_opt1": "0" }, "outputFormat": 1 },
      { "modelId": 138, "modelName": "DeEffect vocals by gilliaan", "options": {}, "outputFormat": 1 }
    ]
  }
  ```

  Preset paylaşmak = bu JSON dosyasını başkasına vermek. İçe aktarma `sep_type` / `model_id`, `output_format`, üst düzey `add_opt1…` alanlarını ve iç içe `options` alanını da kabul eder. Bozuk veya eksik dosyalarda anlaşılır hata gösterilir (geçersiz JSON, adım yok, geçersiz adım/model kimliği, desteklenmeyen biçim).

### MVSep preset uyumluluğu (desteklenenler ve desteklenmeyenler)

MVSep'in herkese açık full API dokümanı (`https://www.mvsep.com/en/full_api`) ve 2027-01-01'deki canlı model listesiyle doğrulandı:

- **Desteklenen:** MVSep'in preset çalıştırma parametresi `preset_id`. `https://mvsep.com/presets?load=1628` gibi bir bağlantıyı veya `{"preset_id": 1628}` ya da `{"preset_id": 2221, "name": "MVSep presetim"}` gibi JSON'u içe aktarın. Preset `mvsepPresetId` ile kaydedilir; çalıştırılırken Stemline ses dosyasıyla birlikte `/api/separation/create` isteğine `preset_id` gönderir (API dokümanına göre `sep_type`, `add_opt*`, `output_format` gönderilmez) ve her Output düğümü için bir dosyayı şarkı klasörüne kaydeder. MVSep presetleri yalnızca sahibi olan MVSep hesabına özeldir ve o hesabın kredisiyle çalışır.
- **Desteklenmeyen:** MVSep'in kendi web preset editörünün dışa aktardığı dosyaları içe aktarma. `https://mvsep.com/presets` adresindeki preset editörü yalnızca giriş yapmış MVSep kullanıcılarına açıktır; dışa/içe aktarma JSON şemasını anlatan herkese açık bir API veya doküman yoktur ve doğrulanabilir herkese açık bir örnek bulunamadı. Stemline bu biçimi tahmin etmez ve sessizce uydurmaz: bilinmeyen preset dosyası "desteklenmeyen preset biçimi" / "adım yok" hatasıyla reddedilir. MVSep tarafındaki presetleri kullanmanın doğrulanmış yolu `preset_id` referansıdır.
- Stemline JSON'u MVSep API'sinin doğrulanmış alan adlarını (`sep_type`, `add_opt1…`, `output_format`) ve değerlerini kullanır; burada kurulan zincir doğrudan MVSep API parametrelerine karşılık gelir.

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
- Final `Vocal.<uzantı>` ve `Instrumental.<uzantı>` şarkı klasöründe, `temps\` dışında saklanır.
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

Tüm ekran görüntüleri başsız UI testinin yakaladığı 1920×1080 doğal PNG'lerdir (upscale yok).

## Veri klasörleri

- Ayarlar: `%APPDATA%\Stemline\settings.json` (API anahtarı DPAPI ile şifreli)
- Presetler ve hızlı slotlar: `%APPDATA%\Stemline\presets.json`
- Model listesi önbelleği: `%LOCALAPPDATA%\Stemline\models-cache.json`
- Çalışma checkpoint'leri: `%LOCALAPPDATA%\Stemline\work\`
- Varsayılan çıktı kökü: `Müzik\Stemline`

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

Proje yapısı:

- `src/Stemline.Core`: API istemcisi, ayarlar, yerelleştirme, model kataloğu, preset deposu ve içe/dışa aktarma, işlem hattı, çıktı düzeni, checkpoint
- `src/Stemline.App`: Avalonia 11 masaüstü arayüzü
- `tests/Stemline.Core.Tests`: çekirdek/API/preset/çıktı düzeni testleri
- `tests/Stemline.UiSmokeTests`: başsız arayüz ve ekran görüntüsü testleri
- `artifacts/`: 1920×1080 arayüz ekran görüntüleri

## Notlar ve sınırlar

- Gerçek MVSep anahtarıyla ağ çağrıları ve gerçek Windows arayüzü yapı dizini olan Linux sandbox'ta çalıştırılmadı. API istek biçimleri, model listesi, presetler ve çıktı düzeni sahte API ve gerçek 141 modellik liste ayrıştırmasıyla otomatik test edildi; toplu işten önce Windows'ta tek şarkılık deneme yapın.
- Her adım bir MVSep işi ve kredi harcar. Uzun bir presetten önce kredi bakiyenizi kontrol edin.
- Preset çalıştırmasında final vokal son adımın ana çıktısıdır. Instrumental, ilk model instrumental döndürüyorsa ilk adımın instrumental çıktısıdır; instrumental üretmeyen presetlerde yalnızca ana çıktı kaydedilir.
- Özel girdi gerektiren MVSep modelleri (matchering hedef/referans, dosya yüklemeyen modeller) katalogda görünür; ancak Stemline tek ses dosyası gönderir, ikinci bir referans dosyası veya dosya yüklemeyen modeller için metin istemi sağlamaz.

## Lisans

MIT © 2027-2028 QuityRolled. Ayrıntılar: [LICENSE](LICENSE). İngilizce README: [README.md](README.md).
