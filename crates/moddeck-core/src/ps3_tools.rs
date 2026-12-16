//! PS3 Backup Files Manager text helpers and the boot_plugins.txt file rules
//! (Rust ports of `src/ModDeck Mono/Services/{Ps3ToolText,BootPluginsFile}.cs`).
//! No file, console or dialog access unless a function says so; checkable with
//! canned input. English texts are the en_US resource values where the old
//! code used a resource key; the others are the literal strings the old code
//! had (typos included: "choose the locate", "orginal").

/// Old BackupFilesManager.cs:58 (grid) and :87 (detail pane).
pub const NO_FILE_EXISTS: &str = "No File Exists";

const SIZE_UNITS: [&str; 7] = ["B", "KB", "MB", "GB", "TB", "PB", "EB"];

/// File size text for a backup (old BackupFilesManager.cs:52-58). "No File
/// Exists" when the local file is missing; when `formatted` is true
/// (Settings.UseFormattedFileSizes) the Humanizer ByteSize text; otherwise the
/// byte count, a space and `bytes_word` (the LABEL_BYTES text).
pub fn backup_size_text(
    local_file_exists: bool,
    bytes: i64,
    formatted: bool,
    bytes_word: &str,
) -> String {
    if !local_file_exists {
        return NO_FILE_EXISTS.to_string();
    }
    if !formatted {
        return format!("{bytes} {bytes_word}");
    }
    humanize_bytes(bytes)
}

/// Shim-equivalent of ByteSize.Humanize(): divide by 1024 until the value is
/// below 1024 or the unit is EB, then format with "#.##". Zero is "0 B".
pub fn humanize_bytes(bytes: i64) -> String {
    let mut value = bytes as f64;
    let mut unit = 0;
    while value.abs() >= 1024.0 && unit < SIZE_UNITS.len() - 1 {
        value /= 1024.0;
        unit += 1;
    }
    format!("{} {}", format_0_dot_hash(value), SIZE_UNITS[unit])
}

fn format_0_dot_hash(value: f64) -> String {
    let text = format!("{value:.2}");
    if text.ends_with(".00") {
        return format!("{:.0}", value);
    }
    if text.ends_with('0') {
        return text[..text.len() - 1].to_string();
    }
    text
}

/// Warning for a missing local file (old BackupFilesManager.cs:95). Verbatim
/// from the old code, typos included.
pub fn missing_local_file_warning(file_name: &str, game_title: &str, local_path: &str) -> String {
    format!(
        "Local file: {file_name} for game: {game_title} can't be found at path: {local_path}.\n\n\
         If you have moved this file then edit the backup and choose the locate the file, \
         otherwise re-install your game update and backup the orginal game file again."
    )
}

/// Old BackupFilesManager.cs:167 (backup success).
pub fn backup_success_text(file_name: &str, install_path: &str) -> String {
    format!("Successfully backed up file {file_name} from {install_path}.")
}

/// Old BackupFilesManager.cs:172 (backup failure). No exception text appended.
pub fn backup_failed_text() -> String {
    "There was a problem downloading the file. Make sure the file exists on your console."
        .to_string()
}

/// Old BackupFilesManager.cs:190 (restore success).
pub fn restore_success_text(file_name: &str, install_path: &str) -> String {
    format!("Successfully restored file: {file_name} to path: {install_path}")
}

/// Old BackupFilesManager.cs:195 (restore failure). No exception text appended.
pub fn restore_failed_text() -> String {
    "There was an issue restoring this file. Make sure the file exists on your computer and try again.".to_string()
}

/// Created-on text (old BackupFilesManager.cs:59 grid, :88 detail): local
/// time, then the default `DateTime.ToString()` of the current culture
/// (en-US-shaped here: "M/d/yyyy h:mm:ss tt"). The caller passes the UTC
/// unix timestamp; the machine's local zone is applied.
pub fn created_on_text(utc_unix_secs: i64) -> String {
    use jiff::tz::TimeZone;
    let timestamp = jiff::Timestamp::new(utc_unix_secs, 0)
        .unwrap_or_else(|_| jiff::Timestamp::new(0, 0).expect("epoch is a valid timestamp"));
    let zoned = timestamp.to_zoned_datetime(TimeZone::system());
    let d = zoned.datetime();
    let (hour12, ampm) = match d.hour() {
        0 => (12, "AM"),
        h if h < 12 => (h, "AM"),
        12 => (12, "PM"),
        h => (h - 12, "PM"),
    };
    format!(
        "{}/{}/{} {}:{:02}:{:02} {}",
        d.month(),
        d.day(),
        d.year(),
        hour12,
        d.minute(),
        d.second(),
        ampm
    )
}

/// Boot-plugins file rules (Rust port of `BootPluginsFile`). One plugin path
/// per line; local files only.
pub mod boot_plugins_file {
    pub const FILE_NAME: &str = "boot_plugins.txt";
    pub const FOLDER_NAME: &str = "Boot Plugins";

