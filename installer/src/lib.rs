//! Stemline installer core: arguments, translations, payload extraction and shortcuts.
//! © 2027-2028 QuityRolled

use std::ffi::OsString;
use std::fs;
use std::io::{Cursor, Read, Write};
use std::path::{Component, Path, PathBuf};
use std::process::Command;

pub const VERSION: &str = env!("CARGO_PKG_VERSION");
pub const COPYRIGHT: &str = "© 2027-2028 QuityRolled";
pub const FOOTER_MAGIC: &[u8; 8] = b"SLSETUP1";
pub const APP_NAME: &str = "Stemline";
pub const UNINSTALL_KEY: &str = r"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Stemline";

pub const ACCENT_BLUE: [u8; 3] = [0x3F, 0xA9, 0xFF];
pub const ACCENT_GREEN: [u8; 3] = [0x3E, 0xE0, 0x8F];

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Lang {
    En,
    Tr,
}

impl Lang {
    pub fn from_locale(locale: &str) -> Self {
        let lower = locale.trim().to_ascii_lowercase();
        if lower.starts_with("tr") {
            Self::Tr
        } else {
            Self::En
        }
    }

    pub fn detect() -> Self {
        for key in ["LC_ALL", "LC_MESSAGES", "LANG"] {
            if let Ok(value) = std::env::var(key) {
                if !value.trim().is_empty() {
                    return Self::from_locale(&value);
                }
            }
        }
        #[cfg(windows)]
        {
            if let Ok(output) = Command::new("powershell")
                .args(["-NoProfile", "-NonInteractive", "-Command", "(Get-UICulture).TwoLetterISOLanguageName"])
                .output()
            {
                let text = String::from_utf8_lossy(&output.stdout);
                return Self::from_locale(text.trim());
            }
        }
        Self::En
    }

    pub fn code(self) -> &'static str {
        match self {
            Self::En => "en",
            Self::Tr => "tr",
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum PlatformKind {
    Windows,
    Linux,
}

impl PlatformKind {
    pub fn current() -> Self {
        if cfg!(windows) {
            Self::Windows
        } else {
            Self::Linux
        }
    }

    pub fn default_dir(self) -> Result<PathBuf, String> {
        match self {
            Self::Windows => std::env::var_os("LOCALAPPDATA")
                .filter(|v| !v.is_empty())
                .map(PathBuf::from)
                .map(|root| root.join(APP_NAME))
                .ok_or_else(|| "LOCALAPPDATA is not set.".to_string()),
            Self::Linux => home_dir()
                .map(|home| home.join(".local").join("share").join(APP_NAME))
                .ok_or_else(|| "HOME is not set.".to_string()),
        }
    }

    pub fn app_binary(self) -> &'static str {
        match self {
            Self::Windows => "Stemline.exe",
            Self::Linux => "Stemline",
        }
    }
}

pub fn home_dir() -> Option<PathBuf> {
    std::env::var_os("HOME")
        .filter(|v| !v.is_empty())
        .map(PathBuf::from)
}

#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct SetupArgs {
    pub silent: bool,
    pub dir: Option<PathBuf>,
    pub uninstall: bool,
    pub purge: bool,
    pub no_shortcuts: bool,
    pub no_launch: bool,
    pub lang: Option<Lang>,
}

pub fn parse_args<I: IntoIterator<Item = OsString>>(args: I) -> SetupArgs {
    let mut parsed = SetupArgs::default();
    let mut iter = args.into_iter().peekable();
    while let Some(arg) = iter.next() {
        let text = arg.to_string_lossy().to_string();
        let lower = text.to_ascii_lowercase();
        if lower == "/s" || text == "--silent" || text == "-s" {
            parsed.silent = true;
        } else if lower == "--uninstall" || lower == "/uninstall" {
            parsed.uninstall = true;
        } else if lower == "--purge" || lower == "/purge" {
            parsed.purge = true;
        } else if lower == "--no-shortcuts" {
            parsed.no_shortcuts = true;
        } else if lower == "--no-launch" {
            parsed.no_launch = true;
        } else if let Some(path) = text
            .strip_prefix("/D=")
            .or_else(|| text.strip_prefix("/d="))
            .or_else(|| text.strip_prefix("--dir="))
        {
            if !path.is_empty() {
                parsed.dir = Some(PathBuf::from(path));
            }
        } else if lower == "--dir" {
            if let Some(next) = iter.next() {
                parsed.dir = Some(PathBuf::from(next));
            }
        } else if let Some(lang) = text.strip_prefix("--lang=") {
            parsed.lang = Some(Lang::from_locale(lang));
        } else if lower == "--lang" {
            if let Some(next) = iter.next() {
                parsed.lang = Some(Lang::from_locale(&next.to_string_lossy()));
            }
        }
    }
    parsed
}

