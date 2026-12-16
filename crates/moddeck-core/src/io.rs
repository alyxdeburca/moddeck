//! User data folders (port of `src/ModDeck Mono/Io/UserFolders.cs` and
//! `UserDataRoot.cs`) — cross-platform layout under `~/.config/ModDeck/` (Linux),
//! `~/Library/Application Support/ModDeck/` (macOS), and `%APPDATA%\ModDeck\` (Windows).

/// Returns true when `p` is a rooted absolute path on Unix (`/…`) or Windows
/// (`\\…`, `C:\…`, `C:/…`).
fn is_rooted_path(p: &str) -> bool {
    let trimmed = p.trim();
    if trimmed.is_empty() {
        return false;
    }
    if trimmed.starts_with('/') {
        return true;
    }
    // A leading backslash is a root only on Windows (UNC paths); on Unix it
    // is an ordinary file name character.
    if cfg!(target_os = "windows") && trimmed.starts_with('\\') {
        return true;
    }
    let bytes = trimmed.as_bytes();
    bytes.len() >= 3
        && bytes[0].is_ascii_alphabetic()
        && bytes[1] == b':'
        && (bytes[2] == b'\\' || bytes[2] == b'/')
}

/// Port of `UserDataRoot.Resolve` — pure; pass values in, read nothing.
///
/// First usable (rooted, non-blank) value wins: application data folder,
/// then `$XDG_CONFIG_HOME`, then `$HOME/.config`. Non-rooted values fall
/// through; with nothing usable the (possibly empty) application data value
/// is returned, as the C# helper does.
pub fn resolve_user_data_root(
    application_data_folder: Option<&str>,
    xdg_config_home: Option<&str>,
    home_folder: Option<&str>,
) -> String {
    fn is_rooted(p: Option<&str>) -> bool {
        p.is_some_and(is_rooted_path)
    }

    if is_rooted(application_data_folder) {
        return application_data_folder.unwrap().to_string();
    }
    if is_rooted(xdg_config_home) {
        return xdg_config_home.unwrap().to_string();
    }
    if is_rooted(home_folder) {
        let home = home_folder.unwrap();
        // The `.config` suffix takes the home path's own style: a Windows
        // profile path (backslash separators) gets a backslash, everything
        // else a slash — a Unix home that merely contains a backslash
        // somewhere must not be treated as Windows-style.
        let windows_style = home.contains('\\') && !home.contains('/');
        if windows_style {
            return format!("{}\\.config", home.trim_end_matches('\\'));
        }
        return format!("{}/.config", home.trim_end_matches('/'));
    }
    application_data_folder.unwrap_or_default().to_string()
}

/// The resolved root for this machine and user (C# `UserDataRoot.Current`).
pub fn user_data_root() -> String {
    #[cfg(target_os = "windows")]
    {
        // Only a usable (rooted) value may win, or a non-rooted APPDATA
        // discards the USERPROFILE-derived fallback and the root silently
        // becomes HOME\.config.
        let appdata = std::env::var("APPDATA").ok().filter(|v| is_rooted_path(v));
        let profile = std::env::var("USERPROFILE")
            .ok()
            .filter(|v| is_rooted_path(v));
        let fallback_appdata = profile
            .as_deref()
            .map(|p| format!("{}\\AppData\\Roaming", p.trim_end_matches('\\')));
        resolve_user_data_root(
            appdata.as_deref().or(fallback_appdata.as_deref()),
            None,
            profile.as_deref(),
        )
    }
    #[cfg(target_os = "macos")]
    {
        let home = std::env::var("HOME").ok();
        // The standard macOS layout wins over a stray XDG_CONFIG_HOME (the
        // module contract is application data, then XDG, then home), and a
        // non-rooted XDG value may never discard the Application Support
        // fallback.
        let xdg = std::env::var("XDG_CONFIG_HOME")
            .ok()
            .filter(|v| is_rooted_path(v));
        let mac_app_support = home
            .as_deref()
            .filter(|h| is_rooted_path(h))
            .map(|h| format!("{}/Library/Application Support", h.trim_end_matches('/')));
        resolve_user_data_root(mac_app_support.as_deref(), xdg.as_deref(), home.as_deref())
    }
    #[cfg(not(any(target_os = "windows", target_os = "macos")))]
    {
        let home = std::env::var("HOME").ok();
        let xdg = std::env::var("XDG_CONFIG_HOME").ok();
        resolve_user_data_root(None, xdg.as_deref(), home.as_deref())
    }
}