    /// Split file text into lines the way `File.ReadLines` does: "\r\n", "\n"
    /// and "\r" all end a line, and a final line break does not add an empty
    /// entry. Empty lines in the middle are kept.
    ///
    /// .NET semantics (probed against Mono): every break terminates the line
    /// in progress; "a\n" → ["a"], "\n" → [""], "a\n\n" → ["a", ""].
    pub fn parse_lines(text: &str) -> Vec<String> {
        // A UTF-8 BOM on the first line would otherwise become part of the
        // first plugin path (trim does not remove U+FEFF): strip it, as .NET
        // readers do when they detect the encoding.
        let text = text.strip_prefix('\u{FEFF}').unwrap_or(text);
        if text.is_empty() {
            return Vec::new();
        }

        let mut pieces: Vec<String> = Vec::new();
        let mut current = String::new();
        let mut chars = text.chars().peekable();
        while let Some(c) = chars.next() {
            match c {
                '\r' => {
                    if chars.peek() == Some(&'\n') {
                        chars.next();
                    }
                    pieces.push(std::mem::take(&mut current));
                }
                '\n' => pieces.push(std::mem::take(&mut current)),
                _ => current.push(c),
            }
        }
        pieces.push(current);

        // A trailing line break produced a final empty entry — drop it. (A
        // file of a single break still keeps its one empty row.)
        if pieces.len() > 1 && pieces.last().is_some_and(|p| p.is_empty()) {
            pieces.pop();
        }

        pieces
    }

    /// Join lines for writing: each line is followed by `new_line` (the old
    /// Windows code wrote CRLF, so CRLF is the default on every platform: the
    /// file goes to the console). Null entries are written as empty lines.
    pub fn serialize(lines: &[Option<&str>], new_line: Option<&str>) -> String {
        let separator = new_line.unwrap_or("\r\n");
        let mut out = String::new();
        for line in lines {
            out.push_str(line.unwrap_or_default());
            out.push_str(separator);
        }
        out
    }

    /// Lines with leading and trailing white space removed and blank lines
    /// dropped. Does not change the order.
    pub fn clean(lines: &[Option<&str>]) -> Vec<String> {
        lines
            .iter()
            .filter_map(|l| l.map(str::trim))
            .filter(|l| !l.is_empty())
            .map(|l| l.to_string())
            .collect()
    }

    /// Whether the plugin path is already listed (ignoring case and surrounding
    /// white space). Comment lines (starting with "#" or ";") never match.
    pub fn contains_plugin(lines: &[Option<&str>], plugin_path: &str) -> bool {
        let wanted = plugin_path.trim();
        if wanted.is_empty() {
            return false;
        }
        lines.iter().any(|line| {
            let Some(line) = line else { return false };
            if line.trim().is_empty() || is_comment(line) {
                return false;
            }
            line.trim().eq_ignore_ascii_case(wanted)
        })
    }

    pub fn is_comment(line: &str) -> bool {
        let trimmed = line.trim_start();
        trimmed.starts_with('#') || trimmed.starts_with(';')
    }

    /// Folder for the working copy: `<appData>/Boot Plugins`.
    pub fn working_folder(app_data_folder: &str) -> String {
        if app_data_folder.is_empty() {
            panic!("appDataFolder is empty");
        }
        format!("{app_data_folder}/{FOLDER_NAME}")
    }

    pub fn working_file_path(app_data_folder: &str) -> String {
        format!("{}/{}", working_folder(app_data_folder), FILE_NAME)
    }

    /// Folder for the pristine copy taken when the editor first loads:
    /// `<backupFolder>/Boot Plugins`.
    pub fn backup_folder(backup_files_folder: &str) -> String {
        if backup_files_folder.is_empty() {
            panic!("backupFilesFolder is empty");
        }
        format!("{backup_files_folder}/{FOLDER_NAME}")
    }

    pub fn backup_file_path(backup_files_folder: &str) -> String {
        format!("{}/{}", backup_folder(backup_files_folder), FILE_NAME)
    }

    /// Read a local boot_plugins.txt. A missing file gives an empty list.
    pub fn read_file(local_path: &str) -> Result<Vec<String>, std::io::Error> {
        if local_path.is_empty() {
            panic!("localPath is empty");
        }
        if !std::path::Path::new(local_path).exists() {
            return Ok(Vec::new());
        }
        let text = std::fs::read_to_string(local_path)?;
        Ok(parse_lines(&text))
    }

    /// Write a local boot_plugins.txt, creating its folder if needed. Plain
    /// UTF-8 without a byte order mark, since the console reads the file as
    /// raw text. The bytes go through a sibling temporary file first and are
    /// renamed over the destination only after a successful sync, so a crash
    /// or a full disk mid-write leaves the previous plugin list intact.
    pub fn write_file(local_path: &str, lines: &[Option<&str>]) -> Result<(), std::io::Error> {
        use std::io::Write;

        if local_path.is_empty() {
            panic!("localPath is empty");
        }
        let path = std::path::Path::new(local_path);
        if let Some(parent) = path.parent() {
            std::fs::create_dir_all(parent)?;
        }
        // UTF-8 without BOM is Rust's native string encoding on write.
        let bytes = serialize(lines, None);
        let temp = path.with_extension(format!("txt.tmp-{}", std::process::id()));
        let write = (|| -> std::io::Result<()> {
            let mut file = std::fs::File::create(&temp)?;
            file.write_all(bytes.as_bytes())?;
            file.sync_all()?;
            drop(file);
            std::fs::rename(&temp, path)
        })();
        if write.is_err() {
            // Never leave the temporary file behind on a failed write.
            let _ = std::fs::remove_file(&temp);
        }
        write
    }
}