pub fn t(lang: Lang, key: &str) -> &'static str {
    let en = match key {
        "window.title" => "Stemline Setup",
        "lang.en" => "English",
        "lang.tr" => "Türkçe",
        "welcome.tag" => "Installer",
        "welcome.heading" => "Install Stemline",
        "welcome.sub" => "Custom vocal separation with the MVSep API. This installs Stemline for the current user only.",
        "folder.label" => "Install folder",
        "folder.hint" => "Stemline will be installed in this folder.",
        "shortcut.label" => "Create shortcuts",
        "shortcut.hint" => "Adds a desktop shortcut and a Start menu entry.",
        "shortcut.hint.linux" => "Adds an application menu entry and a desktop launcher.",
        "launch.label" => "Launch Stemline after install",
        "launch.hint" => "Open the app when setup finishes.",
        "install" => "Install",
        "cancel" => "Cancel",
        "close" => "Close",
        "installing" => "Installing Stemline…",
        "installing.preparing" => "Preparing files…",
        "done.heading" => "Stemline is installed",
        "done.sub" => "You can start Stemline from the shortcut or from the install folder.",
        "done.launched" => "Stemline was started.",
        "done.finish" => "Finish",
        "error.heading" => "Installation failed",
        "error.retry" => "Back",
        "error.folder" => "Choose a valid install folder.",
        "error.copy" => "Could not copy files:",
        "error.payload" => "The installer package is missing or damaged.",
        "error.shortcut" => "Could not create shortcuts:",
        "error.launch" => "Stemline was installed, but it could not be started:",
        "uninstall.heading" => "Uninstall Stemline",
        "uninstall.sub" => "Removes the Stemline app files. Your settings and presets are kept.",
        "uninstall.button" => "Uninstall",
        "uninstall.done" => "Stemline was removed. Settings and presets were not touched.",
        "uninstall.purge" => "Also remove settings, presets and cached app data",
        "footer.copyright" => COPYRIGHT,
        _ => "",
    };
    if lang == Lang::En {
        return en;
    }
    match key {
        "window.title" => "Stemline Kurulum",
        "lang.en" => "English",
        "lang.tr" => "Türkçe",
        "welcome.tag" => "Kurulum",
        "welcome.heading" => "Stemline'ı kur",
        "welcome.sub" => "MVSep API ile özel vokal ayrımı. Stemline yalnızca bu kullanıcı için kurulur.",
        "folder.label" => "Kurulum klasörü",
        "folder.hint" => "Stemline bu klasöre kurulur.",
        "shortcut.label" => "Kısayol oluştur",
        "shortcut.hint" => "Masaüstüne kısayol ve Başlat menüsüne giriş ekler.",
        "shortcut.hint.linux" => "Uygulama menüsüne giriş ve masaüstü başlatıcısı ekler.",
        "launch.label" => "Kurulumdan sonra Stemline'ı başlat",
        "launch.hint" => "Kurulum bitince uygulamayı açar.",
        "install" => "Kur",
        "cancel" => "İptal",
        "close" => "Kapat",
        "installing" => "Stemline kuruluyor…",
        "installing.preparing" => "Dosyalar hazırlanıyor…",
        "done.heading" => "Stemline kuruldu",
        "done.sub" => "Stemline'ı kısayoldan veya kurulum klasöründen başlatabilirsiniz.",
        "done.launched" => "Stemline başlatıldı.",
        "done.finish" => "Bitir",
        "error.heading" => "Kurulum başarısız",
        "error.retry" => "Geri dön",
        "error.folder" => "Geçerli bir kurulum klasörü seçin.",
        "error.copy" => "Dosyalar kopyalanamadı:",
        "error.payload" => "Kurulum paketi eksik veya bozuk.",
        "error.shortcut" => "Kısayollar oluşturulamadı:",
        "error.launch" => "Stemline kuruldu ama başlatılamadı:",
        "uninstall.heading" => "Stemline'ı kaldır",
        "uninstall.sub" => "Stemline uygulama dosyalarını siler. Ayarlarınız ve presetleriniz korunur.",
        "uninstall.button" => "Kaldır",
        "uninstall.done" => "Stemline kaldırıldı. Ayarlara ve presetlere dokunulmadı.",
        "uninstall.purge" => "Ayarları, presetleri ve önbelleği de sil",
        "footer.copyright" => COPYRIGHT,
        _ => "",
    }
}