// ---- DefaultLocalFolder (port of `src/ModDeck Mono/Io/DefaultLocalFolder.cs`) ----

/// Pure choice of the default folder (C# `DefaultLocalFolder.Resolve`, D-26
/// order): Desktop when it exists, then home, then the platform ApplicationData
/// folder, then the current folder. Only rooted paths count, so a relative or
/// empty value never becomes the default; nothing is created and a saved
/// setting never passes through. `directory_exists` must not create anything.
pub fn resolve_default_local_folder(
    desktop_folder: Option<&str>,
    home_folder: Option<&str>,
    application_data_folder: Option<&str>,
    current_folder: Option<&str>,
    directory_exists: impl Fn(&str) -> bool,
) -> String {
    fn usable(v: Option<&str>, exists: &impl Fn(&str) -> bool) -> bool {
        match v {
            Some(path) => is_rooted_path(path) && directory_exists_impl(path, exists),
            None => false,
        }
    }
    fn directory_exists_impl(path: &str, exists: &impl Fn(&str) -> bool) -> bool {
        exists(path)
    }

    if usable(desktop_folder, &directory_exists) {
        return desktop_folder.unwrap().to_string();
    }
    if usable(home_folder, &directory_exists) {
        return home_folder.unwrap().to_string();
    }
    if usable(application_data_folder, &directory_exists) {
        return application_data_folder.unwrap().to_string();
    }
    match current_folder {
        Some(current) if is_rooted_path(current) => current.to_string(),
        _ => String::new(),
    }
}

/// The default folder for this machine and user (C# `DefaultLocalFolder.Current`).
/// Never throws and never creates a folder. Returns "" when nothing is usable.
pub fn default_local_folder() -> String {
    let home = std::env::var("HOME")
        .or_else(|_| std::env::var("USERPROFILE"))
        .ok()
        .filter(|h| !h.trim().is_empty());
    let desktop = home.as_ref().map(|h| {
        std::path::Path::new(h)
            .join("Desktop")
            .to_string_lossy()
            .into_owned()
    });
    let app_data = user_data_root();
    resolve_default_local_folder(
        desktop.as_deref(),
        home.as_deref(),
        (!app_data.trim().is_empty()).then_some(app_data.as_str()),
        std::env::current_dir()
            .ok()
            .as_deref()
            .map(|p| p.to_str().unwrap_or_default()),
        |p| std::path::Path::new(p).is_dir(),
    )
}

/// Port of `UserFolders` — the fixed layout under the data root.
pub struct UserFolders {
    /// `<root>/ModDeck/`
    pub app_data: String,
    /// `<root>/ModDeck/SettingsData.json`
    pub settings_data: String,
    /// `<root>/ModDeck/BackupFilesData.json`
    pub backup_files_data: String,
    /// `<root>/ModDeck/Backup Files/`
    pub backup_files: String,
    /// `<root>/ModDeck/Xbox Profiles/`
    pub xbox_profiles: String,
    /// `<root>/ModDeck/Logs/`
    pub logs: String,
}

impl UserFolders {
    pub fn from_root(root: &str) -> Self {
        let sep = if root.contains('\\') { '\\' } else { '/' };
        let root = root.trim_end_matches(['/', '\\']);
        if root.is_empty() {
            // No usable root (an empty or "/" root resolved here): derive
            // nothing rather than a path under the file system root.
            return Self {
                app_data: String::new(),
                settings_data: String::new(),
                backup_files_data: String::new(),
                backup_files: String::new(),
                xbox_profiles: String::new(),
                logs: String::new(),
            };
        }
        let app_data = format!("{root}{sep}ModDeck");
        Self {
            app_data: app_data.clone(),
            settings_data: format!("{app_data}{sep}SettingsData.json"),
            backup_files_data: format!("{app_data}{sep}BackupFilesData.json"),
            backup_files: format!("{app_data}{sep}Backup Files"),
            xbox_profiles: format!("{app_data}{sep}Xbox Profiles"),
            logs: format!("{app_data}{sep}Logs"),
        }
    }

