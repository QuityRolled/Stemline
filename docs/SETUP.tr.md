<img src="../logo/se-128.png" width="64" alt="Stemline">

# Stemline — kurulum ve kullanım dokümanı

Stemline Windows 10/11 ve Linux için bir masaüstü uygulamasıdır. MVSep API'sini kullanarak MVSep'in canlı model listesinden kurduğunuz zincirlerle şarkıları ayırır. Stemline, VokalEdit marka ailesinin ikinci uygulamasıdır (mavi → yeşil kimlik); üst bardaki **Hakkında** düğmesi sürümü ve lisansı gösterir.

## 1. Kurulum

**Windows (v1.5.0)**

1. [En son sürüm](https://github.com/QuityRolled/Stemline/releases/latest) sayfasından `stemline-setup.exe` dosyasını indirin.
2. Çalıştırın. Kurulum sihirbazında İngilizce/Türkçe dil seçimi, hedef klasör (varsayılan `%LOCALAPPDATA%\Stemline`), masaüstü/Başlat menüsü kısayolları ve **Kurulumdan sonra Stemline'ı başlat** seçeneği vardır. Kullanıcı başına kurulur; yönetici izni gerekmez.
3. Windows SmartScreen imzasız uygulama uyarısı verirse **Daha fazla bilgi → Yine de çalıştır** seçin.
4. Kurulum istemeyenler için `Stemline-win-x64.zip` içindeki `Stemline.exe` taşınabilir olarak çalışır.

**Linux (v1.5.0)**

1. `Stemline-linux-x64.tar.gz` dosyasını indirip çıkarın.
2. `./Stemline-linux-x64/install.sh` betiğini çalıştırın. Aynı Rust kurulum sihirbazı açılır (varsayılan `~/.local/share/Stemline`); uygulama menüsü girişi ve masaüstü başlatıcısı oluşturabilir. Sessiz: `./install.sh --silent --dir ~/.local/share/Stemline --no-launch`.
3. Ya da `Stemline-linux-amd64.deb` paketini `sudo apt install ./Stemline-linux-amd64.deb` ile kurun.

Ayarlar ve presetler Windows'ta `%APPDATA%\Stemline\`, Linux'ta `~/.config/Stemline` ve `~/.local/share/Stemline` altında tutulur.

### Güncellemeler

Stemline, **Ayarlar → Güncellemeler → Güncellemeleri otomatik kontrol et** açıkken GitHub Releases (`QuityRolled/Stemline`) adresini günde bir kez sessizce kontrol eder. Yeni sürüm varsa sürüm numarası ve notlarla **Şimdi güncelle** / **Sonra** penceresi gösterilir. **Şimdi güncelle** seçilmeden hiçbir şey indirilmez; indirme bitince **Yeniden başlat** güncellemeyi uygular (SHA256 doğrulamalı). X ve Esc pencereyi kapatır. Çalışan iş veya kaydedilmemiş değişiklik varsa Stemline önce uyarır. **Şimdi kontrol et** anında kontrol eder ve mevcut sürümü gösterir.

## 2. API anahtarı

MVSep hesabınızdan anahtar alın: <https://mvsep.com/en/user-api>.

### Yol A — ortam değişkeni (önerilen)

`MVSEP_API_KEY` adlı kullanıcı ortam değişkenini tanımlayıp Stemline'ı yeniden başlatın:

- Windows Ayarlar → Sistem → Hakkında → Gelişmiş sistem ayarları → Ortam Değişkenleri → Kullanıcı değişkenleri → **Yeni**.
- Değişken adı: `MVSEP_API_KEY`
- Değişken değeri: anahtarınız.

Değişken tanımlıyken uygulama **Anahtar Secret'tan okundu** durumunu gösterir, Ayarlar'daki anahtar alanı kilitlenir ve anahtar ayarlar dosyasına, loglara veya presetlere hiçbir zaman yazılmaz. Anahtarı değiştirmek için ortam değişkenini değiştirip uygulamayı yeniden başlatın.

PowerShell (geçerli kullanıcı, kalıcı):

```powershell
[Environment]::SetEnvironmentVariable('MVSEP_API_KEY', '<anahtarınız>', 'User')
```

Anahtar değerini bir dosyaya, betiğe, paylaştığınız komut satırına veya depoya yazmayın. Yalnızca kendi ortamınızda tanımlayın.

### Yol B — Ayarlar

1. **Ayarlar** düğmesini açın.
2. Anahtarı **MVSep API anahtarı** alanına yapıştırın.
3. **Kaydet**'e basın, ardından **Bağlantıyı test et** ile doğrulayın.

Anahtar `%APPDATA%\Stemline\settings.json` içinde, Windows DPAPI ile geçerli kullanıcıya şifrelenmiş olarak saklanır.

Eski bir `MVSepZinciri` kurulumu varsa `%APPDATA%\MVSepZinciri\settings.json` ilk açılışta `%APPDATA%\Stemline\settings.json` konumuna taşınır; kayıtlı anahtar korunur. Bu ayar dosyası hâlâ eski varsayılan çıktı klasörünü (`Music\MVSep Zinciri`) gösteriyorsa `Music\Stemline` yapılır.

## 3. İlk açılış

1. **Sunucu:** varsayılan **Global** (otomatik yönlendirme). Bağlantı testi tüm MVSep bölgelerini dener.
2. **Zaman aşımı:** istek başına varsayılan 60 saniye; yeniden denemeler 2, 4 ve 8 saniye bekler (toplam 4 deneme).
3. **Çıktı klasörü:** varsayılan `Music\Stemline`; **⋯ → Çıktı klasörünü değiştir…** veya Ayarlar'dan değiştirin. Ayarlar ekranı tam yolu gösterir; **Varsayılana dön** çıktı klasörünü `Music\Stemline` yoluna geri döndürür.
   - Eski sürümden kalan ve hâlâ eski varsayılan `Music\MVSep Zinciri` yolunu gösteren ayarlar, ayarlar yüklenirken otomatik olarak `Music\Stemline` yapılır. Kendi seçtiğiniz klasör korunur.
4. **Dil:** Ayarlar'dan English (varsayılan) veya Türkçe.
5. **Başarılı işten sonra temps klasörünü temizle:** varsayılan kapalı. Ara adım dosyalarını saklamak istemiyorsanız açın.

## 4. Şarkı ayırma

1. **Şarkı ekle**'ye basın, dosyaları pencereye sürükleyin veya **⋯ → Dosya yolu yapıştır** kullanın.
   Desteklenen biçimler: MP3, WAV, FLAC, OGG, WEBM, M4A, AAC, MP4.
2. **PRESET** listesinden bir preset seçin veya **HIZLI SLOTLAR 1–9** içinden birine tıklayın (dolu slot preseti seçip başlatır; boş slot seçili preseti atar).
3. **Ayrımı başlat**'a basın. Şarkılar sırayla işlenir; ilerleme ve ham log gösterilir.
4. Bir şarkı hatayla durursa nedeni giderin (ağ, anahtar, kredi) ve **Kaldığın yerden devam et**'e basın. Tamamlanan adımlar yeniden kullanılır, yarım kalan MVSep işi kayıtlı hash ile yeniden sorgulanır.

## 5. Çıktı klasörü düzeni

```
<çıktı kökü>\
  <şarkı adı>\
    Vocal.<wav|flac>
    Instrumental.<wav|flac>
    temps\
      01 - <model adı>.<wav|flac>
      01 - <model adı> (instrumental).<wav|flac>
      02 - <model adı>.<wav|flac>
      ...
```

- Her adım ara dosyasını `temps\` içine adım sırasına göre numaralandırarak yazar.
- Final `Vocal` (son adımın çıktısı) ve `Instrumental` (ilk model instrumental döndürdüyse ilk adımın instrumental çıktısı) şarkı klasörüne, `temps\` dışına yazılır.
- `<şarkı adı>` klasörü zaten varsa ve boş değilse `(2)`, `(3)`… kullanılır — hiçbir şeyin üzerine yazılmaz.
- Çıktı biçimi her adımın ayarına göre belirlenir: WAV 16-bit (`output_format=1`) veya FLAC 16-bit (`output_format=2`). Final dosyanın uzantısı onu üreten adımın biçimidir.
- Eski düz çıktılar (`<çıktı kökü>\<şarkı adı> - Vocal.wav` vb.) korunur, dokunulmaz.

## 6. Presetler

Üst çubuktaki **Presetler** düğmesini açın.

### Model listesi

- Uygulama MVSep'in canlı listesinin tamamını yükler (`GET /api/app/algorithms?scopes=single_upload,no_upload,matchering_upload`, token gerekmez). "Adım ekle" kutusunun üstündeki durum satırı listenin canlı, önbellekten veya dahili kısa listeden geldiğini söyler.
- **Grup** ile kategoriye göre filtreleyin, **Model** ile modeli seçin.
- Model seçenekleri (add_opt1/2/3+) açılır liste olur; sabit seçenek yoksa metin kutusu gösterilir.
- **Modelleri yenile** canlı listeyi yeniden çeker. İstek başarısız olursa uygulama `%LOCALAPPDATA%\Stemline\models-cache.json` önbelleğine, o da yoksa dahili kısa listeye düşer ve durum satırında bunu belirtir.

### Kurma ve kaydetme

1. **Yeni preset**'e basın.
2. Preset adını girin.
3. Grup, Model, seçenekler ve **Çıktı biçimi** seçip **Adım ekle**'ye basın. Her adım için tekrarlayın; ↑ / ↓ / Kaldır ile düzenleyin.
4. Tek tıkla kullanmak için **Slota ata** listesinden bir hızlı slot seçin.
5. Yeni preset için **Yeni kaydet**, seçili preseti güncellemek (adını değiştirmek dahil) için **Değişiklikleri kaydet**'e basın.

1. adım giriş şarkısını alır. Sonraki her adım önceki adımın ana çıktısını girdi alır. İlk adım normalde vokal ve instrumental üreten bir model olmalıdır (örneğin Demucs4 HT veya bir Ensemble).

### Yönetim

- **Kopyala** seçili preseti çoğaltır.
- **Sil** preseti kaldırır (son kalan preset silinemez).
- **Yukarı taşı / Aşağı taşı** sırayı değiştirir.
- **JSON dışa aktar** bir MVSep preset grafiği dosyası yazar (`{ "name": "...", "graph": { "version": 1, "nodes": {...}, "edges": [...] } }`). Paylaşabilir, MVSep web preset editörüne aktarabilir veya Stemline'a yeniden aktarabilirsiniz (round-trip).

### Görsel grafik editörü

Grafik presetini veya lineer preseti listeden **Düzenle** düğmesiyle açın. Editör MVSep grafik v1 JSON'unu okur ve yazar.

- **Düğüm ekleme:** **Algorithm ekle**, **Ensemble ekle**, **Output ekle** düğmelerini kullanın veya boş tuvale sağ tıklayın / çift tıklayın. Düğüm imlecin olduğu yere gelir.
- **Taşıma ve seçme:** düğümü başlığından sürükleyin. Boş tuvali sürükleyerek kaydırın; fare tekerleği yakınlaştırır. Boş tuvalde Shift+sürükleme kutu seçimi yapar; Ctrl+tıklama seçimi değiştirir; seçili düğümler birlikte taşınır.
- **Bağlama:** sağdaki çıkış yuvasından (kök rengine göre renkli) soldaki giriş yuvasına sürükleyin. Bağlantıya tıklayıp Delete'e basın veya çift tıklayın: silinir. Delete seçili düğümleri de siler (Input korunur).
- **Düğümdeki kırmızı şerit** o düğümdeki hatayı açıklar: döngü, eksik port, çift bağlantı, aynı çıkışın aynı düğüme iki kez bağlanması, boş/çift çıktı etiketi, geçersiz ensemble ağırlığı veya 2'den az ensemble girişi. Hatalı grafik kaydedilemez veya çalıştırılamaz.
- **Algorithm düğümü:** canlı listeden model seçin, her model seçeneğini açılır listeden ayarlayın. **Ensemble düğümü:** −/+ ile **Girişler** sayısı (en az 2), her giriş için ağırlık (%) ve mod (`Ortalama (dalga biçimi)` = `avg_wave`). **Output düğümü:** **Etiket** ve **Yeniden kodlama** (`Yeniden kodlama yok (WAV/16-bit)` = `output_format: 1`, `FLAC (16-bit)` = `2`).
- **Geri/ileri/kopyala/yapıştır:** Ctrl+Z, Ctrl+Y, Ctrl+C, Ctrl+V. Kaydedilmemiş değişiklikle kapatınca **Kaydet / Kaydetme / İptal** sorulur.
- **JSON dışa aktar** düğüm `pos` değerleriyle MVSep biçimini yazar. `pos` alanı olmayan içe aktarılmış düğümler otomatik yerleştirilir. Lineer preset eşdeğer grafik olarak açılır; kaydetmek bir kez grafik presetine dönüştürme onayı ister. MVSep `preset_id` / `?load=` presetleri salt okunur kalır.
- **JSON / MVSep bağlantısı içe aktar** MVSep preset grafiği JSON'u (MVSep web preset editöründen dışa aktarılan dosya), eski Stemline `stemline-preset` adım JSON'u, MVSep preset bağlantısı (`https://mvsep.com/presets?load=ID`) veya `{"preset_id": ID}` kabul eder.
- Presetler ve slot atamaları `%APPDATA%\Stemline\presets.json` içinde saklanır.

### Grafik presetler

- MVSep grafiğindeki düğüm tipleri: `input` (kaynak, çıkış portu `out`), `algorithm` (`params.render_id` = MVSep `sep_type`, `params.options` nesne veya `[]`; seçenekler `model_type` gibi MVSep anahtarlarını kullanır ve iş çalışırken `add_optN` alanına eşlenir), `ensemble` (`inputs`, boşlukla ayrılmış `weights`, `mode: avg_wave`; girişler `in1…inN`, çıkış `out`), `output` (`label`; giriş `in`). `pos` yalnızca editör yerleşimidir.
- Paralel dallar bağımlılık sırasıyla çalışır. `ensemble` düğümü girişleri bilgisayarınızda örnek örnek ağırlıklı ortalama (`avg_wave`) ile 16-bit WAV'a birleştirir. Girişler aynı örnekleme hızı, kanal sayısı ve uzunlukta WAV (16/24/32-bit PCM veya 32-bit float) olmalıdır; ensemble için FLAC girişler desteklenmez.
- Her `output` düğümü şarkı klasörüne `label` adıyla yazılır (örneğin `vocals.wav`, `instrumental.wav`); uzantı kaynak dosyadan gelir.
- Ara algoritma dosyaları `temps\NN - <model>.<uzantı>` düzeninde kalır (ek portlar için ` (instrumental)` / ` (other)` son eki gelir); ensemble sonuçları `temps\NN - ensemble - <çıktı etiketi>.wav` adıyla kaydedilir.
- Düzenleyicide grafik preseti seçilince salt okunur özet ve düğüm sayıları görünür. Yeniden adlandırma, kopyalama, silme, sıralama, slota atama, çalıştırma ve dışa aktarma yapılabilir. Grafik yapısını değiştirmek için preseti MVSep editöründe veya JSON dosyasında düzenleyip yeniden içe aktarın.

### İçe aktarma hataları

Bozuk veya eksik dosyada pencerede anlaşılır bir mesaj gösterilir: boş dosya, geçersiz JSON, bilinmeyen düğüm türü, desteklenmeyen grafik sürümü, eksik input veya output düğümü, eksik/geçersiz port, çift bağlantı, döngü, geçersiz ensemble ağırlığı veya modu, geçersiz/çift çıktı etiketi, adım yok, geçersiz adım/model kimliği veya desteklenmeyen preset biçimi. Eski Stemline adım alanları hâlâ kabul edilir: `modelId` / `model_id` / `sep_type`, `modelName` / `model_name` / `name`, `outputFormat` / `output_format` ve `options` içinde ya da adımın üst düzeyinde `add_opt1…`.

### MVSep preset uyumluluğu

- **MVSep web preset grafiği JSON'u (içe ve dışa aktarma):** desteklenir. Grafik presetler Stemline içinde yerel olarak yürütülür: her algoritma düğümü hesabınızda bir MVSep işi oluşturur ve kredinizi kullanır. MVSep'ten içe aktarılan seçenekler (`model_type` vb.) dışa aktarımda korunur ve iş çalışırken `add_optN` alanına eşlenir.
- **MVSep hesabınızda `preset_id` ile çalışır:** bir bağlantı veya `{"preset_id": ID}` içe aktarın. Presetin yerel grafiği yoktur; çalıştırılırken Stemline ses dosyasıyla `preset_id` gönderir ve dönen her stem'i şarkı klasörüne kaydeder. MVSep hesabınızdaki kayıtlı preset ve o hesabın kredisi kullanılır. Bu davranış değişmedi.
- Bilinen sınırlar: `avg_wave` dışındaki ensemble modları anlaşılır mesajla reddedilir; FLAC ensemble girişi olarak kullanılamaz.

## 7. Sorun giderme

- **"MVSep API anahtarı yok"**: `MVSEP_API_KEY` tanımlayın veya Ayarlar'dan anahtarı girin, ardından **Bağlantıyı test et**'e basın.
- **401 / geçersiz anahtar**: MVSep hesabınızdaki anahtarı kontrol edin; ortam değişkeni değişikliği için uygulamayı yeniden başlatın.
- **Testte sunucu erişilemiyor**: başka bir sunucu veya Global deneyin, ağ/proxy ayarlarını kontrol edin.
- **Model listesi önbellekten veya dahili listeden**: canlı istek başarısız oldu; çevrimiçiyken **Modelleri yenile**'ye basın. Önbellekteki liste kullanılabilir kalır.
- **Bir adım başarısız oldu**: tamamlanan adımlar korunur; **Kaldığın yerden devam et**'e basın. **Log → Kopyala** ile logu alabilirsiniz (API anahtarı logda bulunmaz).
- **Presetleri sıfırlama**: uygulamayı kapatıp `%APPDATA%\Stemline\presets.json` dosyasını silin veya adını değiştirin; varsayılan zincir yeniden oluşturulur. `%LOCALAPPDATA%\Stemline\models-cache.json` dosyasını silmek model önbelleğini yeniler.

## 8. Notlar

- Her adım ve grafikteki her algoritma düğümü bir MVSep işi ve hesabın kredisini kullanır.
- Özel girdi isteyen modeller (matchering hedef/referans, dosya yüklemeyen metin modelleri) listede görünür; ancak Stemline tek ses dosyası gönderir, bu modeller Stemline'dan kullanılamayabilir.
- Kurulumdan sonra hesabınızı, anahtarınızı, sunucuyu ve seçtiğiniz preseti doğrulamak için tek şarkılık bir deneme yapın.
