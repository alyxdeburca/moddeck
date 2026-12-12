//! Pure install/backup rules (Rust port of
//! `src/ModDeck Mono/Services/InstallBackupPlanner.cs`). No FTP, no dialogs,
//! no file reads except [`get_local_size`].

use anyhow::Result;

/// Where an install path points, which decides what the installer does with it.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum InstallTarget {
    /// Anything else on the console: upload straight away.
    Other,
    /// A game folder ("dev_hdd0/game/"): back up the original first.
    GameFolder,
    /// A path built from the {USBDEV} placeholder: only valid if a USB device was found.
    UsbDevice,
}

/// What to do about the backup of one game file before overwriting it.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum BackupStep {
    /// Do not back up.
    None,
    /// No record yet: download the original and add a record.
    CreateNew,
    /// A record exists but its local file is gone: download it again and re-link the record.
    Redownload,
    /// A record exists and its local file is there: keep the record as it is.
    KeepRecord,
}

pub const REGION_PLACEHOLDER: &str = "{REGION}";
pub const USER_ID_PLACEHOLDER: &str = "{USERID}";
pub const USB_DEVICE_PLACEHOLDER: &str = "{USBDEV}";
pub const GAME_FOLDER_MARKER: &str = "dev_hdd0/game/";
pub const NO_FILE_TEXT: &str = "No File Exists";

fn replace_optional(template: &str, token: &str, value: Option<&str>) -> String {
    // A null replacement removes the token, as string.Replace did.
    template.replace(token, value.unwrap_or(""))
}

/// Replace {REGION}, {USERID} and {USBDEV} in an install path template.
/// A `None` value removes its placeholder (what string.Replace did).
pub fn resolve_install_path(
    template: &str,
    game_region: Option<&str>,
    user_id: Option<&str>,
    usb_device: Option<&str>,
) -> String {
    replace_optional(
        &replace_optional(
            &replace_optional(template, REGION_PLACEHOLDER, game_region),
            USER_ID_PLACEHOLDER,
            user_id,
        ),
        USB_DEVICE_PLACEHOLDER,
        usb_device,
    )
}

/// Classify an install. `template` is the path before substitution and
/// `resolved_path` after, as the old code checked the game folder on the
/// resolved path and the USB placeholder on the template.
pub fn classify(template: Option<&str>, resolved_path: Option<&str>) -> InstallTarget {
    if resolved_path.is_some_and(|p| p.contains(GAME_FOLDER_MARKER)) {
        return InstallTarget::GameFolder;
    }
    if template.is_some_and(|t| t.contains(USB_DEVICE_PLACEHOLDER)) {
        return InstallTarget::UsbDevice;
    }
    InstallTarget::Other
}

/// Whether an install of this kind can go ahead. USB installs need a device
/// name; the old code skipped them silently when none was found.
pub fn can_install(target: InstallTarget, usb_device: Option<&str>) -> bool {
    target != InstallTarget::UsbDevice || usb_device.is_some_and(|d| !d.is_empty())
}

/// Whether a local file (by name) is the one that the resolved install path
/// wants. The install path ends with the file name — a suffix test, so
/// "a.txt" also matches "/x/data.txt"; kept as it was so behavior does not
/// change.
pub fn local_file_matches_install_path(
    resolved_install_path: Option<&str>,
    local_file_name: Option<&str>,
) -> bool {
    match (resolved_install_path, local_file_name) {
        (Some(p), Some(f)) if !p.is_empty() && !f.is_empty() => p.ends_with(f),
        _ => false,
    }
}

/// Folder of an install path with forward slashes and no trailing slash, for
/// status text. "/dev_hdd0/game/X/USRDIR/a.sprx" gives
/// "/dev_hdd0/game/X/USRDIR". A path with no folder gives "".
pub fn parent_folder(install_path: Option<&str>) -> String {
    let Some(install_path) = install_path else {
        return String::new();
    };
    let normalized = install_path.replace('\\', "/");
    match normalized.rfind('/') {
        Some(0) => "/".to_string(),
        Some(last) => normalized[..last].to_string(),
        None => String::new(),
    }
}

/// .NET `Path.Combine` on Unix (probed against Mono 6.12): a rooted later part
/// replaces everything before it; an empty part is skipped.
pub fn path_combine(parts: &[&str]) -> String {
    let mut combined = String::new();
    for part in parts {
        if part.is_empty() {
            continue;
        }
        if part.starts_with('/') || combined.is_empty() {
            combined = part.to_string();
        } else {
            combined = format!("{}/{}", combined.trim_end_matches('/'), part);
        }
    }
    combined
}

/// .NET `Path.GetDirectoryName` on Unix (probed against Mono 6.12): splits on
/// '/' only; a trailing separator is the boundary itself ("a/b/" → "a/b"),
/// and a path with no directory gives "". An empty path is invalid (the C#
/// throws).
pub fn path_get_directory_name(path: &str) -> Result<String> {
    if path.is_empty() {
        anyhow::bail!("Invalid path");
    }
    match path.rfind('/') {
        Some(last) => Ok(path[..last].to_string()),
        None => Ok(String::new()),
    }
}

/// .NET `Path.GetFileName` on Unix: everything after the last '/'.
pub fn path_get_file_name(path: &str) -> String {
    match path.rfind('/') {
        Some(last) => path[last + 1..].to_string(),
        None => path.to_string(),
    }
}