    /// The folders for this machine and user.
    pub fn current() -> Self {
        Self::from_root(&user_data_root())
    }
}

#[cfg(test)]
mod resolve {
    use super::*;

    #[test]
    fn first_rooted_value_wins() {
        assert_eq!(
            resolve_user_data_root(Some("/appdata"), Some("/xdg"), Some("/home")),
            "/appdata"
        );
        assert_eq!(
            resolve_user_data_root(Some("relative"), Some("/xdg"), Some("/home")),
            "/xdg"
        );
        assert_eq!(
            resolve_user_data_root(Some(""), Some(""), Some("/home")),
            "/home/.config"
        );
    }

    #[test]
    fn blank_and_relative_fall_through() {
        // C# Resolve returns the (possibly blank) application-data value as-is
        // when nothing rooted is available.
        assert_eq!(resolve_user_data_root(Some("  "), None, None), "  ");
        assert_eq!(
            resolve_user_data_root(None, Some("xdg-rel"), Some("/home")),
            "/home/.config"
        );
    }

    #[test]
    fn home_slash_is_trimmed() {
        assert_eq!(
            resolve_user_data_root(None, None, Some("/home/alyx/")),
            "/home/alyx/.config"
        );
    }

    // Audit 039: a Unix home that contains a backslash somewhere keeps the
    // slash separator, and a leading backslash is not a root on Unix.
    #[cfg(not(target_os = "windows"))]
    #[test]
    fn unix_home_is_never_windows_style_by_accident() {
        assert_eq!(
            resolve_user_data_root(None, None, Some("/ho\\me/alyx")),
            "/ho\\me/alyx/.config",
            "a Unix home keeps the slash separator even with a backslash in it"
        );
        assert_eq!(
            resolve_user_data_root(Some("\\backslash-name"), None, None),
            "\\backslash-name",
            "a leading backslash is an ordinary Unix name, not a root"
        );
    }

    // Audit 039 medium: an empty root derives nothing instead of paths under
    // the file system root ("/ModDeck").
    #[test]
    fn an_empty_root_derives_nothing() {
        let f = UserFolders::from_root("");
        assert_eq!(f.app_data, "");
        assert_eq!(f.settings_data, "");
        assert_eq!(f.logs, "");
        let root = UserFolders::from_root("/");
        assert_eq!(root.app_data, "", "a \"/\" root derives nothing either");
    }

    #[test]
    fn folders_match_the_c_layout() {
        let f = UserFolders::from_root("/home/alyx/.config");
        assert_eq!(f.app_data, "/home/alyx/.config/ModDeck");
        assert_eq!(
            f.settings_data,
            "/home/alyx/.config/ModDeck/SettingsData.json"
        );
        assert_eq!(
            f.backup_files_data,
            "/home/alyx/.config/ModDeck/BackupFilesData.json"
        );
        assert_eq!(f.backup_files, "/home/alyx/.config/ModDeck/Backup Files");
        assert_eq!(f.xbox_profiles, "/home/alyx/.config/ModDeck/Xbox Profiles");
        assert_eq!(f.logs, "/home/alyx/.config/ModDeck/Logs");
    }

    #[test]
    fn windows_drive_and_macos_roots_resolve_cleanly() {
        assert_eq!(
            resolve_user_data_root(Some(r"C:\Users\Alyx\AppData\Roaming"), None, None),
            r"C:\Users\Alyx\AppData\Roaming"
        );
        let win = UserFolders::from_root(r"C:\Users\Alyx\AppData\Roaming\");
        assert_eq!(win.app_data, r"C:\Users\Alyx\AppData\Roaming\ModDeck");
        assert_eq!(
            win.settings_data,
            r"C:\Users\Alyx\AppData\Roaming\ModDeck\SettingsData.json"
        );
        let mac = UserFolders::from_root("/Users/alyx/Library/Application Support");
        assert_eq!(
            mac.app_data,
            "/Users/alyx/Library/Application Support/ModDeck"
        );
    }
}
