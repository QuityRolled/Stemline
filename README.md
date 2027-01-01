# Stemline

Quity için hazırlanmış, Windows 10/11 üzerinde çalışan bağımsız bir masaüstü uygulaması. MVSep API'sini kullanarak bir şarkıyı **Demucs4 HT → DeEffect → Clean Vocals** zincirinden geçirir ve iki dosya üretir:

- `<şarkı adı> - Vocal.wav` (16-bit WAV)
- `<şarkı adı> - Instrumental.wav` (16-bit WAV)

Arayüz varsayılan olarak İngilizcedir. Ayarlar'dan **Türkçe** seçilebilir.

![Ana pencere](artifacts/ui-main.png)

## Nasıl indirilir

1. [Releases](https://github.com/QuityRolled/Stemline/releases/latest) sayfasını aç.
2. `Stemline.exe` dosyasını indir (v1.1.0, tek dosya, yaklaşık 89 MB).
3. Exe'ye çift tıkla. .NET kurulumu gerekmez.

> Exe imzasız olduğu için Windows SmartScreen "Windows korumalı bilgisayarınızı korudu" uyarısı gösterebilir. **Daha fazla bilgi → Yine de çalıştır** ile açabilirsin.

## Nasıl çalışır

1. **Add songs** (Türkçe: **Şarkı ekle**) ile dosya seç (veya dosyaları pencereye sürükle).
2. **Start separation** (Türkçe: **Ayrımı başlat**)'a bas. Şarkılar sırayla işlenir.
3. Sonuçlar varsayılan olarak `Müzik\Stemline` klasörüne yazılır. Çıktı klasörünü **⋯** menüsünden değiştirebilirsin.
4. İşlem yarıda kalırsa **Resume** (Türkçe: **Kaldığın yerden devam et**) ile tamamlanan adımlar atlanır.

## Dil

Sağ üstteki **Settings / Ayarlar** düğmesine bas ve **Language / Dil** listesinden `English` veya `Türkçe` seç. Seçim hemen uygulanır ve `%APPDATA%\Stemline\settings.json` içinde saklanır. Eski `%APPDATA%\MVSepZinciri\settings.json` dosyası varsa ilk açılışta yeni konuma taşınır; kayıtlı API anahtarı korunur.

## API anahtarı nasıl girilir

Anahtarı al: <https://mvsep.com/en/user-api>

İki yol vardır:

- **Önerilen — ortam değişkeni:** Windows'ta `MVSEP_API_KEY` ortam değişkeni tanımlıysa uygulama anahtarı buradan okur. Ana ekranda **"Key read from Secret"** (Türkçe: **"Anahtar Secret'tan okundu"**) durumu görünür ve ayarlardaki alan kilitlenir. Anahtar hiçbir dosyaya yazılmaz.
- **Ayarlar alanı:** Değişken tanımlı değilse **Settings** düğmesine bas, anahtarı **MVSep API key** alanına yapıştır ve **Save**'e bas. Bağlantıyı **Test connection** ile doğrula.

Windows'ta kalıcı ortam değişkeni için: Sistem özellikleri → Ortam Değişkenleri → Kullanıcı değişkenleri.

> API anahtarı bu depoda ve kodda bulunmaz. Anahtarı bir dosyaya, komut satırına, loga veya depoya yazma.

## Özellikler

- Sakin, ferah koyu arayüz; az sayıda büyük düğme.
- İki dil: English (varsayılan) ve Türkçe.
- Zarif zincir görseli: Song → Demucs4 HT → DeEffect → Clean Vocals → Vocal, ayrıca Instrumental dalı.
- Çoklu şarkı kuyruğu ve ilerleme yüzdesi.
- Dayanıklı ağ davranışı: yeniden deneme, zaman aşımı, anlaşılır hata mesajları.
- Kaldığın yerden devam ve iptal.
- WAV doğrulama ve zaman damgalı log (API anahtarı loglara yazılmaz).

## MVSep API doğrulaması

| Uygulamadaki adım | MVSep modeli | `sep_type` | Ek parametre | `output_format` |
|---|---|---:|---|---:|
| Demucs4 HT | `htdemucs_ft` | `20` | `add_opt1=0` | `1` |
| DeEffect | DeEffect vocals by gilliaan | `138` | — | `1` |
| Clean Vocals | DeNoise by aufr33 and gabox | `47` | `add_opt1=0` | `1` |

`output_format=1` WAV 16-bit demektir. Varsayılan sunucu Global'dir (`https://mvsep.com/api`). Bağlantı testi beş sunucuyu dener.

## Çalışma klasörleri

- Ayarlar: `%APPDATA%\Stemline\settings.json` (anahtar Windows'ta DPAPI ile şifreli)
- Ara dosyalar: `%LOCALAPPDATA%\Stemline\work\`
- Varsayılan çıktı: `Müzik\Stemline`

## Geliştirme

Gereksinim: **.NET 8 SDK**.

```powershell
# Geliştirme sırasında çalıştırma
dotnet run --project src\Stemline.App -c Release

# Testler
dotnet test tests\Stemline.Core.Tests\Stemline.Core.Tests.csproj -c Release
dotnet test tests\Stemline.UiSmokeTests\Stemline.UiSmokeTests.csproj -c Release

# Tek dosya Windows exe
dotnet publish src\Stemline.App\Stemline.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o dist\win-x64
```

Hepsini sırayla yapmak için: `.\build.ps1`. Linux'ta: `./build.sh` (arayüz testleri için `libfontconfig1` gerekir; yoksa `SKIP_UI_TESTS=1 ./build.sh`).

### Proje yapısı

- `src/Stemline.Core`: API istemcisi, ayarlar, yerelleştirme (`Localization.cs`), `ApiKeyResolver`, işlem hattı, checkpoint
- `src/Stemline.App`: Avalonia 11 masaüstü arayüzü
- `tests/Stemline.Core.Tests`: 37 birim/akış testi
- `tests/Stemline.UiSmokeTests`: 4 başsız arayüz testi
- `artifacts/`: arayüz ekran görüntüleri

## Notlar

- Canlı MVSep API'si ve gerçek Windows arayüzü geliştirme ortamında (Linux sandbox) test edilemedi. İlk çalıştırmada **Settings → Test connection** ve tek şarkılık bir deneme yapılmalı.
- Her şarkı üç MVSep işi harcar. İlk denemede kredi bakiyeni kontrol et.
- Aynı anda tek pencere kullan.
- Sorun olursa **Log → Copy** ile log alınabilir; loglarda API anahtarı bulunmaz.
