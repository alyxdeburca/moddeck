//! Xbox 360 hard drive key rules (Rust port of
//! `src/ModDeck Mono/Services/Extra/XboxHdKeyCalculator.cs`, plus the pure
//! serial validators of the old `Forms/Tools/XBOX/XboxHDKey.cs` form:
//! `IsNumeric`, `IsHexadecimal`, `ShouldShowConsoleSerialBox`,
//! `ShouldShowMotherboardSerialBox`).
//!
//! No console and no network. The key layout, offsets and region codes are
//! kept verbatim from the old tool.

use std::io::Write;
use std::path::Path;

/// Result of reading a keyvault file (the old IMPORT_RESULT, minus the success
/// value that was named ERROR_SUCCESS).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum KeyvaultImportResult {
    Success,
    /// The file could not be opened or read in full.
    FileAccess,
    /// The size is not 0x3FF0 or 0x4000 bytes.
    BadSize,
    /// The region code is not NTSC-U, NTSC-J, NTSC-K or PAL. The keyvault is
    /// probably still encrypted.
    BadRegion,
}

/// Serials read out of a keyvault file (C# `KeyvaultInfo`).
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct KeyvaultInfo {
    /// The 12 serial characters at 0xA0 (0xB0 in a 0x4000 byte file), as text.
    pub console_serial: String,
    /// The 8 serial bytes at 0xB0 (0xC0 in a 0x4000 byte file) as 16 upper
    /// case hex digits.
    pub motherboard_serial: String,
    /// The big-endian region code that was accepted.
    pub region_code: u16,
}

pub const CONSOLE_SERIAL_LENGTH: usize = 12;
pub const MOTHERBOARD_SERIAL_LENGTH: usize = 16;
pub const KEY_LENGTH: usize = 0x10;

pub const KEYVAULT_SIZE_A: usize = 0x3FF0;
pub const KEYVAULT_SIZE_B: usize = 0x4000;

const CONSOLE_SERIAL_OFFSET: usize = 0xA0;
const MOTHERBOARD_SERIAL_OFFSET: usize = 0xB0;
const MOTHERBOARD_SERIAL_SIZE: usize = 8;
const GAME_REGION_OFFSET: usize = 0xB8;

/// The 0x4000 byte layout has the same fields 0x10 bytes further on.
const LARGE_FILE_SHIFT: usize = 0x10;

const REGION_NTSC_U: u16 = 0x00FF;
const REGION_NTSC_J: u16 = 0x01FF;
const REGION_NTSC_K: u16 = 0x01FC;
const REGION_PAL: u16 = 0x02FE;

/// True for exactly 12 characters, all digits 0-9.
pub fn is_valid_console_serial(value: Option<&str>) -> bool {
    let Some(value) = value else {
        return false;
    };
    if value.chars().count() != CONSOLE_SERIAL_LENGTH {
        return false;
    }
    value.chars().all(|c| c.is_ascii_digit())
}

/// True for exactly 16 characters, all hex digits (either case).
pub fn is_valid_motherboard_serial(value: Option<&str>) -> bool {
    let Some(value) = value else {
        return false;
    };
    if value.chars().count() != MOTHERBOARD_SERIAL_LENGTH {
        return false;
    }
    value.chars().all(|c| c.is_ascii_hexdigit())
}

/// Build the key as 32 upper case hex digits, or an empty string when either
/// serial is not valid (as the old tool did). Layout: bytes 4 to 11 are the 8
/// motherboard serial bytes; bytes 12 to 15 are the first four console serial
/// characters as ASCII; the other bytes are zero. (The old tool copied only
/// four of the twelve console serial characters, and this keeps that.)
pub fn make_key(console_serial: Option<&str>, motherboard_serial: Option<&str>) -> String {
    match make_key_bytes(console_serial, motherboard_serial) {
        None => String::new(),
        Some(key) => key.iter().map(|b| format!("{b:02X}")).collect(),
    }
}

