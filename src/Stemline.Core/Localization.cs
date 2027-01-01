using System.Globalization;

namespace Stemline.Core;

public enum AppLanguage
{
    English,
    Turkish,
}

/// <summary>
/// Uygulamanın iki dilli metinleri. Varsayılan dil İngilizcedir; dil ayarlardan değiştirilir.
/// </summary>
public static class L
{
    private static AppLanguage _language = AppLanguage.English;

    public static AppLanguage Language
    {
        get => _language;
        set => _language = value;
    }

    public static bool IsTurkish => _language == AppLanguage.Turkish;

    public static string Code => _language == AppLanguage.Turkish ? "tr" : "en";

    public static AppLanguage FromCode(string? code) =>
        string.Equals(code, "tr", StringComparison.OrdinalIgnoreCase) ? AppLanguage.Turkish : AppLanguage.English;

    public static string T(string key) => Lookup(key, IsTurkish);

    public static string F(string key, params object?[] args) =>
        string.Format(CultureInfo.InvariantCulture, Lookup(key, IsTurkish), args);

    private static string Lookup(string key, bool tr)
    {
        if (Strings.TryGetValue(key, out var pair))
            return tr ? pair.Tr : pair.En;
        return key;
    }

    private static readonly Dictionary<string, (string En, string Tr)> Strings = new()
    {
        // ---------------------------------------------------------------
        // Uygulama genel
        // ---------------------------------------------------------------
        ["AppTitle"] = ("Stemline", "Stemline"),
        ["AppSubtitle"] = ("Three-step vocal cleanup chain with the MVSep API", "MVSep API ile üç adımlı vokal temizleme zinciri"),
        ["AppReady"] = ("Stemline is ready.", "Stemline hazır."),

        // ---------------------------------------------------------------
        // Sunucu bölgeleri
        // ---------------------------------------------------------------
        ["Region.global"] = ("Global (automatic routing)", "Global (otomatik yönlendirme)"),
        ["Region.de"] = ("Germany (de)", "Almanya (de)"),
        ["Region.de2"] = ("Germany 2 (de2)", "Almanya 2 (de2)"),
        ["Region.sg"] = ("Singapore (sg)", "Singapur (sg)"),
        ["Region.hk"] = ("Hong Kong (hk) · deprecated", "Hong Kong (hk) · kullanımdan kalktı"),
        ["RegionShort.global"] = ("Global", "Global"),
        ["RegionShort.de"] = ("Germany", "Almanya"),
        ["RegionShort.de2"] = ("Germany 2", "Almanya 2"),
        ["RegionShort.sg"] = ("Singapore", "Singapur"),
        ["RegionShort.hk"] = ("Hong Kong", "Hong Kong"),

        // ---------------------------------------------------------------
        // Zincir adımları ve düğümler
        // ---------------------------------------------------------------
        ["StepVerb.demucs"] = ("separate", "ayır"),
        ["StepVerb.deeffect"] = ("remove effects", "efektleri sil"),
        ["StepVerb.clean"] = ("clean", "temizle"),
        ["NodeSongTitle"] = ("Song", "Şarkı"),
        ["NodeSongSubtitle"] = ("input", "giriş"),
        ["NodeSongBadge"] = ("input", "giriş"),
        ["NodeDemucsSubtitle"] = ("separate", "ayır"),
        ["NodeDemucsBadge"] = ("step 1", "1. adım"),
        ["NodeDeEffectSubtitle"] = ("remove effects", "efektleri sil"),
        ["NodeDeEffectBadge"] = ("step 2", "2. adım"),
        ["NodeCleanSubtitle"] = ("clean", "temizle"),
        ["NodeCleanBadge"] = ("step 3", "3. adım"),
        ["NodeVocalSubtitle"] = ("16-bit WAV", "WAV 16-bit"),
        ["NodeInstrumentalSubtitle"] = ("WAV", "WAV"),
        ["NodeOutputBadge"] = ("output", "çıktı"),
        ["NodeBadgeRunning"] = ("running", "çalışıyor"),
        ["NodeBadgeDone"] = ("done", "bitti"),
        ["NodeBadgeError"] = ("error", "hata"),
        ["NodeBadgeCancelled"] = ("cancelled", "iptal"),
        ["LogChain"] = ("Chain: Song → Demucs4 HT → DeEffect → Clean Vocals → Vocal + Instrumental (16-bit WAV)", "Zincir: Şarkı → Demucs4 HT → DeEffect → Clean Vocals → Vocal + Instrumental (WAV 16-bit)"),

        // ---------------------------------------------------------------
        // Log / durum
        // ---------------------------------------------------------------
        ["LogServer"] = ("Server: {0} ({1}) · timeout: {2} s", "Sunucu: {0} ({1}) · zaman aşımı: {2} sn"),
        ["LogKeySecret"] = ("API key: read from the Secret (MVSEP_API_KEY).", "API anahtarı: Secret'tan okundu (MVSEP_API_KEY)."),
        ["LogKeySettings"] = ("API key: read from the settings file (hidden).", "API anahtarı: ayarlar dosyasından okundu (gizli)."),
        ["LogKeyMissing"] = ("⚠ No API key saved.", "⚠ API anahtarı kayıtlı değil."),
        ["LogOutputFolder"] = ("Output folder: {0}", "Çıktı klasörü: {0}"),
        ["InfoNoKey"] = ("No MVSep API key. Enter your key in 'Settings' or set the MVSEP_API_KEY project secret.", "MVSep API anahtarı yok. 'Ayarlar' düğmesinden anahtarınızı girin veya MVSEP_API_KEY proje Secret'ını tanımlayın."),
        ["LogServerSelected"] = ("Server selected: {0} ({1})", "Sunucu seçildi: {0} ({1})"),
        ["SecretStatus"] = ("Key read from Secret", "Anahtar Secret'tan okundu"),
        ["ApiKeyWatermarkSecret"] = ("Key is read from Secret", "Anahtar Secret'tan okunuyor"),
        ["ApiKeyWatermark"] = ("Paste a new API key here", "Yeni API anahtarını buraya yapıştırın"),
        ["LogOutputLocked"] = ("⚠ The output folder cannot be changed while a job is running.", "⚠ İşlem sürerken çıktı klasörü değiştirilemez."),
        ["ErrOutputUnusable"] = ("Output folder cannot be used: {0}", "Çıktı klasörü kullanılamıyor: {0}"),
        ["LogSettingsSaveFailed"] = ("⚠ Settings could not be saved: {0}", "⚠ Ayar değişikliği kaydedilemedi: {0}"),
        ["LogListLocked"] = ("⚠ The song list cannot be changed while a job is running.", "⚠ İşlem sürerken şarkı listesi değiştirilemez."),
        ["LogFileMissing"] = ("⚠ File not found: {0}", "⚠ Dosya bulunamadı: {0}"),
        ["LogUnsupportedFormat"] = ("⚠ Unsupported file format: {0}", "⚠ Desteklenmeyen dosya biçimi: {0}"),
        ["LogAlreadyListed"] = ("• Already in the list: {0}", "• Zaten listede: {0}"),
        ["LogAdded"] = ("＋ Added to list: {0}", "＋ Listeye eklendi: {0}"),
        ["LogSavedProgressFound"] = (" (saved progress found)", " (kayıtlı ilerleme bulundu)"),
        ["LogInvalidPath"] = ("⚠ Invalid file path: {0}", "⚠ Geçersiz dosya yolu: {0}"),
        ["LogRemoved"] = ("－ Removed from list: {0}", "－ Listeden çıkarıldı: {0}"),
        ["LogListCleared"] = ("List cleared ({0} songs). Intermediate outputs are kept in the work folder.", "Liste temizlendi ({0} şarkı). Ara çıktılar çalışma klasöründe korunur."),
        ["LogClearLocked"] = ("⚠ The song list cannot be cleared while a job is running.", "⚠ İşlem sürerken şarkı listesi temizlenemez."),
        ["LogCopied"] = ("Log copied to the clipboard.", "Log panoya kopyalandı."),

        // ---------------------------------------------------------------
        // Şarkı listesi
        // ---------------------------------------------------------------
        ["SongCount"] = ("{0} songs", "{0} şarkı"),
        ["SummaryEmpty"] = ("List is empty", "Liste boş"),
        ["SummaryDone"] = ("{0}/{1} completed", "{0}/{1} tamamlandı"),
        ["SummaryRunning"] = ("{0} running", "{0} çalışıyor"),
        ["SummaryError"] = ("{0} failed", "{0} hata"),
        ["SummaryCancelled"] = ("{0} cancelled", "{0} iptal"),
        ["SummaryWaiting"] = ("{0} waiting", "{0} bekliyor"),
        ["CancelButton"] = ("Cancel", "İptal et"),
        ["CancellingButton"] = ("Cancelling…", "İptal ediliyor…"),
        ["PrimaryAllDone"] = ("All done", "Tümü tamamlandı"),
        ["PrimaryResume"] = ("Resume", "Kaldığın yerden devam et"),
        ["PrimaryStart"] = ("Start separation", "Ayrımı başlat"),

        // ---------------------------------------------------------------
        // Şarkı durumları
        // ---------------------------------------------------------------
        ["SongWaiting"] = ("Waiting", "Bekliyor"),
        ["SongRunning"] = ("Running", "Çalışıyor"),
        ["SongDone"] = ("Done", "Tamamlandı"),
        ["SongError"] = ("Error", "Hata"),
        ["SongCancelled"] = ("Cancelled", "İptal edildi"),
        ["SongWaitingDetail"] = ("Queued · press 'Start separation' to begin", "Sırada · başlatmak için 'Ayrımı başlat'a bas"),
        ["SongPreparing"] = ("Preparing…", "Hazırlanıyor…"),
        ["SongCancelledDetail"] = ("Cancelled · use 'Resume' to continue", "İptal edildi · 'Kaldığın yerden devam et' ile sürdürebilirsin"),
        ["SongDoneDetail"] = ("Vocal: {0} · Instrumental: {1}", "Vocal: {0} · Instrumental: {1}"),

        // ---------------------------------------------------------------
        // Ayarlar
        // ---------------------------------------------------------------
        ["HintKeySecret"] = ("This field cannot be edited; the key is read from the MVSEP_API_KEY environment variable (project Secret). You can change server, timeout, output folder and language.", "Alan düzenlenemez; anahtar MVSEP_API_KEY ortam değişkeninden (proje Secret'ı) okunuyor. Sunucu, zaman aşımı, çıktı klasörü ve dili değiştirebilirsiniz."),
        ["HintNoKey"] = ("No key saved yet. You can get one from the API page of your MVSep account.", "Henüz kayıtlı anahtar yok. MVSep hesabınızdaki API sayfasından anahtarınızı alabilirsiniz."),
        ["HintHasKey"] = ("A key is saved. Type a new key to replace it; if you leave this field empty, the current key is kept.", "Kayıtlı bir anahtar var. Değiştirmek için yeni anahtarı yazın; boş bırakırsanız mevcut anahtar korunur."),
        ["ErrTimeoutRange"] = ("Timeout must be between {0} and {1} seconds.", "Zaman aşımı {0} ile {1} saniye arasında olmalı."),
        ["ErrKeyRequired"] = ("An MVSep API key is required. Enter your key or get a new one from the MVSep API page.", "MVSep API anahtarı gerekli. Anahtarınızı girin veya MVSep API sayfasından yeni bir anahtar alın."),
        ["ErrSettingsSave"] = ("Settings could not be saved: {0}", "Ayarlar kaydedilemedi: {0}"),
        ["LogSettingsSaved"] = ("✓ Settings saved · server: {0} ({1}) · timeout: {2} s · API key: {3}", "✓ Ayarlar kaydedildi · sunucu: {0} ({1}) · zaman aşımı: {2} sn · API anahtarı: {3}"),
        ["KeyLogSecret"] = ("read from Secret", "Secret'tan okunuyor"),
        ["KeyLogUpdated"] = ("updated", "güncellendi"),
        ["KeyLogUnchanged"] = ("unchanged", "değişmedi"),
        ["InfoSettingsSaved"] = ("Settings saved. Use 'Test connection' to check the connection.", "Ayarlar kaydedildi. Bağlantıyı test etmek için 'Bağlantıyı test et' düğmesini kullanabilirsiniz."),
        ["LogPathLocked"] = ("⚠ Songs cannot be added while a job is running.", "⚠ İşlem sürerken şarkı eklenemez."),
        ["ErrPathEmpty"] = ("Enter or paste at least one file path.", "En az bir dosya yolu yazın veya yapıştırın."),
        ["ErrPathNoValidFile"] = ("No valid audio file was found. Check the path and file format.", "Geçerli bir ses dosyası bulunamadı. Yolu ve dosya biçimini kontrol edin."),
        ["TestStarting"] = ("Connection test starting: {0} | up to 8 s per server", "Bağlantı testi başlıyor: {0} | sunucu başına en fazla 8 sn"),
        ["TestSelectedUnreachable"] = ("API key could not be verified because the selected server ({0}) is unreachable.", "Seçili sunucu ({0}) erişilemediği için API anahtarı doğrulanamadı."),
        ["TestNoKey"] = ("No API key entered; only server reachability was tested.", "API anahtarı girilmedi; yalnızca sunucu erişimi test edildi."),
        ["TestAccountVerified"] = ("account verified", "hesap doğrulandı"),
        ["TestCredits"] = (" · {0} credits", " · {0} kredi"),
        ["TestKeyValid"] = ("API key valid · {0} · {1}{2}{3}", "API anahtarı geçerli · {0} · {1}{2}{3}"),
        ["TestFromSecret"] = (" · from Secret", " · Secret'tan"),
        ["TestKeyInvalid"] = ("API key is invalid or unauthorized. Check your key.", "API anahtarı geçersiz veya yetkisiz. Anahtarınızı kontrol edin."),
        ["TestKeyFailed"] = ("API key could not be verified: {0}", "API anahtarı doğrulanamadı: {0}"),
        ["TestReachable"] = ("Reachable", "Erişilebilir"),
        ["TestUnreachable"] = ("Unreachable", "Erişilemiyor"),
        ["TestRowOk"] = ("✓ {0} ({1}): reachable · {2} ms", "✓ {0} ({1}): erişilebilir · {2} ms"),
        ["TestRowFail"] = ("✗ {0} ({1}): {2}", "✗ {0} ({1}): {2}"),
        ["LogQueueNoKey"] = ("⚠ No MVSep API key. Enter your key first.", "⚠ MVSep API anahtarı yok. Önce anahtarınızı girin."),
        ["InfoQueueNoKey"] = ("An MVSep API key is required to start separation. Add your key in 'Settings'.", "Ayrımı başlatmak için MVSep API anahtarı gerekli. 'Ayarlar' düğmesinden anahtarınızı ekleyin."),
        ["ErrOutputCreate"] = ("Output folder could not be created: {0}", "Çıktı klasörü oluşturulamadı: {0}"),
        ["LogQueueStarted"] = ("▶ Queue started · {0} songs to process · server: {1} · timeout: {2} s", "▶ Kuyruk başlatıldı · {0} şarkı işlenecek · sunucu: {1} · zaman aşımı: {2} sn"),
        ["LogResumeHint"] = ("   Use 'Resume' to continue this song.", "   'Kaldığın yerden devam et' ile bu şarkıyı sürdürebilirsin."),
        ["StageUnexpectedTitle"] = ("Unexpected error", "Beklenmeyen hata"),
        ["StagePrepTitle"] = ("Preparation", "Hazırlık"),
        ["ErrUnexpected"] = ("Unexpected error: {0}", "Beklenmeyen hata: {0}"),
        ["LogQueueStopped"] = ("■ Queue stopped. Remaining songs are waiting.", "■ Kuyruk durduruldu. Kalan şarkılar bekliyor."),
        ["InfoCancelled"] = ("Cancelled. Completed steps are kept; use 'Resume' to continue.", "İşlem iptal edildi. Tamamlanan adımlar korundu; 'Kaldığın yerden devam et' ile sürdürebilirsin."),
        ["LogQueueStoppedAuth"] = ("■ Queue stopped: API key is invalid.", "■ Kuyruk durduruldu: API anahtarı geçersiz."),
        ["InfoAuthFailed"] = ("API key is invalid or unauthorized. Update your key in 'Settings' and try again with 'Resume'.", "API anahtarı geçersiz veya yetkisiz. 'Ayarlar' düğmesinden anahtarınızı güncelleyip 'Kaldığın yerden devam et' ile tekrar deneyin."),
        ["LogQueueDone"] = ("✓ Queue completed.", "✓ Kuyruk tamamlandı."),
        ["InfoAllDone"] = ("All songs completed ({0}). Outputs: {1}", "Tüm şarkılar tamamlandı ({0}). Çıktılar: {1}"),
        ["LogQueueDoneErrors"] = ("■ Queue completed: {0} done, {1} failed.", "■ Kuyruk tamamlandı: {0} şarkı tamam, {1} şarkıda hata var."),
        ["InfoQueueDoneErrors"] = ("{0} songs completed, {1} failed. Details are in the list and the raw log.", "{0} şarkı tamamlandı, {1} şarkıda hata var. Ayrıntılar listede ve Raw Log Çıktısı'nda."),
        ["LogCancelRequested"] = ("Cancellation requested...", "İptal isteniyor..."),

        // ---------------------------------------------------------------
        // Çekirdek: API hataları
        // ---------------------------------------------------------------
        ["ApiTimeout"] = ("Connection timed out ({0} s). Server: {1}. Test the connection and pick another server or increase the timeout.", "Bağlantı zaman aşımına uğradı ({0} sn). Sunucu: {1}. Bağlantıyı test edip başka bir sunucu seçin veya zaman aşımını artırın."),
        ["ApiDnsFail"] = ("Server name could not be resolved. Check your internet connection or DNS settings.", "Sunucu adı çözümlenemedi. İnternet bağlantınızı veya DNS ayarlarınızı kontrol edin."),
        ["ApiConnRefused"] = ("The server refused the connection.", "Sunucu bağlantıyı reddetti."),
        ["ApiNoResponse"] = ("The server did not respond within {0} seconds.", "Sunucu {0} saniye içinde yanıt vermedi."),
        ["ApiNetworkUnreachable"] = ("No network connection or the server cannot be reached.", "Ağ bağlantısı yok veya sunucuya ulaşılamıyor."),
        ["ApiConnFailed"] = ("Could not connect. Check your internet connection.", "Bağlantı kurulamadı. İnternet bağlantınızı kontrol edin."),
        ["ApiNetwork"] = ("Could not connect to the server ({0}). {1}", "Sunucuya bağlanılamadı ({0}). {1}"),
        ["ApiUnauthorized"] = ("API key is invalid or unauthorized (401). Check your key in 'Settings'.", "API anahtarı geçersiz veya yetkisiz (401). 'Ayarlar' düğmesinden anahtarınızı kontrol edin."),
        ["ApiServerError"] = ("The MVSep server returned a temporary error (HTTP {0}). Retrying in a few seconds.", "MVSep sunucusu geçici bir hata döndürdü (HTTP {0}). Birkaç saniye sonra tekrar denenecek."),
        ["ApiProtocolTransient"] = ("No valid response from MVSep. The connection may have dropped; retrying.", "MVSep'ten beklenen yanıt alınamadı. Bağlantı kesilmiş olabilir; tekrar denenecek."),
        ["ApiProtocol"] = ("No valid response from MVSep. Please try again.", "MVSep'ten beklenen yanıt alınamadı. Lütfen tekrar deneyin."),
        ["ApiBadRequestNoMessage"] = ("MVSep rejected the request (HTTP 400). The file format, size or model parameters may be invalid.", "MVSep isteği reddetti (HTTP 400). Dosya biçimi, boyutu veya model parametreleri geçersiz olabilir."),
        ["ApiBadRequest"] = ("MVSep rejected the request (HTTP 400): {0}", "MVSep isteği reddetti (HTTP 400): {0}"),
        ["ApiNotFound"] = ("The requested record was not found on MVSep (HTTP 404).", "MVSep'te istenen kayıt bulunamadı (HTTP 404)."),
        ["ApiTooLarge"] = ("The file is larger than MVSep's size limit (HTTP 413). Try a smaller file.", "Dosya MVSep'in boyut sınırından büyük (HTTP 413). Daha küçük bir dosya deneyin."),
        ["ApiRateLimited"] = ("MVSep rate limit reached (HTTP 429). Retrying shortly.", "MVSep istek sınırına ulaşıldı (HTTP 429). Kısa bir süre sonra tekrar denenecek."),
        ["ApiHttpFailed"] = ("MVSep request failed (HTTP {0}){1}", "MVSep isteği başarısız oldu (HTTP {0}){1}"),

        // ---------------------------------------------------------------
        // Çekirdek: API istemcisi
        // ---------------------------------------------------------------
        ["ApiUserFailed"] = ("Could not get user info: {0}", "Kullanıcı bilgisi alınamadı: {0}"),
        ["ApiUserNoData"] = ("The user response has no data field.", "Kullanıcı yanıtında data alanı yok."),
        ["ApiAlgorithmsNotArray"] = ("The algorithms response is not an array.", "algorithms yanıtı bir dizi değil."),
        ["ApiUnexpected"] = ("Unexpected error: {0}", "Beklenmeyen hata: {0}"),
        ["ApiFileNotFound"] = ("File not found: {0}", "Dosya bulunamadı: {0}"),
        ["ApiCreateFallback"] = ("Could not create the job.", "İş oluşturulamadı."),
        ["ApiCreateFailed"] = ("Could not create the MVSep job: {0}", "MVSep işi oluşturulamadı: {0}"),
        ["ApiCreateNoHash"] = ("The job response has no data.hash field.", "İş yanıtında data.hash alanı yok."),
        ["ApiStatusLog"] = ("… MVSep status: {0}{1}", "… MVSep durumu: {0}{1}"),
        ["ApiStatusWaitingDetail"] = (" (queued, {0} jobs ahead)", " (sırada, önde {0} iş)"),
        ["ApiStatusChunksDetail"] = (" (chunk {0}/{1})", " (parça {0}/{1})"),
        ["ApiDownloadEmptyLink"] = ("The download link is empty.", "İndirme bağlantısı boş."),
        ["ApiDownloadBadLink"] = ("Invalid download link: {0}", "İndirme bağlantısı geçersiz: {0}"),
        ["ApiDownloadEmptyFile"] = ("The downloaded file is empty.", "İndirilen dosya boş."),
        ["ApiCancelFailedLog"] = ("⚠ Could not cancel the job on the server: {0}", "⚠ Sunucudaki iş iptal edilemedi: {0}"),
        ["ApiRetryLog"] = ("⚠ {0} Retrying in {1} s...", "⚠ {0} {1} sn sonra tekrar denenecek..."),
        ["ApiAttemptLog"] = ("{0} {1} (attempt {2}/{3}){4}", "{0} {1} (deneme {2}/{3}){4}"),
        ["ApiLogFile"] = ("file=\"{0}\" | {1}", "dosya=\"{0}\" | {1}"),
        ["ApiCancelled"] = ("Operation cancelled.", "İşlem iptal edildi."),
        ["ApiConnectionLost"] = ("Connection lost ({0}). Check your internet connection.", "Bağlantı kesildi ({0}). İnternet bağlantınızı kontrol edin."),
        ["ApiFileAccess"] = ("Could not access the file: {0}", "Dosyaya erişilemedi: {0}"),
        ["ApiJobNotFound"] = ("MVSep job not found. It may have expired or been deleted.", "MVSep işi bulunamadı. Süresi dolmuş veya silinmiş olabilir."),
        ["ApiStatusFailed"] = ("Status response failed: {0}", "Durum yanıtı başarısız: {0}"),
        ["ApiNotJson"] = ("The response is not JSON: {0}", "Yanıt JSON değil: {0}"),
        ["ApiRequestIncomplete"] = ("The MVSep request could not be completed.", "MVSep isteği tamamlanamadı."),

        // ---------------------------------------------------------------
        // Çekirdek: işlem hattı
        // ---------------------------------------------------------------
        ["RunnerSavedProgressResumable"] = ("Saved progress: {0}/3 steps done, the unfinished job can be resumed.", "Kayıtlı ilerleme var: {0}/3 adım tamamlandı, yarım kalan iş sürdürülebilir."),
        ["RunnerSavedProgress"] = ("Saved progress: {0}/3 steps done.", "Kayıtlı ilerleme var: {0}/3 adım tamamlandı."),
        ["RunnerNoKey"] = ("No MVSep API key entered. Add your key in 'Settings'.", "MVSep API anahtarı girilmemiş. 'Ayarlar' düğmesinden anahtarınızı ekleyin."),
        ["RunnerMissingInput"] = ("File not found: {0}", "Dosya bulunamadı: {0}"),
        ["RunnerUnsupported"] = ("Unsupported file format: {0}. Supported: {1}", "Desteklenmeyen dosya biçimi: {0}. Desteklenenler: {1}"),
        ["RunnerEmptyFile"] = ("The file is empty (0 bytes).", "Dosya boş (0 bayt)."),
        ["RunnerInputAccess"] = ("Could not access the source file: {0}", "Kaynak dosyaya erişilemedi: {0}"),
        ["RunnerWorkFolder"] = ("Could not create the work or output folder: {0}", "Çalışma veya çıktı klasörü oluşturulamadı: {0}"),
        ["RunnerProcessing"] = ("▶ Processing {0} | server: {1} | timeout: {2} s", "▶ {0} işleniyor | sunucu: {1} | zaman aşımı: {2} sn"),
        ["RunnerStepAlreadyDone"] = ("• {0} was already completed; using the saved output.", "• {0} adımı önceden tamamlanmış; kayıtlı çıktı kullanılacak."),
        ["RunnerStoppedStage"] = ("Stopped at {0}: {1}", "{0} adımında durdu: {1}"),
        ["RunnerStepDone"] = ("done (saved output)", "tamamlandı (kayıtlı çıktı)"),
        ["RunnerSavedOutputMissing"] = ("⚠ The saved output of {0} was not found; the step will run again.", "⚠ {0} adımının kayıtlı çıktısı bulunamadı; adım yeniden çalıştırılacak."),
        ["RunnerPrevOutputMissing"] = ("Stopped at {0}: the output of the previous step was not found ({1}).", "{0} adımında durdu: önceki adımın çıktısı bulunamadı ({1})."),
        ["RunnerResumeFound"] = ("{0}: saved job found ({1}). Checking status...", "{0}: kayıtlı iş bulundu ({1}). Durum sorgulanıyor..."),
        ["RunnerResumeChecking"] = ("checking the previous job…", "önceki işin durumu sorgulanıyor…"),
        ["RunnerResumeJobGone"] = ("⚠ The saved job was not found on MVSep (expired or deleted). A new job will be created.", "⚠ Kayıtlı iş MVSep'te bulunamadı (süresi dolmuş veya silinmiş). Yeni iş oluşturulacak."),
        ["RunnerPrevJobFailed"] = ("⚠ The previous job failed: {0}. A new job will be created.", "⚠ Önceki iş başarısız oldu: {0}. Yeni iş oluşturulacak."),
        ["RunnerUnexpectedStatus"] = ("Unexpected job status: {0}", "Beklenmeyen iş durumu: {0}"),
        ["RunnerCreatingJob"] = ("creating job…", "iş oluşturuluyor…"),
        ["RunnerJobCreated"] = ("✓ {0}: job created ({1})", "✓ {0}: iş oluşturuldu ({1})"),
        ["RunnerQueued"] = ("queued on MVSep…", "MVSep kuyruğuna alındı…"),
        ["RunnerJobFailed"] = ("The MVSep job failed at step {0}: {1}", "{0} adımında MVSep işi başarısız oldu: {1}"),
        ["RunnerStepCompleted"] = ("✓ {0} completed.", "✓ {0} tamamlandı."),
        ["RunnerCompleted"] = ("completed", "tamamlandı"),
        ["RunnerCancelling"] = ("cancelling…", "iptal ediliyor…"),
        ["RunnerCancelRequested"] = ("Cancellation requested...", "İptal isteniyor..."),
        ["RunnerCancelServerError"] = ("⚠ Error while cancelling on the server: {0}", "⚠ Sunucu iptali sırasında hata: {0}"),
        ["RunnerCancelServerOk"] = ("The job on the server was cancelled. Use 'Resume' to continue.", "Sunucudaki iş iptal edildi. 'Kaldığın yerden devam et' ile sürdürebilirsin."),
        ["RunnerCancelServerFailed"] = ("The job on the server could not be cancelled; it will continue with the saved job id.", "Sunucudaki iş iptal edilemedi; kayıtlı iş kimliğiyle devam edilecek."),
        ["RunnerUserCancelled"] = ("User cancelled.", "Kullanıcı iptal etti."),
        ["RunnerCancelled"] = ("■ Operation cancelled.", "■ İşlem iptal edildi."),
        ["RunnerStepsKept"] = ("   Completed steps are kept. Use 'Resume' to continue from this step.", "   Tamamlanan adımlar korundu. 'Kaldığın yerden devam et' ile bu adımdan sürdürebilirsin."),
        ["RunnerStepUnexpected"] = ("Unexpected error at step {0}: {1}", "{0} adımında beklenmeyen hata: {1}"),
        ["RunnerCleanMissing"] = ("Clean Vocals output not found.", "Clean Vocals çıktısı bulunamadı."),
        ["RunnerVocalSaved"] = ("✓ Vocal saved: {0}", "✓ Vocal kaydedildi: {0}"),
        ["RunnerInstrumentalSaved"] = ("✓ Instrumental saved: {0}", "✓ Instrumental kaydedildi: {0}"),
        ["RunnerOutputsSaved"] = ("Vocal and Instrumental saved", "Vocal ve Instrumental kaydedildi"),
        ["RunnerVocalWriteFailed"] = ("Clean Vocals finished, but the Vocal file could not be written to the output folder: {0}", "Clean Vocals tamamlandı ancak Vocal dosyası çıktı klasörüne yazılamadı: {0}"),
        ["RunnerOutputsKept"] = ("   Saved outputs are kept. Fix the problem and try again with 'Resume'.", "   Kayıtlı çıktılar korundu. Sorunu giderip 'Kaldığın yerden devam et' ile tekrar deneyebilirsin."),
        ["RunnerDownloadsWillBe"] = ("Outputs to download: {0}, {1}", "İndirilecek çıktılar: {0}, {1}"),
        ["RunnerDownloadWillBe"] = ("Output to download: {0}", "İndirilecek çıktı: {0}"),
        ["RunnerDownloadsNotSaved"] = ("Downloaded outputs could not be saved: {0}", "İndirilen çıktılar kaydedilemedi: {0}"),
        ["RunnerDownloadNotSaved"] = ("Downloaded output could not be saved: {0}", "İndirilen çıktı kaydedilemedi: {0}"),
        ["RunnerIntermediateOutputs"] = ("   Intermediate outputs: {0} | {1}", "   Ara çıktılar: {0} | {1}"),
        ["RunnerIntermediateOutput"] = ("   Intermediate output: {0}", "   Ara çıktı: {0}"),
        ["RunnerDownloading"] = ("downloading output ({0}%)", "çıktı indiriliyor (%{0})"),
        ["RunnerInvalidWav"] = ("MVSep returned a different or corrupt file instead of WAV ({0}). The job was saved; use 'Resume' to try downloading again.", "MVSep WAV yerine farklı veya bozuk bir dosya döndürdü ({0}). İş kaydedildi; 'Kaldığın yerden devam et' ile yeniden indirmeyi deneyebilirsin."),
        ["RunnerInstrumentalMissing"] = ("Demucs4 HT instrumental output not found.", "Demucs4 HT instrumental çıktısı bulunamadı."),
        ["RunnerInstrumentalAlready"] = ("• Instrumental is already in the output folder: {0}", "• Instrumental zaten çıktı klasöründe: {0}"),
        ["RunnerOutputWriteFailed"] = ("Could not write to the output folder ({0}): {1}", "Çıktı klasörüne yazılamadı ({0}): {1}"),
        ["RunnerStatusWaitingOrder"] = ("queued · {0} jobs ahead", "sırada · önde {0} iş var"),
        ["RunnerStatusWaiting"] = ("queued on MVSep", "MVSep kuyruğunda sırada"),
        ["RunnerStatusDistributingChunks"] = ("splitting and processing chunks ({0}/{1})", "parçalara ayrılıp işleniyor ({0}/{1})"),
        ["RunnerStatusDistributing"] = ("splitting and processing chunks", "parçalara ayrılıp işleniyor"),
        ["RunnerStatusProcessing"] = ("processing on MVSep", "MVSep'te işleniyor"),
        ["RunnerStatusMerging"] = ("merging chunks", "parçalar birleştiriliyor"),
        ["RunnerStatusDone"] = ("done, preparing outputs", "tamamlandı, çıktılar hazırlanıyor"),
        ["RunnerStatusFailed"] = ("MVSep job failed", "MVSep işi başarısız oldu"),
        ["RunnerStatusOther"] = ("MVSep status: {0}", "MVSep durumu: {0}"),
        ["RunnerUnknownError"] = ("unknown error", "bilinmeyen hata"),
        ["RunnerCheckpointFound"] = ("• Saved progress found: {0}/3 steps done{1}.", "• Kayıtlı ilerleme bulundu: {0}/3 adım tamamlandı{1}."),
        ["RunnerCheckpointActive"] = (", step {0} is unfinished", ", {0} adımı yarım"),
        ["RunnerSourceChanged"] = ("• The source file changed or the checkpoint belongs to another file; previous intermediate outputs are reset.", "• Kaynak dosya değişmiş veya kayıt başka dosyaya ait; önceki ara çıktılar sıfırlanıyor."),
        ["RunnerCheckpointCorrupt"] = ("⚠ Could not read the checkpoint file ({0}); intermediate outputs are reset.", "⚠ Kayıt dosyası okunamadı ({0}); ara çıktılar sıfırlanıyor."),

        // ---------------------------------------------------------------
        // Çekirdek: stem seçimi ve ayarlar
        // ---------------------------------------------------------------
        ["StemNoFiles"] = ("MVSep returned no output files.", "MVSep hiç çıktı dosyası döndürmedi."),
        ["StemNoVocal"] = ("Could not select a vocal output. Files returned by MVSep: {0}", "Vokal çıktısı seçilemedi. MVSep'in döndürdüğü dosyalar: {0}"),
        ["StemNoInstrumental"] = ("Instrumental output not found. Files returned by MVSep: {0}", "Instrumental çıktısı bulunamadı. MVSep'in döndürdüğü dosyalar: {0}"),
        ["SettingsCorrupt"] = ("⚠ Could not read the settings file ({0}). Default settings will be used.", "⚠ Ayar dosyası okunamadı ({0}). Varsayılan ayarlar kullanılacak."),
        ["SettingsSaveFailed"] = ("⚠ Could not save settings: {0}", "⚠ Ayarlar kaydedilemedi: {0}"),
        ["SettingsMigrated"] = ("✓ Old settings were moved to the new Stemline folder; the API key is kept.", "✓ Eski ayarlar yeni Stemline klasörüne taşındı; API anahtarı korundu."),

        // ---------------------------------------------------------------
        // Arayüz (XAML) metinleri
        // ---------------------------------------------------------------
        ["Minimize"] = ("Minimize", "Küçült"),
        ["Maximize"] = ("Maximize", "Ekranı büyüt"),
        ["Close"] = ("Close", "Kapat"),
        ["SecretChipTip"] = ("The key is read from the MVSEP_API_KEY environment variable; it is never written to the settings file.", "Anahtar MVSEP_API_KEY ortam değişkeninden okunuyor; ayarlar dosyasına yazılmaz."),
        ["ServerLabel"] = ("Server", "Sunucu"),
        ["ServerTip"] = ("MVSep's regional API server. Global routes to the nearest server for your address.", "MVSep'in bölgesel API sunucusu. Global, adresinize göre en yakın sunucuya yönlendirir."),
        ["SettingsButton"] = ("Settings", "Ayarlar"),
        ["SettingsTip"] = ("API key, server, timeout, output folder, language and connection test", "API anahtarı, sunucu, zaman aşımı, çıktı klasörü, dil ve bağlantı testi"),
        ["PipelineSection"] = ("WORKFLOW", "İŞ ZİNCİRİ"),
        ["PipelineCaption"] = ("Selected song's flow", "Seçili şarkının akışı"),
        ["LegendRunning"] = ("running", "çalışıyor"),
        ["LegendDone"] = ("done", "bitti"),
        ["LegendError"] = ("error", "hata"),
        ["SongsTitle"] = ("Songs", "Şarkılar"),
        ["AddSongs"] = ("Add songs", "Şarkı ekle"),
        ["AddSongsTip"] = ("Pick one or more audio files from your computer", "Bilgisayarından bir veya birden çok ses dosyası seç"),
        ["MoreActionsTip"] = ("More actions", "Diğer işlemler"),
        ["MenuPastePath"] = ("Paste file path", "Dosya yolu yapıştır"),
        ["MenuChangeOutput"] = ("Change output folder…", "Çıktı klasörünü değiştir…"),
        ["MenuOpenOutput"] = ("Open output folder", "Çıktı klasörünü aç"),
        ["MenuClearList"] = ("Clear list", "Listeyi temizle"),
        ["RemoveSongTip"] = ("Remove from list", "Listeden çıkar"),
        ["EmptyTitle"] = ("No songs yet", "Henüz şarkı yok"),
        ["EmptyHint"] = ("Drag files here or pick them with 'Add songs'.", "Dosyaları buraya sürükle veya 'Şarkı ekle' ile seç."),
        ["DropHere"] = ("Drop files here", "Dosyaları buraya bırak"),
        ["DropSub"] = ("You can add several songs at once", "Birden çok şarkıyı aynı anda ekleyebilirsin"),
        ["OutputLabel"] = ("OUTPUT", "ÇIKTI"),
        ["LogTitle"] = ("Log", "Log"),
        ["LogSub"] = ("raw output", "ham çıktı"),
        ["Copy"] = ("Copy", "Kopyala"),
        ["CopyLogTip"] = ("Copy the log to the clipboard", "Logu panoya kopyala"),
        ["Clear"] = ("Clear", "Temizle"),
        ["ClearLogTip"] = ("Clear the log", "Logu temizle"),
        ["SettingsTitle"] = ("Connection and API settings", "Bağlantı ve API ayarları"),
        ["SettingsSubtitle"] = ("Key, server, timeout, output folder and language", "Anahtar, sunucu, zaman aşımı, çıktı klasörü ve dil"),
        ["ApiKeyLabel"] = ("MVSep API key", "MVSep API anahtarı"),
        ["GetApiKey"] = ("Get API key", "API anahtarı al"),
        ["GetApiKeyTip"] = ("Opens the API page on mvsep.com in your browser", "mvsep.com üzerindeki API sayfasını tarayıcıda açar"),
        ["Show"] = ("Show", "Göster"),
        ["ShowTip"] = ("Reveal the key", "Anahtarı görünür yap"),
        ["TimeoutLabel"] = ("Timeout (s)", "Zaman aşımı (sn)"),
        ["TimeoutHint"] = ("Each request times out if it gets no response within this time. On connection errors it waits 2, 4 and 8 seconds and retries 4 times in total.", "Her istek bu süre içinde yanıt vermezse zaman aşımına uğrar. Bağlantı hatasında 2, 4 ve 8 saniye beklenip toplam 4 kez denenir."),
        ["OutputFolderLabel"] = ("Output folder", "Çıktı klasörü"),
        ["OutputFolderWatermark"] = ("Folder where WAV files will be saved", "WAV dosyalarının kaydedileceği klasör"),
        ["Browse"] = ("Browse", "Gözat"),
        ["LanguageLabel"] = ("Language", "Dil"),
        ["LanguageHint"] = ("The app opens in English by default. The change applies immediately.", "Uygulama varsayılan olarak İngilizce açılır. Değişiklik hemen uygulanır."),
        ["LanguageEnglish"] = ("English", "English"),
        ["LanguageTurkish"] = ("Türkçe", "Türkçe"),
        ["TestTitle"] = ("Connection test", "Bağlantı testi"),
        ["TestSubtitle"] = ("all servers + API key", "tüm sunucular + API anahtarı"),
        ["TestHint"] = ("Servers are tested in parallel; during the test the timeout is capped at 8 seconds.", "Sunucular paralel denenir; test sırasında zaman aşımı en fazla 8 saniyeye indirilir."),
        ["TestButton"] = ("Test connection", "Bağlantıyı test et"),
        ["TestingButton"] = ("Testing…", "Test ediliyor…"),
        ["CancelButtonDialog"] = ("Cancel", "Vazgeç"),
        ["SaveButton"] = ("Save", "Kaydet"),
        ["PathTitle"] = ("Paste file path", "Dosya yolu yapıştır"),
        ["PathSubtitle"] = ("One file path per line; quotes are removed.", "Her satıra bir dosya yolu yazabilirsin; tırnak işaretleri temizlenir."),
        ["PathWatermark"] = ("C:\\Music\\song.mp3", "C:\\Müzik\\şarkı.mp3"),
        ["PathHint"] = ("Supported formats: MP3, WAV, FLAC, OGG, WEBM, M4A, AAC, MP4. Files already in the list are not added again.", "Desteklenen biçimler: MP3, WAV, FLAC, OGG, WEBM, M4A, AAC, MP4. Zaten listede olan dosyalar tekrar eklenmez."),
        ["AddToList"] = ("Add to list", "Listeye ekle"),

        // ---------------------------------------------------------------
        // Kod arkası (pencere) metinleri
        // ---------------------------------------------------------------
        ["AudioFiles"] = ("Audio files", "Ses dosyaları"),
        ["LogPickerFailed"] = ("⚠ Could not open the file picker: {0}", "⚠ Dosya seçici açılamadı: {0}"),
        ["InfoPickerFailed"] = ("Could not open the file picker: {0}", "Dosya seçici açılamadı: {0}"),
        ["ChooseOutputFolder"] = ("Choose output folder", "Çıktı klasörünü seç"),
        ["LogFolderPickerFailed"] = ("⚠ Could not open the folder picker: {0}", "⚠ Klasör seçici açılamadı: {0}"),
        ["LogOutputOpened"] = ("Output folder opened: {0}", "Çıktı klasörü açıldı: {0}"),
        ["LogOutputOpenFailed"] = ("⚠ Could not open the output folder: {0}", "⚠ Çıktı klasörü açılamadı: {0}"),
        ["InfoOutputOpenFailed"] = ("Could not open the output folder: {0}", "Çıktı klasörü açılamadı: {0}"),
        ["LogBrowserFailed"] = ("⚠ Could not open the browser: {0}", "⚠ Tarayıcı açılamadı: {0}"),
        ["InfoBrowserFailed"] = ("Could not open the browser. Address: https://mvsep.com/en/user-api", "Tarayıcı açılamadı. Adres: https://mvsep.com/en/user-api"),
        ["ClipboardUnavailable"] = ("Clipboard is not available.", "Pano kullanılamıyor."),
        ["LogCopyFailed"] = ("Could not copy the log to the clipboard: {0}", "Log panoya kopyalanamadı: {0}"),
    };
}
