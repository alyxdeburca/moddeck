//! Announcements plumbing (Rust ports of
//! `src/ModDeck Mono/Services/Adapters/{AnnouncementsText,AnnouncementsLastGood}.cs`
//! and `src/Arisen Studio/Models/Dashboard/AnnouncementsData.cs`).

use serde::{Deserialize, Serialize};

/// Port of `AnnouncementsData` (the announcements.json DTO).
#[derive(Debug, Clone, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase", default)]
pub struct AnnouncementsData {
    #[serde(default, rename = "Announcements")]
    pub announcements: Vec<Announcement>,
}

/// Port of `AnnouncementsData.Announcement`.
#[derive(Debug, Clone, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase", default)]
pub struct Announcement {
    pub id: i64,
    #[serde(default)]
    pub title: Option<String>,
    #[serde(default)]
    pub message: Option<String>,
    #[serde(default)]
    pub date_start: Option<String>,
    #[serde(default)]
    pub date_end: Option<String>,
}

/// Decodes the raw bytes of announcements.json into text. Rule: strip a
/// leading UTF-8 BOM, try strict UTF-8, and if that fails decode as
/// Windows-1252. The five bytes 1252 leaves undefined (0x81, 0x8D, 0x8F,
/// 0x90, 0x9D) map to U+0081, U+008D, U+008F, U+0090, U+009D — the decoder
/// never throws on them. The 1252 table is written out by hand (the C#
/// avoids `Encoding.GetEncoding(1252)` because Mono's behavior is unverified).
pub fn decode_announcements_text(data: &[u8]) -> String {
    let start = if data.len() >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF {
        3
    } else {
        0
    };

    let rest = &data[start..];
    match std::str::from_utf8(rest) {
        Ok(text) => text.to_string(),
        Err(_) => decode_windows_1252(rest),
    }
}

/// Windows-1252 code points for bytes 0x80 to 0x9F, in byte order.
const CP1252_HIGH: [char; 32] = [
    '\u{20AC}', '\u{0081}', '\u{201A}', '\u{0192}', '\u{201E}', '\u{2026}', '\u{2020}', '\u{2021}',
    '\u{02C6}', '\u{2030}', '\u{0160}', '\u{2039}', '\u{0152}', '\u{008D}', '\u{017D}', '\u{008F}',
    '\u{0090}', '\u{2018}', '\u{2019}', '\u{201C}', '\u{201D}', '\u{2022}', '\u{2013}', '\u{2014}',
    '\u{02DC}', '\u{2122}', '\u{0161}', '\u{203A}', '\u{0153}', '\u{009D}', '\u{017E}', '\u{0178}',
];

/// Decodes bytes as Windows-1252 with the hand-written table. Never throws.
pub fn decode_windows_1252(data: &[u8]) -> String {
    let mut out = String::with_capacity(data.len());
    for &b in data {
        if (0x80..=0x9F).contains(&b) {
            out.push(CP1252_HIGH[(b - 0x80) as usize]);
        } else {
            // 0x00 to 0x7F and 0xA0 to 0xFF: same code point as the byte value.
            out.push(b as char);
        }
    }
    out
}

/// Port of `AnnouncementsLastGood` — keeps the text of the last
/// announcements.json that loaded, so a later failed fetch can use it. This is
/// new behavior, not old behavior, and defaults OFF: with `false`, Save writes
/// nothing and Load returns `None`. Writes are atomic (temp file, then
/// replace).
pub struct AnnouncementsLastGood {
    enabled: bool,
}

impl AnnouncementsLastGood {
    /// File name inside the folder.
    pub const FILE_NAME: &'static str = "announcements-last-good.json";

    /// Creates the helper. With `false` (the port default), nothing is read or
    /// written.
    pub fn new(enabled: bool) -> Self {
        Self { enabled }
    }

    /// True when Save and Load do their work.
    pub fn enabled(&self) -> bool {
        self.enabled
    }

    /// Saves the announcements JSON text as UTF-8 without a BOM. Writes a temp
    /// file in the same folder, then replaces the target, so a failed write
    /// leaves the previous copy in place. Returns false when disabled, when an
    /// argument is empty, or on an I/O error.
    pub fn save(&self, folder: Option<&str>, json: Option<&str>) -> bool {
        let (Some(folder), Some(json)) = (folder, json) else {
            return false;
        };
        if !self.enabled || folder.is_empty() || json.is_empty() {
            return false;
        }

        let target = format!("{folder}/{}", Self::FILE_NAME);
        let temp = format!(
            "{target}.tmp-{}",
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap_or_default()
                .as_nanos()
        );
        let run = || -> std::io::Result<()> {
            std::fs::create_dir_all(folder)?;
            std::fs::write(&temp, json.as_bytes())?;
            std::fs::rename(&temp, &target)?;
            Ok(())
        };
        match run() {
            Ok(()) => true,
            Err(_) => {
                std::fs::remove_file(&temp).ok();
                false
            }
        }
    }

    /// Loads the saved copy, decoded like the live fetch would be. The caller
    /// still parses it. Returns `None` when disabled, when the file is
    /// missing, empty, or unreadable.
    pub fn load(&self, folder: Option<&str>) -> Option<String> {
        let folder = folder?;
        if !self.enabled || folder.is_empty() {
            return None;
        }
        let bytes = std::fs::read(format!("{folder}/{}", Self::FILE_NAME)).ok()?;
        let text = decode_announcements_text(&bytes);
        if text.trim().is_empty() {
            None
        } else {
            Some(text)
        }
    }
}