pub fn format_size(bytes: u64, lang: Lang) -> String {
    let mb = bytes as f64 / 1_000_000.0;
    match lang {
        Lang::Tr => format!("{mb:.1} MB").replace('.', ","),
        Lang::En => format!("{mb:.1} MB"),
    }
}

/// Reads the ZIP payload appended to the setup exe with the `SLSETUP1` + u64 length footer.
pub fn payload_from_bytes(exe: &[u8]) -> Result<Vec<u8>, String> {
    if exe.len() < 16 || &exe[exe.len() - 16..exe.len() - 8] != FOOTER_MAGIC {
        return Err("payload footer not found".into());
    }
    let mut len_bytes = [0u8; 8];
    len_bytes.copy_from_slice(&exe[exe.len() - 8..]);
    let len = u64::from_le_bytes(len_bytes) as usize;
    if len == 0 || len > exe.len() - 16 {
        return Err("payload length is invalid".into());
    }
    let start = exe.len() - 16 - len;
    Ok(exe[start..start + len].to_vec())
}

/// Rejects absolute paths and parent traversal when extracting archive entries.
pub fn safe_entry_path(root: &Path, entry: &Path) -> Option<PathBuf> {
    let mut out = root.to_path_buf();
    for component in entry.components() {
        match component {
            Component::Normal(part) => out.push(part),
            Component::CurDir => {}
            _ => return None,
        }
    }
    (out != root).then_some(out)
}

pub fn payload_uncompressed_size(payload: &[u8]) -> u64 {
    zip::ZipArchive::new(Cursor::new(payload))
        .map(|mut archive| (0..archive.len()).filter_map(|i| archive.by_index(i).ok().map(|f| f.size())).sum())
        .unwrap_or(0)
}

/// Extracts a ZIP payload into `dest`, skipping unsafe paths.
pub fn extract_zip(
    payload: &[u8],
    dest: &Path,
    progress: &mut dyn FnMut(u32, &str),
) -> Result<(), String> {
    let mut archive = zip::ZipArchive::new(Cursor::new(payload)).map_err(|e| e.to_string())?;
    let total = archive.len().max(1);
    fs::create_dir_all(dest).map_err(|e| e.to_string())?;
    for i in 0..archive.len() {
        let mut entry = archive.by_index(i).map_err(|e| e.to_string())?;
        let Some(name) = entry.enclosed_name().map(|p| p.to_path_buf()) else {
            continue;
        };
        let Some(target) = safe_entry_path(dest, &name) else {
            continue;
        };
        let display = name.to_string_lossy().to_string();
        if entry.is_dir() {
            fs::create_dir_all(&target).map_err(|e| e.to_string())?;
        } else {
            if let Some(parent) = target.parent() {
                fs::create_dir_all(parent).map_err(|e| e.to_string())?;
            }
            let mut data = Vec::new();
            entry.read_to_end(&mut data).map_err(|e| e.to_string())?;
            fs::write(&target, data).map_err(|e| e.to_string())?;
        }
        progress(((i + 1) as f64 / total as f64 * 100.0) as u32, &display);
    }
    Ok(())
}

/// Builds a test ZIP payload with two files at the root.
pub fn build_zip(entries: &[(&str, &[u8])]) -> Result<Vec<u8>, String> {
    let mut cursor = Cursor::new(Vec::new());
    {
        let mut writer = zip::ZipWriter::new(&mut cursor);
        let options = zip::write::SimpleFileOptions::default();
        for (name, data) in entries {
            writer.start_file(*name, options).map_err(|e| e.to_string())?;
            writer.write_all(data).map_err(|e| e.to_string())?;
        }
        writer.finish().map_err(|e| e.to_string())?;
    }
    Ok(cursor.into_inner())
}

#[derive(Clone, Debug)]
pub struct InstallOptions {
    pub dir: PathBuf,
    pub shortcuts: bool,
    pub launch: bool,
    pub lang: Lang,
}

pub type ProgressFn<'a> = &'a mut dyn FnMut(u32, &str);