/// The 16 key bytes, or `None` when either serial is not valid.
pub fn make_key_bytes(
    console_serial: Option<&str>,
    motherboard_serial: Option<&str>,
) -> Option<[u8; KEY_LENGTH]> {
    if !is_valid_console_serial(console_serial) || !is_valid_motherboard_serial(motherboard_serial)
    {
        return None;
    }

    let console = console_serial.unwrap();
    let motherboard = motherboard_serial.unwrap();
    let mut key = [0u8; KEY_LENGTH];

    for i in 0..8 {
        // C# Convert.ToByte(substring, 16); the validators guarantee hex.
        key[4 + i] = u8::from_str_radix(&motherboard[i * 2..i * 2 + 2], 16).ok()?;
    }

    for (i, c) in console.char_indices().take(4) {
        // C# (byte)consoleSerial[i]: the low byte of the character.
        key[12 + i] = (c as u32) as u8;
    }

    Some(key)
}

/// Read the serials out of the bytes of a keyvault file. Pure: no file access.
/// `None` data is the C# `null` array (reported as FileAccess).
pub fn read_keyvault(data: Option<&[u8]>) -> (KeyvaultImportResult, Option<KeyvaultInfo>) {
    let Some(data) = data else {
        return (KeyvaultImportResult::FileAccess, None);
    };

    if data.len() != KEYVAULT_SIZE_A && data.len() != KEYVAULT_SIZE_B {
        return (KeyvaultImportResult::BadSize, None);
    }

    let shift = if data.len() == KEYVAULT_SIZE_A {
        0
    } else {
        LARGE_FILE_SHIFT
    };

    // The region code is stored big endian.
    let at = GAME_REGION_OFFSET + shift;
    let region = ((data[at] as u16) << 8) | data[at + 1] as u16;

    if region != REGION_NTSC_U
        && region != REGION_PAL
        && region != REGION_NTSC_J
        && region != REGION_NTSC_K
    {
        return (KeyvaultImportResult::BadRegion, None);
    }

    let motherboard_serial = data[MOTHERBOARD_SERIAL_OFFSET + shift
        ..MOTHERBOARD_SERIAL_OFFSET + shift + MOTHERBOARD_SERIAL_SIZE]
        .iter()
        .map(|b| format!("{b:02X}"))
        .collect();

    // C# Encoding.UTF8.GetString: invalid bytes become U+FFFD, like
    // from_utf8_lossy.
    let console_serial = String::from_utf8_lossy(
        &data[CONSOLE_SERIAL_OFFSET + shift..CONSOLE_SERIAL_OFFSET + shift + CONSOLE_SERIAL_LENGTH],
    )
    .into_owned();

    (
        KeyvaultImportResult::Success,
        Some(KeyvaultInfo {
            console_serial,
            motherboard_serial,
            region_code: region,
        }),
    )
}

/// Read a keyvault file from disk. The size is checked before the content is
/// read, as the old tool did, so a wrong file (for example a large one) is not
/// read into memory.
pub fn import_from_file(path: Option<&str>) -> (KeyvaultImportResult, Option<KeyvaultInfo>) {
    let Some(path) = path else {
        return (KeyvaultImportResult::FileAccess, None);
    };

    let Ok(meta) = std::fs::metadata(path) else {
        return (KeyvaultImportResult::FileAccess, None);
    };

    if meta.len() as usize != KEYVAULT_SIZE_A && meta.len() as usize != KEYVAULT_SIZE_B {
        return (KeyvaultImportResult::BadSize, None);
    }

    let Ok(data) = std::fs::read(path) else {
        return (KeyvaultImportResult::FileAccess, None);
    };

    read_keyvault(Some(&data))
}

