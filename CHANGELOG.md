# Değişiklik Kaydı

© 2027-2028 QuityRolled

Bu dosya Stemline sürümlerindeki değişiklikleri listeler. Biçim [Keep a Changelog](https://keepachangelog.com/tr/1.1.0/) temel alır.

## [v1.5.0] - 2027-01-02

Release: prepared, not published yet.

### English

#### Added

- Rust setup wizard for Windows (`stemline-setup.exe`) and Linux (`install.sh`, tar.gz and `.deb`): English/Türkçe language choice, target folder, desktop and Start menu shortcuts, **Launch Stemline after install**, and uninstall.
- In-app updater: reads GitHub Releases and the SHA256 checksum, checks once a day silently, and shows the new version and release notes with **Update now** and **Later**. Nothing is downloaded without **Update now**; **Restart** then applies the update.
- Settings → Updates: automatic check toggle, **Check now** and the current version. An update prompt that is due while a dialog is open appears when the dialog closes. X and Esc close the update window; a running job or unsaved changes show a warning first.
- CI jobs build the Windows and Linux installers and upload the setup, tar.gz and `.deb` artifacts.

#### Changed

- Version set to 1.5.0. README and setup docs describe installation, updates and the new download packages.

### Türkçe

#### Eklenen

- Windows (`stemline-setup.exe`) ve Linux (`install.sh`, tar.gz ve `.deb`) için Rust kurulum sihirbazı: İngilizce/Türkçe dil seçimi, hedef klasör, masaüstü ve Başlat menüsü kısayolları, **Kurulumdan sonra Stemline'ı başlat** ve kaldırma.
- Uygulama içi güncelleyici: GitHub Releases ve SHA256 sağlama toplamını okur, günde bir kez sessizce kontrol eder ve yeni sürüm ile sürüm notlarını **Şimdi güncelle** / **Sonra** seçenekleriyle gösterir. **Şimdi güncelle** seçilmeden hiçbir şey indirilmez; ardından **Yeniden başlat** güncellemeyi uygular.
- Ayarlar → Güncellemeler: otomatik kontrol anahtarı, **Şimdi kontrol et** ve mevcut sürüm. Bir diyalog açıkken zamanı gelen güncelleme penceresi diyalog kapanınca gösterilir. X ve Esc güncelleme penceresini kapatır; çalışan iş veya kaydedilmemiş değişiklik varsa önce uyarı gösterilir.
- CI işleri Windows ve Linux kurulumlarını üretir; setup, tar.gz ve `.deb` artifact'lerini yükler.

#### Değişenler

- Sürüm 1.5.0 yapıldı. README ve kurulum dokümanları kurulum, güncelleme ve yeni indirme paketlerini anlatır.

## [v1.4.0] - 2027-01-01

Release: [v1.4.0](https://github.com/Phontonics/Stemline/releases/tag/v1.4.0)

### English

#### Added

- Visual node graph editor for presets: dark dotted canvas, draggable node cards, colored output sockets and bezier connections.
- Pan by dragging empty canvas, zoom with the mouse wheel, drag nodes by their title, select with Shift+drag or Ctrl+click, and move selected nodes together.
- Add Algorithm, Ensemble and Output nodes from the toolbar, right-click menu or double-click on empty canvas.
- Connect sockets by dragging; click a connection and press Delete (or double-click) to remove it. Ctrl+Z/Ctrl+Y undo/redo, Ctrl+C/Ctrl+V copy/paste, Delete removes selected nodes (Input is kept).
- Algorithm nodes show the live MVSep model list and a dropdown for each model option. Ensemble nodes have 2+ inputs, per-input weights, total and validation. Output nodes have Label and Re-encode (WAV/16-bit = `output_format: 1`, FLAC = `2`).
- Red strips on nodes explain errors: cycles, missing ports, duplicate connections, the same output connected twice to one node, empty or duplicate output labels, invalid weights, and an ensemble with fewer than 2 inputs. Invalid graphs cannot be saved or run.
- Closing with unsaved changes asks Save / Don't save / Cancel. Linear presets open as an equivalent graph and convert to a graph preset after one confirmation. MVSep `preset_id` / `?load=` presets still work.
- Node `output_format` for Output nodes is preserved and written to graph JSON. `pos` stores the layout and missing positions are auto-placed on import; **Export JSON** round-trips with MVSep's editor.

### Türkçe

#### Eklenen

- Presetler için görsel düğüm grafiği editörü: koyu noktalı tuval, sürüklenebilir düğüm kartları, renkli çıkış yuvaları ve bezier bağlantılar.
- Boş tuvali sürükleyerek kaydırın, fare tekerleğiyle yakınlaştırın, düğümleri başlığından taşıyın, Shift+sürükleme veya Ctrl+tıklama ile seçin, seçili düğümleri birlikte taşıyın.
- Araç çubuğu, sağ tık menüsü veya boş tuvale çift tıklama ile Algorithm, Ensemble ve Output düğümü ekleyin.
- Yuvaları sürükleyerek bağlayın; bağlantıya tıklayıp Delete'e basın (veya çift tıklayın). Ctrl+Z/Ctrl+Y geri/ileri, Ctrl+C/Ctrl+V kopyala/yapıştır, Delete seçili düğümleri siler (Input korunur).
- Algorithm düğümleri canlı MVSep model listesini ve her seçenek için açılır liste gösterir. Ensemble düğümlerinde 2+ giriş, giriş başına ağırlık, toplam ve doğrulama vardır. Output düğümlerinde Etiket ve Yeniden kodlama (WAV/16-bit = `output_format: 1`, FLAC = `2`) bulunur.
- Düğümdeki kırmızı şerit hataları açıklar: döngü, eksik port, çift bağlantı, aynı çıkışın aynı düğüme iki kez bağlanması, boş/çift çıktı etiketi, geçersiz ağırlık ve 2'den az ensemble girişi. Hatalı grafik kaydedilemez veya çalıştırılamaz.
- Kaydedilmemiş değişiklikle kapatınca Kaydet / Kaydetme / İptal sorulur. Lineer presetler eşdeğer grafik olarak açılır ve bir onaydan sonra grafik presetine dönüşür. MVSep `preset_id` / `?load=` presetleri çalışmaya devam eder.
- Output düğümlerinin `output_format` değeri korunur ve grafik JSON'una yazılır. `pos` yerleşimi saklar, içe aktarımda eksik konumlar otomatik yerleştirilir; **JSON dışa aktar** MVSep editörüyle round-trip uyumludur.

## [v1.3.0] - 2027-01-01

Release: [v1.3.0](https://github.com/Phontonics/Stemline/releases/tag/v1.3.0)

### English

#### Added

- MVSep preset graph JSON (exported from the MVSep web preset editor) is now imported and exported in the same format: `{ "name": "...", "graph": { "version": 1, "nodes": {...}, "edges": [...] } }`. Linear Stemline presets are exported as equivalent graphs, and importing the exported file gives an equivalent graph again (round-trip).
- Graph execution: parallel `algorithm` branches and `ensemble` (weighted `avg_wave` mixing) nodes run as drawn. Each `output` node is saved in the song folder under its `label` (for example `vocals.wav`, `instrumental.wav`); intermediate algorithm files stay in `temps\NN - <model>.<ext>` and ensemble files as `temps\NN - ensemble - <label>.wav`.
- MVSep option keys such as `model_type` are preserved on import/export and mapped to `add_optN` when a job runs.

#### Fixed

- Unknown node types, missing/invalid ports, duplicate connections, cycles, bad weights/mode and invalid labels give clear errors in English and Turkish.
- `preset_id` / `?load=` import still works and runs the saved MVSep preset unchanged.

#### Other

- Docs updated (`README.md`, `README.tr.md`, `docs/SETUP.md`, `docs/SETUP.tr.md`). Known limits: ensemble supports only mode `avg_wave` and WAV inputs (16/24/32-bit PCM or 32-bit float, same sample rate/channels/length); FLAC cannot be an ensemble input. Graph topology is edited in MVSep's editor or in the JSON file. Tests: Core 92/92, UI 6/6.

### Türkçe

#### Eklenen

- MVSep preset grafiği JSON'u (MVSep web preset editöründen dışa aktarılan dosya) artık aynı biçimde içe ve dışa aktarılır: `{ "name": "...", "graph": { "version": 1, "nodes": {...}, "edges": [...] } }`. Lineer Stemline presetleri eşdeğer grafiğe dönüştürülerek dışa aktarılır; dışa aktarılan dosya yeniden içe aktarıldığında eşdeğer grafik oluşur (round-trip).
- Grafik yürütme: paralel `algorithm` dalları ve `ensemble` (ağırlıklı `avg_wave` karışım) düğümleri grafikteki gibi çalışır. Her `output` düğümü şarkı klasörüne `label` adıyla yazılır (örneğin `vocals.wav`, `instrumental.wav`); ara algoritma dosyaları `temps\NN - <model>.<uzantı>`, ensemble dosyaları `temps\NN - ensemble - <etiket>.wav` düzeninde kalır.
- `model_type` gibi MVSep seçenek anahtarları içe/dışa aktarmada korunur ve iş çalışırken `add_optN` alanına eşlenir.

#### Düzeltmeler

- Bilinmeyen düğüm türleri, eksik/geçersiz portlar, çift bağlantılar, döngüler, hatalı ağırlık/mod ve geçersiz etiketler İngilizce ve Türkçe anlaşılır hatalar verir.
- `preset_id` / `?load=` içe aktarma aynen çalışır ve kayıtlı MVSep presetini değiştirmeden çalıştırır.

#### Diğer

- Dokümanlar güncellendi (`README.md`, `README.tr.md`, `docs/SETUP.md`, `docs/SETUP.tr.md`). Bilinen sınırlar: ensemble yalnızca `avg_wave` modunu ve WAV girişlerini (16/24/32-bit PCM veya 32-bit float, aynı örnekleme hızı/kanal/uzunluk) destekler; FLAC ensemble girişi olamaz. Grafik yapısı MVSep editöründe veya JSON dosyasında düzenlenir. Testler: Core 92/92, UI 6/6.

## [v1.2.0] - 2027-01-01

Release: [v1.2.0](https://github.com/Phontonics/Stemline/releases/tag/v1.2.0)

### English

#### Added

- Public, standalone package: MIT license (© 2027-2028 QuityRolled), English README (`README.md`), Turkish README (`README.tr.md`), install and usage guides (`docs/SETUP.md`, `docs/SETUP.tr.md`), and 1920×1080 screenshots.
- Live MVSep model catalogue: all models from `/api/app/algorithms` (141 at release), grouped by category, with add_opt dropdowns/text fields and WAV 16-bit / FLAC 16-bit output format. Falls back to cache, then to a built-in short list, and shows the status.
- Preset maker: build ordered steps (model + add_opt + output format), name and save them, manage presets (copy, delete, reorder, rename, assign to quick slots 1–9), run from a slot, and import/export JSON. Broken files show a clear error.
- MVSep presets: import a preset link (`https://mvsep.com/presets?load=ID`) or `{"preset_id": ID}` and run it by `preset_id` on your own MVSep account. MVSep's private web preset export JSON format is not publicly documented, so it is not parsed or invented.
- New per-song output layout: `<output root>\<song name>\` with intermediate files in `temps\01 - <model>.<ext>`, `02 - ...` and final `Vocal` / `Instrumental` files in the song folder. Duplicate song names get `(2)`, `(3)`…; existing flat outputs are untouched. Optional “delete temps after a successful run”.

#### Changed

- English remains the default UI language; Turkish is available in Settings. API key is read from `MVSEP_API_KEY` when set and is never written to logs, presets or exported files.

### Türkçe

#### Eklenen

- Herkese açık, tek başına durabilen paket: MIT lisansı (© 2027-2028 QuityRolled), İngilizce README (`README.md`), Türkçe README (`README.tr.md`), kurulum ve kullanım dokümanları (`docs/SETUP.md`, `docs/SETUP.tr.md`) ve 1920×1080 ekran görüntüleri.
- Canlı MVSep model listesi: `/api/app/algorithms` üzerinden tüm modeller (sürümde 141 model), kategorilere ayrılmış gruplar, add_opt açılır listeleri/metin alanları ve WAV 16-bit / FLAC 16-bit çıktı biçimi. Liste alınamazsa önbelleğe, sonra dahili kısa listeye düşer ve durumu gösterir.
- Preset maker: sıralı adımlar (model + add_opt + çıktı biçimi) kurup ad vererek kaydetme, preset yönetimi (kopyalama, silme, sıralama, yeniden adlandırma, 1–9 hızlı slotlara atama), slottan çalıştırma ve JSON içe/dışa aktarma. Bozuk dosyalar anlaşılır hata gösterir.
- MVSep presetleri: preset bağlantısı (`https://mvsep.com/presets?load=ID`) veya `{"preset_id": ID}` içe aktarın ve kendi MVSep hesabınızda `preset_id` ile çalıştırın. MVSep'in özel web preset dışa aktarma JSON biçimi herkese açık belgelenmediği için ayrıştırılmaz veya uydurulmaz.
- Şarkı başına yeni çıktı düzeni: `<çıktı kökü>\<şarkı adı>\` altında ara dosyalar `temps\01 - <model>.<uzantı>`, `02 - ...` olarak, final `Vocal` / `Instrumental` dosyaları şarkı klasöründe tutulur. Aynı adlı şarkılar `(2)`, `(3)`… alır; mevcut düz çıktıların üzerine yazılmaz. İsteğe bağlı “başarılı işten sonra temps klasörünü temizle”.

#### Değişenler

- Varsayılan arayüz dili İngilizce; Türkçe Ayarlar'dan seçilir. API anahtarı `MVSEP_API_KEY` tanımlıysa oradan okunur; loglara, presetlere veya dışa aktarılan dosyalara yazılmaz.

## [v1.1.0] - 2027-01-01

Release: [v1.1.0](https://github.com/Phontonics/Stemline/releases/tag/v1.1.0)

### English

#### Changed

- Rebranded from MVSep Zinciri to Stemline (window, icon text, logs, folders, executable name `Stemline.exe`).
- The app opens in English by default. A new language selector in Settings switches between English and Türkçe instantly.
- Settings live in `%APPDATA%\Stemline\settings.json`. An old `%APPDATA%\MVSepZinciri\settings.json` file is moved automatically on first launch; the saved API key is kept.
- The old v1.0.0 release stays available.

### Türkçe

#### Değişenler

- MVSep Zinciri adı Stemline oldu (pencere, simge metni, loglar, klasörler ve exe adı `Stemline.exe`).
- Uygulama varsayılan olarak İngilizce açılır. Ayarlar'daki dil seçici ile English / Türkçe anında değiştirilir.
- Ayarlar `%APPDATA%\Stemline\settings.json` içinde tutulur. Eski `%APPDATA%\MVSepZinciri\settings.json` dosyası ilk açılışta otomatik taşınır; kayıtlı API anahtarı korunur.
- Eski v1.0.0 sürümü yayında kalır.

## [v1.0.0] - 2027-01-01

Release: [v1.0.0](https://github.com/Phontonics/Stemline/releases/tag/v1.0.0)

### English

#### Added

- MVSep Zinciri: Windows 10/11 desktop app that runs a song through the MVSep API chain Demucs4 HT → DeEffect → Clean Vocals and writes `Vocal.wav` and `Instrumental.wav` (16-bit WAV).
- Single-file Windows x64 exe; no .NET install needed.
- Calm dark interface, pipeline visual, multi-song queue with progress.
- Resume after interruption, cancel, retries and timeouts.
- WAV validation and timestamped log. No API key is written to logs.

### Türkçe

#### Eklenen

- MVSep Zinciri: bir şarkıyı MVSep API'sindeki Demucs4 HT → DeEffect → Clean Vocals zincirinden geçiren ve `Vocal.wav` ile `Instrumental.wav` (16-bit WAV) üreten Windows 10/11 masaüstü uygulaması.
- Tek dosyalık Windows x64 exe; .NET kurulumu gerekmez.
- Sakin koyu arayüz, zincir görseli, ilerlemeli çoklu şarkı kuyruğu.
- Yarıda kalan işe devam, iptal, yeniden deneme ve zaman aşımı.
- WAV doğrulama ve zaman damgalı log. API anahtarı loglara yazılmaz.