pub fn install_from_payload(
    payload: &[u8],
    opts: &InstallOptions,
    platform: PlatformKind,
    progress: ProgressFn<'_>,
) -> Result<(), String> {
    if opts.dir.as_os_str().is_empty() {
        return Err(t(opts.lang, "error.folder").to_string());
    }
    extract_zip(payload, &opts.dir, progress)?;
    let exe = opts.dir.join(platform.app_binary());
    if !exe.is_file() {
        return Err(t(opts.lang, "error.payload").to_string());
    }
    if platform == PlatformKind::Windows {
        // Uninstall entry: lets Windows list Stemline in Apps & features.
        let _ = Command::new("reg")
            .args([
                "add",
                UNINSTALL_KEY,
                "/ve",
                "/t",
                "REG_SZ",
                "/d",
                APP_NAME,
                "/f",
            ])
            .output();
        let _ = Command::new("reg")
            .args([
                "add",
                UNINSTALL_KEY,
                "/v",
                "DisplayVersion",
                "/t",
                "REG_SZ",
                "/d",
                VERSION,
                "/f",
            ])
            .output();
        let _ = Command::new("reg")
            .args([
                "add",
                UNINSTALL_KEY,
                "/v",
                "InstallLocation",
                "/t",
                "REG_SZ",
                "/d",
                &opts.dir.to_string_lossy(),
                "/f",
            ])
            .output();
    }
    if opts.shortcuts {
        create_shortcuts(&opts.dir, platform)?;
    }
    Ok(())
}

pub fn install_linux_from(
    source_dir: &Path,
    opts: &InstallOptions,
    progress: ProgressFn<'_>,
) -> Result<(), String> {
    if opts.dir.as_os_str().is_empty() {
        return Err(t(opts.lang, "error.folder").to_string());
    }
    let source_bin = source_dir.join("Stemline");
    if !source_bin.is_file() {
        return Err(t(opts.lang, "error.payload").to_string());
    }
    fs::create_dir_all(&opts.dir).map_err(|e| format!("{}{e}", t(opts.lang, "error.copy")))?;
    let files = ["Stemline", "LICENSE", "README.md", "se-256.png"];
    for (i, name) in files.iter().enumerate() {
        let src = source_dir.join(name);
        if src.is_file() {
            let dst = opts.dir.join(name);
            fs::copy(&src, &dst).map_err(|e| format!("{}{e}", t(opts.lang, "error.copy")))?;
            #[cfg(unix)]
            if *name == "Stemline" || *name == "stemline-setup" {
                use std::os::unix::fs::PermissionsExt;
                let _ = fs::set_permissions(&dst, fs::Permissions::from_mode(0o755));
            }
            progress(((i + 1) as f64 / files.len() as f64 * 100.0) as u32, name);
        }
    }
    if opts.shortcuts {
        create_shortcuts(&opts.dir, PlatformKind::Linux)?;
    }
    Ok(())
}

pub fn create_shortcuts(dir: &Path, platform: PlatformKind) -> Result<(), String> {
    match platform {
        PlatformKind::Windows => {
            let exe = dir.join("Stemline.exe");
            let script = format!(
                "$ws = New-Object -ComObject WScript.Shell\r\n\
                 $target = '{}'\r\n\
                 $desktop = [Environment]::GetFolderPath('Desktop')\r\n\
                 $start = [Environment]::GetFolderPath('Programs')\r\n\
                 foreach ($folder in @($desktop, $start)) {{\r\n\
                   if ($folder) {{\r\n\
                     $link = $ws.CreateShortcut((Join-Path $folder 'Stemline.lnk'))\r\n\
                     $link.TargetPath = $target\r\n\
                     $link.WorkingDirectory = '{}'\r\n\
                     $link.IconLocation = $target + ',0'\r\n\
                     $link.Save()\r\n\
                   }}\r\n\
                 }}\r\n",
                exe.display().to_string().replace('\'', "''"),
                dir.display().to_string().replace('\'', "''")
            );
            let tmp = std::env::temp_dir().join(format!("stemline-shortcut-{}.ps1", std::process::id()));
            fs::write(&tmp, script).map_err(|e| e.to_string())?;
            let output = Command::new("powershell")
                .args(["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File"])
                .arg(&tmp)
                .output()
                .map_err(|e| e.to_string())?;
            let _ = fs::remove_file(&tmp);
            if !output.status.success() {
                return Err(String::from_utf8_lossy(&output.stderr).trim().to_string());
            }
            Ok(())
        }
        PlatformKind::Linux => {
            let home = home_dir().ok_or_else(|| "HOME is not set.".to_string())?;
            let apps = home.join(".local").join("share").join("applications");
            fs::create_dir_all(&apps).map_err(|e| e.to_string())?;
            let icon = dir.join("se-256.png");
            let exe = dir.join("Stemline");
            let desktop_entry = format!(
                "[Desktop Entry]\nType=Application\nName=Stemline\nComment=Preset-based vocal separation with the MVSep API\nExec=\"{}\" %f\nIcon={}\nTerminal=false\nCategories=AudioVideo;Audio;Music;\n",
                exe.display(),
                icon.display()
            );
            fs::write(apps.join("stemline.desktop"), desktop_entry).map_err(|e| e.to_string())?;
            let desktop_dir = home.join("Desktop");
            if desktop_dir.is_dir() {
                let _ = fs::write(desktop_dir.join("Stemline.desktop"), {
                    let entry = fs::read_to_string(apps.join("stemline.desktop")).unwrap_or_default();
                    entry
                });
                #[cfg(unix)]
                {
                    use std::os::unix::fs::PermissionsExt;
                    let _ = fs::set_permissions(
                        desktop_dir.join("Stemline.desktop"),
                        fs::Permissions::from_mode(0o755),
                    );
                }
            }
            Ok(())
        }
    }
}

