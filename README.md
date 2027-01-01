# MVSep Zinciri

Quity için hazırlanmış, Windows 10/11 üzerinde çalışan bağımsız bir masaüstü uygulaması. MVSep API'sini kullanarak bir şarkıyı **Demucs4 HT → DeEffect → Clean Vocals** zincirinden geçirir ve iki dosya üretir:

- `<şarkı adı> - Vocal.wav` (16-bit WAV)
- `<şarkı adı> - Instrumental.wav` (16-bit WAV)

VokalEdit'ten tamamen bağımsızdır.

![Ana pencere](artifacts/ui-main.png)

## Nasıl indirilir

1. [Releases](https://github.com/QuityRolled/MVSepZinciri/releases/latest) sayfasını aç.
2. `MVSepZinciri.exe` dosyasını indir (v1.0.0, tek dosya, yaklaşık 89 MB).
3. Exe'ye çift tıkla. .NET kurulumu gerekmez.

> Exe imzasız olduğu için Windows SmartScreen "Windows korumalı bilgisayarınızı korudu" uyarısı gösterebilir. **Daha fazla bilgi → Yine de çalıştır** ile açabilirsin.

## Nasıl çalışır

1. **Şarkı ekle** ile dosya seç (veya dosyaları pencereye sürükle).
2. **Ayrımı başlat**'a bas. Şarkılar sırayla işlenir.
3. Sonuçlar varsayılan olarak `Müzik\MVSep Zinciri` klasörüne yazılır. Çıktı klasörünü **⋯** menüsünden değiştirebilirsin.
4. İşlem yarıda kalırsa **Kaldığın yerden devam et** ile tamamlanan adımlar atlanır.

## API anahtarı nasıl girilir

Anahtarı al: <https://mvsep.com/en/user-api>

İki yol vardır:

- **Önerilen — ortam değişkeni:** Windows'ta `MVSEP_API_KEY` ortam değişkeni tanımlıysa uygulama anahtarı buradan okur. Ana ekranda **"Anahtar Secret'tan okundu"** durumu görünür ve ayarlardaki alan kilitlenir. Anahtar hiçbir dosyaya yazılmaz.
- **Ayarlar alanı:** Değişken tanımlı değilse sağ üstteki **Ayarlar** düğmesine bas, anahtarı **MVSep API anahtarı** alanına yapıştır ve **Kaydet**'e bas. Bağlantıyı **Bağlantıyı test et** ile doğrula.

Windows'ta kalıcı ortam değişkeni için: Sistem özellikleri → Ortam Değişkenleri → Kullanıcı değişkenleri.

> API anahtarı bu depoda ve kodda bulunmaz. Anahtarı bir dosyaya, komut satırına, loga veya depoya yazma.

## Özellikler

- Sakin, ferah koyu arayüz; az sayıda büyük düğme.
- Zarif zincir görseli: Şarkı → Demucs4 HT → DeEffect → Clean Vocals → Vocal, ayrıca Instrumental dalı.
- Çoklu şarkı kuyruğu ve ilerleme yüzdesi.
- Dayanıklı ağ davranışı: yeniden deneme, zaman aşımı, Türkçe hata mesajları.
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

- Ayarlar: `%APPDATA%\MVSepZinciri\settings.json` (anahtar Windows'ta DPAPI ile şifreli)
- Ara dosyalar: `%LOCALAPPDATA%\MVSepZinciri\work\`
- Varsayılan çıktı: `Müzik\MVSep Zinciri`

## Geliştirme

Gereksinim: **.NET 8 SDK**.

```powershell
# Geliştirme sırasında çalıştırma
dotnet run --project src\MVSepZinciri.App -c Release

# Testler
dotnet test tests\MVSepZinciri.Core.Tests\MVSepZinciri.Core.Tests.csproj -c Release
dotnet test tests\MVSepZinciri.UiSmokeTests\MVSepZinciri.UiSmokeTests.csproj -c Release

# Tek dosya Windows exe
dotnet publish src\MVSepZinciri.App\MVSepZinciri.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o dist\win-x64
```

Hepsini sırayla yapmak için: `.\build.ps1`. Linux'ta: `./build.sh` (arayüz testleri için `libfontconfig1` gerekir; yoksa `SKIP_UI_TESTS=1 ./build.sh`).

### Proje yapısı

- `src/MVSepZinciri.Core`: API istemcisi, ayarlar, `ApiKeyResolver`, işlem hattı, checkpoint
- `src/MVSepZinciri.App`: Avalonia 11 masaüstü arayüzü
- `tests/MVSepZinciri.Core.Tests`: 32 birim/akış testi
- `tests/MVSepZinciri.UiSmokeTests`: 3 başsız arayüz testi
- `artifacts/`: arayüz ekran görüntüleri

## Notlar

- Canlı MVSep API'si ve gerçek Windows arayüzü geliştirme ortamında (Linux sandbox) test edilemedi. İlk çalıştırmada **Ayarlar → Bağlantıyı test et** ve tek şarkılık bir deneme yapılmalı.
- Her şarkı üç MVSep işi harcar. İlk denemede kredi bakiyeni kontrol et.
- Aynı anda tek pencere kullan.
- Sorun olursa **Log → Kopyala** ile log alınabilir; loglarda API anahtarı bulunmaz.
