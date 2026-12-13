//! Pure builders for the webMAN mount requests of the three game kinds (Rust
//! port of `src/ModDeck Mono/Services/WebManMountUrls.cs`). The old app sent
//! "mount_ps3/" followed by the console path of the game picked from the list
//! (old WebManExtensions.cs:218-221, called from old MainWindow.cs:927, :956
//! and :985). This module keeps that request shape, but it:
//!
//! - takes the host from the profile address only;
//! - accepts only a path inside the game library of the kind
//!   ([`crate::console_paths`], internal drive or a USB port);
//! - names exactly one game (one path segment, not "." or "..");
//! - refuses control characters and backslashes;
//! - percent-encodes every segment of the path.
//!
//! No I/O, no UI, no network. Nothing here sends a request. Unverified: needs
//! hardware. Whether webMAN accepts the double slash the old app sent
//! ("mount_ps3//dev_hdd0/...") is not checked here.

use crate::console_paths::{self, GAMES_BD, GAMES_BD_ALT, GAMES_ISO, GAMES_PSN};

/// The three mount kinds. Each has its own library folders.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum GameKind {
    /// Blu-ray folders: GAMES and GAMEZ (old FtpExtensions.cs:474,
    /// GetGamesBdAsync).
    Bd,
    /// ISO files: PS3ISO (old FtpExtensions.cs:504, GetGamesIsoAsync).
    Iso,
    /// PSN folders: GAMEI (old FtpExtensions.cs:533, GetGamesPsnAsync).
    Psn,
}

/// Builds the host and the webMAN command for one mount. `Err` carries the
/// reason when the profile address or the console path is refused. Nothing is
/// sent.
///
/// - `profile_address` is the profile address exactly as stored: a host name
///   or IPv4 address, optionally with ":port".
/// - `console_path` is the game path as listed over FTP, for example
///   "/dev_hdd0/GAMES/Name".
/// - On success returns `(host, command)`, the command for example
///   "mount_ps3//dev_hdd0/GAMES/Name".
pub fn try_build_mount(
    kind: GameKind,
    profile_address: Option<&str>,
    console_path: Option<&str>,
) -> Result<(String, String), String> {
    try_build_host(profile_address)?;
    let command = try_build_command(kind, console_path)?;
    Ok((profile_address.unwrap_or_default().to_string(), command))
}

/// Checks a profile address: a host name or IPv4 address (letters, digits,
/// '.', '-'), optionally followed by one ':' and a port from 1 to 65535.
/// Anything else is refused: a scheme, a path, a query, a user part, spaces,
/// control characters and IPv6 literals.
pub fn try_build_host(profile_address: Option<&str>) -> Result<(), String> {
    let Some(address) = profile_address.filter(|a| !a.is_empty()) else {
        return Err("No console address is set.".to_string());
    };

    let colon = address.find(':');
    let host_part = match colon {
        Some(index) => &address[..index],
        None => address,
    };

    if host_part.is_empty() || !is_host_characters(host_part) {
        return Err("The console address is not a host name or an IP address.".to_string());
    }

    if let Some(index) = colon
        && !is_port(&address[index + 1..])
    {
        return Err(
            "The console address has a port that is not a number from 1 to 65535.".to_string(),
        );
    }

    Ok(())
}

/// Builds the webMAN command for one game path. The path must start with "/",
/// lie inside a library folder of the kind, and name exactly one game. Every
/// segment is percent-encoded, and the leading slash is kept, so the result
/// has the old app's shape: "mount_ps3/" followed by the encoded path.
pub fn try_build_command(kind: GameKind, console_path: Option<&str>) -> Result<String, String> {
    let Some(console_path) = console_path.filter(|p| !p.is_empty()) else {
        return Err("No game path was given.".to_string());
    };

    if !console_path.starts_with('/') {
        return Err("The game path must start with a slash.".to_string());
    }

    if has_control_character(console_path) || console_path.contains('\\') {
        return Err("The game path has a control character or a backslash.".to_string());
    }

    let name = name_in_library(kind, console_path);
    let Some(name) = name else {
        return Err("The game path is not in the game library for this kind.".to_string());
    };

    if name.is_empty() || name == "." || name == ".." || name.contains('/') {
        return Err("The game path must name exactly one game.".to_string());
    }

    Ok(format!("mount_ps3/{}", encode_path(console_path)))
}

/// Returns the part after the library folder when the path is inside one, or
/// `None`. Library roots are the internal drive and each USB port
/// ([`console_paths::device_roots`]), as the old FtpExtensions did.
fn name_in_library(kind: GameKind, console_path: &str) -> Option<&str> {
    for root in console_paths::device_roots(true) {
        for folder in folders_for(kind) {
            let library = console_paths::library(root.as_deref(), folder);
            if let Some(rest) = console_path.strip_prefix(&library) {
                return Some(rest);
            }
        }
    }
    None
}

fn folders_for(kind: GameKind) -> [&'static str; 2] {
    match kind {
        // Pad the single-folder kinds with a folder no path uses twice: the
        // C# arrays have different lengths.
        GameKind::Bd => [GAMES_BD, GAMES_BD_ALT],
        GameKind::Iso => [GAMES_ISO, GAMES_ISO],
        GameKind::Psn => [GAMES_PSN, GAMES_PSN],
    }
}

/// Encodes each segment of the path and keeps the separators. The leading
/// slash gives an empty first segment, so "/dev_hdd0/GAMES/a b" becomes
/// "/dev_hdd0/GAMES/a%20b".
fn encode_path(console_path: &str) -> String {
    console_path
        .split('/')
        .map(escape_data_string)
        .collect::<Vec<_>>()
        .join("/")
}

/// `Uri.EscapeDataString`: every byte except the unreserved ASCII set
/// (A-Z a-z 0-9 - . _ ~) is percent-encoded, uppercase hex, UTF-8 bytes.
pub(crate) fn escape_data_string(text: &str) -> String {
    let mut out = String::with_capacity(text.len());
    for &byte in text.as_bytes() {
        match byte {
            b'A'..=b'Z' | b'a'..=b'z' | b'0'..=b'9' | b'-' | b'.' | b'_' | b'~' => {
                out.push(byte as char)
            }
            _ => out.push_str(&format!("%{byte:02X}")),
        }
    }
    out
}

fn has_control_character(text: &str) -> bool {
    text.chars().any(|c| c < ' ' || c == '\u{7F}')
}

fn is_host_characters(text: &str) -> bool {
    text.chars()
        .all(|c| c.is_ascii_alphanumeric() || c == '.' || c == '-')
}

fn is_port(text: &str) -> bool {
    if text.is_empty() || text.len() > 5 {
        return false;
    }

    let mut value: u32 = 0;
    for c in text.chars() {
        if !c.is_ascii_digit() {
            return false;
        }
        value = value * 10 + (c as u32 - '0' as u32);
    }

    (1..=65535).contains(&value)
}