pub fn launch_app(dir: &Path, platform: PlatformKind) -> Result<(), String> {
    let exe = dir.join(platform.app_binary());
    if !exe.is_file() {
        return Err(format!("{} not found", exe.display()));
    }
    let mut cmd = Command::new(&exe);
    if let Some(parent) = exe.parent() {
        cmd.current_dir(parent);
    }
    cmd.spawn().map_err(|e| e.to_string())?;
    Ok(())
}

/// Removes app files and shortcuts. User data is removed only with `purge`.
pub fn uninstall(dir: &Path, platform: PlatformKind, purge: bool) -> Result<(), String> {
    if dir.is_dir() {
        fs::remove_dir_all(dir).map_err(|e| e.to_string())?;
    }
    match platform {
        PlatformKind::Windows => {
            let script = format!(
                "$desktop = [Environment]::GetFolderPath('Desktop')\r\n\
                 $start = [Environment]::GetFolderPath('Programs')\r\n\
                 foreach ($folder in @($desktop, $start)) {{\r\n\
                   if ($folder) {{ Remove-Item (Join-Path $folder 'Stemline.lnk') -ErrorAction SilentlyContinue }}\r\n\
                 }}\r\n\
                 Remove-Item 'HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Stemline' -ErrorAction SilentlyContinue\r\n"
            );
            let tmp = std::env::temp_dir().join(format!("stemline-uninstall-{}.ps1", std::process::id()));
            fs::write(&tmp, script).map_err(|e| e.to_string())?;
            let _ = Command::new("powershell")
                .args(["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File"])
                .arg(&tmp)
                .output();
            let _ = fs::remove_file(&tmp);
        }
        PlatformKind::Linux => {
            if let Some(home) = home_dir() {
                let _ = fs::remove_file(
                    home.join(".local").join("share").join("applications").join("stemline.desktop"),
                );
                let _ = fs::remove_file(home.join("Desktop").join("Stemline.desktop"));
                let bin = home.join(".local").join("bin").join("stemline");
                let _ = fs::remove_file(bin);
            }
        }
    }
    if purge {
        #[cfg(windows)]
        {
            if let Some(local) = std::env::var_os("LOCALAPPDATA") {
                let _ = fs::remove_dir_all(PathBuf::from(local).join(APP_NAME));
            }
            if let Some(roam) = std::env::var_os("APPDATA") {
                let _ = fs::remove_dir_all(PathBuf::from(roam).join(APP_NAME));
            }
        }
        #[cfg(not(windows))]
        {
            if let Some(home) = home_dir() {
                let _ = fs::remove_dir_all(home.join(".local").join("share").join(APP_NAME));
                let _ = fs::remove_dir_all(home.join(".config").join(APP_NAME));
            }
        }
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    fn args(items: &[&str]) -> SetupArgs {
        parse_args(items.iter().map(OsString::from))
    }

    #[test]
    fn parses_silent_target_lang_and_flags() {
        let parsed = args(&["/S", "/D=C:\\Users\\Test\\Stemline"]);
        assert!(parsed.silent);
        assert_eq!(parsed.dir, Some(PathBuf::from(r"C:\Users\Test\Stemline")));
        let parsed = args(&["--silent", "--dir", "/tmp/stemline", "--lang=tr", "--no-shortcuts", "--no-launch"]);
        assert!(parsed.silent && parsed.no_shortcuts && parsed.no_launch);
        assert_eq!(parsed.dir, Some(PathBuf::from("/tmp/stemline")));
        assert_eq!(parsed.lang, Some(Lang::Tr));
        let parsed = args(&["--uninstall", "--purge", "-s"]);
        assert!(parsed.uninstall && parsed.purge && parsed.silent);
    }

    #[test]
    fn language_defaults_to_english_except_turkish_locales() {
        assert_eq!(Lang::from_locale("tr_TR.UTF-8"), Lang::Tr);
        assert_eq!(Lang::from_locale("tr"), Lang::Tr);
        assert_eq!(Lang::from_locale("en_US.UTF-8"), Lang::En);
        assert_eq!(Lang::from_locale("de_DE.UTF-8"), Lang::En);
    }

    #[test]
    fn every_visible_string_exists_in_both_languages() {
        let keys = [
            "window.title", "welcome.heading", "welcome.sub", "folder.label", "shortcut.label",
            "launch.label", "install", "cancel", "close", "installing", "done.heading",
            "done.sub", "done.finish", "error.heading", "error.retry", "error.copy",
            "uninstall.heading", "uninstall.sub", "uninstall.button", "footer.copyright",
        ];
        for key in keys {
            let en = t(Lang::En, key);
            let tr = t(Lang::Tr, key);
            assert!(!en.trim().is_empty() && en != key, "missing EN: {key}");
            assert!(!tr.trim().is_empty() && tr != key, "missing TR: {key}");
        }
        assert_eq!(t(Lang::En, "welcome.heading"), "Install Stemline");
        assert_eq!(t(Lang::Tr, "welcome.heading"), "Stemline'ı kur");
        assert_eq!(t(Lang::En, "footer.copyright"), "© 2027-2028 QuityRolled");
        assert_eq!(t(Lang::Tr, "footer.copyright"), "© 2027-2028 QuityRolled");
    }

    #[test]
    fn footer_roundtrip_and_unsafe_zip_paths() {
        let payload = build_zip(&[("Stemline.exe", b"exe"), ("README.md", b"doc"), ("../escape.txt", b"bad")]).unwrap();
        let mut exe = b"MZ fake setup".to_vec();
        exe.extend_from_slice(&payload);
        exe.extend_from_slice(FOOTER_MAGIC);
        exe.extend_from_slice(&(payload.len() as u64).to_le_bytes());
        let extracted = payload_from_bytes(&exe).unwrap();
        assert_eq!(extracted, payload.as_slice());
        assert!(payload_from_bytes(b"no footer").is_err());
        let dir = tempfile_dir("stemline-installer-test");
        let mut seen = Vec::new();
        extract_zip(&extracted, &dir, &mut |pct, name| seen.push((pct, name.to_string()))).unwrap();
        assert!(dir.join("Stemline.exe").is_file());
        assert!(!dir.parent().unwrap().join("escape.txt").exists());
        assert!(!seen.is_empty());
        let _ = fs::remove_dir_all(&dir);
        assert!(safe_entry_path(&dir, Path::new("../escape.txt")).is_none());
        assert!(safe_entry_path(&dir, Path::new("sub/file")).is_some());
    }

    #[test]
    fn linux_silent_install_copies_app_without_shortcuts() {
        let root = tempfile_dir("stemline-linux-install-test");
        let src = root.join("src");
        fs::create_dir_all(&src).unwrap();
        fs::write(src.join("Stemline"), b"fake-binary").unwrap();
        fs::write(src.join("LICENSE"), b"MIT").unwrap();
        fs::write(src.join("README.md"), b"readme").unwrap();
        fs::write(src.join("se-256.png"), b"png").unwrap();
        let target = root.join("app");
        let opts = InstallOptions { dir: target.clone(), shortcuts: false, launch: false, lang: Lang::En };
        let mut pct = 0;
        install_linux_from(&src, &opts, &mut |p, _| pct = p).unwrap();
        assert!(target.join("Stemline").is_file());
        assert!(target.join("LICENSE").is_file());
        assert_eq!(pct, 100);
        let _ = fs::remove_dir_all(&root);
    }

    #[test]
    fn formats_sizes_in_both_languages() {
        assert_eq!(format_size(13_400_000, Lang::En), "13.4 MB");
        assert_eq!(format_size(13_400_000, Lang::Tr), "13,4 MB");
    }

    fn tempfile_dir(prefix: &str) -> PathBuf {
        let dir = std::env::temp_dir().join(format!("{prefix}-{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).unwrap();
        dir
    }
}
