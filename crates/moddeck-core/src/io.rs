//! User data folders (port of `src/ModDeck Mono/Io/UserFolders.cs` and
//! `UserDataRoot.cs`) — the layout under `~/.config/ModDeck/` shared with
//! the C# releases.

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
        match p {
            Some(v) if !v.trim().is_empty() => v.starts_with('/') || v.starts_with('\\'),
            _ => false,
        }
    }

    if is_rooted(application_data_folder) {
        return application_data_folder.unwrap().to_string();
    }
    if is_rooted(xdg_config_home) {
        return xdg_config_home.unwrap().to_string();
    }
    if is_rooted(home_folder) {
        return format!("{}/.config", home_folder.unwrap().trim_end_matches('/'));
    }
    application_data_folder.unwrap_or_default().to_string()
}

/// The resolved root for this machine and user (C# `UserDataRoot.Current`).
pub fn user_data_root() -> String {
    let home = std::env::var("HOME").ok();
    let xdg = std::env::var("XDG_CONFIG_HOME").ok();
    resolve_user_data_root(None, xdg.as_deref(), home.as_deref())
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
            Some(path) => {
                !path.trim().is_empty()
                    && path.starts_with('/')
                    && directory_exists_impl(path, exists)
            }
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
        Some(current) if !current.trim().is_empty() && current.starts_with('/') => {
            current.to_string()
        }
        _ => String::new(),
    }
}

/// The default folder for this machine and user (C# `DefaultLocalFolder.Current`).
/// Never throws and never creates a folder. Returns "" when nothing is usable.
pub fn default_local_folder() -> String {
    let home = std::env::var("HOME").ok().filter(|h| !h.trim().is_empty());
    let desktop = home.as_ref().map(|h| format!("{h}/Desktop"));
    resolve_default_local_folder(
        desktop.as_deref(),
        home.as_deref(),
        None,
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
        let root = root.trim_end_matches('/');
        let app_data = format!("{root}/ModDeck");
        Self {
            app_data: app_data.clone(),
            settings_data: format!("{app_data}/SettingsData.json"),
            backup_files_data: format!("{app_data}/BackupFilesData.json"),
            backup_files: format!("{app_data}/Backup Files"),
            xbox_profiles: format!("{app_data}/Xbox Profiles"),
            logs: format!("{app_data}/Logs"),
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
}