/// Local path for a backup copy: `<backupRoot>/<folderId>/<fileName>`.
pub fn backup_local_path(backup_root: &str, folder_id: &str, file_name: &str) -> Result<String> {
    if backup_root.is_empty() {
        anyhow::bail!("backupRoot is empty");
    }
    if folder_id.is_empty() {
        anyhow::bail!("folderId is empty");
    }
    if file_name.is_empty() {
        anyhow::bail!("fileName is empty");
    }
    Ok(path_combine(&[
        path_combine(&[backup_root, folder_id]).as_str(),
        file_name,
    ]))
}

/// The decision made once per file about the backup, given whether a record
/// exists and whether its local copy is on disk.
pub fn plan_backup(should_backup: bool, has_record: bool, local_file_exists: bool) -> BackupStep {
    if !should_backup {
        return BackupStep::None;
    }
    if !has_record {
        return BackupStep::CreateNew;
    }
    if local_file_exists {
        BackupStep::KeepRecord
    } else {
        BackupStep::Redownload
    }
}

/// Text for the size column of the backup list: "No File Exists" when the
/// local copy is missing, otherwise the formatted size or "N bytes".
pub fn size_text(
    file_bytes: Option<i64>,
    use_formatted_sizes: Option<&dyn Fn(i64) -> String>,
) -> String {
    match file_bytes {
        None => NO_FILE_TEXT.to_string(),
        Some(bytes) => match (use_formatted_sizes, bytes) {
            (Some(format), _) => format(bytes),
            // "N0" gives thousands separators.
            (None, bytes) => {
                let with_separators = format_thousands(bytes);
                format!("{with_separators} bytes")
            }
        },
    }
}

fn format_thousands(mut n: i64) -> String {
    let neg = n < 0;
    if neg {
        n = -n;
    }
    let digits = n.to_string();
    let mut out = String::new();
    for (i, c) in digits.chars().enumerate() {
        if i > 0 && (digits.len() - i).is_multiple_of(3) {
            out.push(',');
        }
        out.push(c);
    }
    if neg {
        out.insert(0, '-');
    }
    out
}

/// Size of a local file, or `None` if it does not exist.
pub fn get_local_size(local_path: Option<&str>) -> Option<i64> {
    let path = local_path?;
    if path.is_empty() {
        return None;
    }
    std::fs::metadata(path).ok().map(|m| m.len() as i64)
}

/// Remembers the answer to "back up the original game files?" across the files
/// of one install. Port of the askedToBackupFiles / shouldBackupFiles pair:
/// the user is asked at most once, only for a file that has no backup record
/// yet, and once the answer is Yes it stays Yes for the rest of the install.
/// Create one per install, not one per file.
#[derive(Debug, Default)]
pub struct BackupDecision {
    asked: bool,
    should: bool,
}

impl BackupDecision {
    pub fn new() -> Self {
        Self::default()
    }

    /// Current answer after the last call to [`evaluate`](Self::evaluate).
    pub fn should_backup(&self) -> bool {
        self.should
    }

    /// Whether the user has been asked yet.
    pub fn asked(&self) -> bool {
        self.asked
    }

    /// Update the answer for the next game file. `ask_user` is called at most
    /// once, and only if needed.
    pub fn evaluate(
        &mut self,
        has_record: bool,
        always_backup: bool,
        mut ask_user: impl FnMut() -> bool,
    ) -> bool {
        if !has_record {
            if always_backup {
                self.should = true;
            } else if !self.asked {
                let yes = ask_user();
                self.asked = true;
                self.should = yes;
            }
        }
        self.should
    }
}

#[cfg(test)]
mod basics {
    use super::*;

    #[test]
    fn combine_and_file_name_match_mono() {
        assert_eq!(path_combine(&["/", "/x"]), "/x");
        assert_eq!(path_combine(&["a/", "b"]), "a/b");
        assert_eq!(path_combine(&["a", "b"]), "a/b");
        assert_eq!(path_combine(&["", "b"]), "b");
        assert_eq!(path_combine(&["a", ""]), "a");
        assert_eq!(path_combine(&["a", "/abs"]), "/abs");
        assert_eq!(path_get_file_name("/x/y/z.txt"), "z.txt");
        assert_eq!(path_get_file_name("z.txt"), "z.txt");
    }

    #[test]
    fn directory_name_matches_mono() {
        assert_eq!(
            path_get_directory_name("Hdd:\\Aurora\\Trainers\\X").unwrap(),
            "",
            "backslash-only has no directory"
        );
        assert_eq!(path_get_directory_name("a/b").unwrap(), "a");
        assert_eq!(path_get_directory_name("a/b/").unwrap(), "a/b");
        assert_eq!(path_get_directory_name("/x/").unwrap(), "/x");
        assert_eq!(path_get_directory_name("plain").unwrap(), "");
        assert_eq!(path_get_directory_name("/").unwrap(), "");
        assert!(
            path_get_directory_name("").is_err(),
            "empty is invalid, like Mono"
        );
    }

    #[test]
    fn thousands_format() {
        assert_eq!(format_thousands(0), "0");
        assert_eq!(format_thousands(1234), "1,234");
        assert_eq!(format_thousands(-1234567), "-1,234,567");
    }
}