/// Message the old tool showed for a failed import, or `None` for Success.
/// The C# joins the message parts with `Environment.NewLine` ("\r\n" on
/// Windows, where the old tool ran); the Rust port uses "\n\n".
pub fn describe_failure(result: KeyvaultImportResult) -> Option<String> {
    match result {
        KeyvaultImportResult::FileAccess => {
            Some("Failed to access or read keyvault file.".to_string())
        }
        KeyvaultImportResult::BadSize => Some(
            "Selected file is not a valid keyvault file.\n\nInvalid size".to_string(),
        ),
        KeyvaultImportResult::BadRegion => Some(
            "Selected file is not a valid keyvault file.\n\nInvalid region. Supplied keyvault file must be decrypted"
                .to_string(),
        ),
        KeyvaultImportResult::Success => None,
    }
}

/// The text that "Save File" wrote: optional serial lines, a blank line, then
/// "XboxHDKey: <key>". The motherboard serial is shown in upper case. Returns
/// `None` when a serial or the key is not valid (the old Save button did
/// nothing in that case).
pub fn build_report(
    console_serial: Option<&str>,
    motherboard_serial: Option<&str>,
    include_serials: bool,
) -> Option<String> {
    let key = make_key(console_serial, motherboard_serial);
    if key.is_empty() {
        return None;
    }

    let mut output = String::new();
    if include_serials {
        // C# AppendLine: each line ends with a newline.
        output.push_str(&format!(
            "Console serial: {}\n",
            console_serial.unwrap_or_default()
        ));
        output.push_str(&format!(
            "Motherboard serial: {}\n",
            motherboard_serial.unwrap_or_default().to_uppercase()
        ));
        output.push('\n');
    }

    output.push_str(&format!("XboxHDKey: {key}"));
    Some(output)
}

/// Write the report as UTF-8 (with a BOM, as the old
/// StreamWriter(Encoding.UTF8) did). Returns `false`, and writes nothing,
/// when the path is blank or the serials are not valid.
pub fn save_report(
    path: &str,
    console_serial: Option<&str>,
    motherboard_serial: Option<&str>,
    include_serials: bool,
) -> bool {
    // C# string.IsNullOrWhiteSpace.
    if path.trim().is_empty() {
        return false;
    }

    let Some(report) = build_report(console_serial, motherboard_serial, include_serials) else {
        return false;
    };

    let Ok(mut file) = std::fs::File::create(Path::new(path)) else {
        return false;
    };
    let _ = file.write_all(&[0xEF, 0xBB, 0xBF]);
    file.write_all(report.as_bytes()).is_ok()
}

// ---------------------------------------------------------------------------
// Pure validators of the old XboxHDKey form (Forms/Tools/XBOX/XboxHDKey.cs)
// ---------------------------------------------------------------------------

/// Old XboxHDKey.cs IsNumeric: false for null/empty, otherwise every
/// character must be '0'..'9'.
pub fn is_numeric(value: Option<&str>) -> bool {
    let Some(value) = value else {
        return false;
    };
    if value.is_empty() {
        return false;
    }
    value.chars().all(|c| c.is_ascii_digit())
}

/// Old XboxHDKey.cs IsHexadecimal: false for null/empty, otherwise every
/// character must be a hex digit (either case).
pub fn is_hexadecimal(value: Option<&str>) -> bool {
    let Some(value) = value else {
        return false;
    };
    if value.is_empty() {
        return false;
    }
    value.chars().all(|c| c.is_ascii_hexdigit())
}

/// Pure rule (old XboxHDKey.cs): the console serial box is shown only for text
/// that is present and is not a 12-digit number. Empty text is not shown
/// (nothing was typed yet). Checked by ToolRules.XboxSerialBox.*
/// (Tests/SelfCheck/ToolRuleChecks.cs).
pub fn should_show_console_serial_box(text: Option<&str>) -> bool {
    match text {
        Some(text) => !text.is_empty() && !(text.chars().count() == 12 && is_numeric(Some(text))),
        None => false,
    }
}

/// Pure rule (old XboxHDKey.cs): the motherboard serial box is shown only for
/// text that is present and is not a 16-character hexadecimal string.
pub fn should_show_motherboard_serial_box(text: Option<&str>) -> bool {
    match text {
        Some(text) => {
            !text.is_empty() && !(text.chars().count() == 16 && is_hexadecimal(Some(text)))
        }
        None => false,
    }
}
