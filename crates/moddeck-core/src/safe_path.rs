//! Safe path arithmetic (Rust port of `src/ModDeck Mono/Io/SafePath.cs`).
//!
//! Keeps paths built from remote names (mods, trainers, saves, packages) and
//! archive entry names inside the folder they belong to. Pure path arithmetic:
//! nothing is created, read or deleted except [`extract_archive`], which
//! writes files only under its target folder.
//!
//! Port note: this is the Linux/Mono behavior exactly. On this runtime
//! `Path.GetInvalidFileNameChars()` is `{'\0', '/'}` (verified against the
//! installed Mono 6.12), the path comparison is ordinal, and `Canonical`
//! is a lexical absolutize-and-normalize (`Path.GetFullPath` does not
//! resolve symlinks either).

use std::collections::HashSet;
use std::path::{Path, PathBuf};

/// Port of `UnsafePathException`: the message names at most one offending
/// segment and never the full path.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct UnsafePathError(pub String);

impl std::fmt::Display for UnsafePathError {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        write!(f, "{}", self.0)
    }
}
impl std::error::Error for UnsafePathError {}
pub type PathResult<T> = Result<T, UnsafePathError>;

const MAX_SEGMENT_IN_MESSAGE: usize = 64;

/// The most entries a zip archive may hold before anything is extracted (D-104).
pub const MAX_ARCHIVE_ENTRIES: usize = 100_000;

/// The most uncompressed bytes a zip archive may expand to, 32 GiB (D-104).
pub const MAX_ARCHIVE_UNCOMPRESSED_BYTES: i64 = 32 * 1024 * 1024 * 1024;

fn device_names() -> HashSet<&'static str> {
    HashSet::from([
        "CON",
        "PRN",
        "AUX",
        "NUL",
        "COM1",
        "COM2",
        "COM3",
        "COM4",
        "COM5",
        "COM6",
        "COM7",
        "COM8",
        "COM9",
        "LPT1",
        "LPT2",
        "LPT3",
        "LPT4",
        "LPT5",
        "LPT6",
        "LPT7",
        "LPT8",
        "LPT9",
        // D-06: the console device names and the superscript COM/LPT names.
        "CONIN$",
        "CONOUT$",
        "COM\u{B9}",
        "COM\u{B2}",
        "COM\u{B3}",
        "LPT\u{B9}",
        "LPT\u{B2}",
        "LPT\u{B3}",
    ])
}

/// Linux `Path.GetInvalidFileNameChars()` on this runtime (verified against
/// Mono 6.12): NUL and the directory separator.
fn is_invalid_file_char(c: char) -> bool {
    c == '\0' || c == '/'
}

// ---- Canonicalization (C# `Canonical`) ----

/// Full path with no trailing separator, unless it is a file system root.
/// Lexically absolutizes against the current directory and collapses
/// `.`/`..` — what `Path.GetFullPath` does without touching the file system.
pub fn canonical(path: &str) -> PathResult<PathBuf> {
    if path.trim().is_empty() {
        return Err(UnsafePathError("The path is empty.".to_string()));
    }

    let absolute = if Path::new(path).is_absolute() {
        PathBuf::from(path)
    } else {
        std::env::current_dir().unwrap_or_default().join(path)
    };

    // Windows keeps the drive (or UNC) prefix; dropping it made two paths on
    // different drives compare equal after canonicalization, letting
    // containment checks pass across volumes.
    let mut prefix = String::new();
    let mut parts: Vec<String> = Vec::new();
    for component in absolute.components() {
        match component {
            std::path::Component::Normal(part) => {
                parts.push(part.to_string_lossy().to_string());
            }
            std::path::Component::CurDir => {}
            std::path::Component::ParentDir => {
                // A ".." that climbs past the root keeps its lexical meaning
                // above the root, as GetFullPath does for rooted inputs.
                if parts.pop().is_none() {
                    parts.push("..".to_string());
                }
            }
            std::path::Component::RootDir => {}
            std::path::Component::Prefix(prefix_component) => {
                prefix = prefix_component.as_os_str().to_string_lossy().to_string();
            }
        }
    }

    // Rebuild as text with `/` separators — `PathBuf::push` would emit `\`
    // after the first component on Windows, and mixed separators broke the
    // equality comparisons. `std::path` accepts `/` on Windows natively.
    let base = if prefix.is_empty() {
        "/".to_string()
    } else {
        format!("{}/", prefix.trim_end_matches(['/', '\\']))
    };
    if parts.is_empty() {
        return Ok(PathBuf::from(base));
    }
    // A trailing separator in the input (including a trailing `\`, which Unix
    // keeps inside the last component but GetFullPath trims) is dropped.
    let text = format!("{base}{}", parts.join("/"));
    let trimmed = text.trim_end_matches(['/', '\\']);
    if trimmed.is_empty() {
        Ok(PathBuf::from(base))
    } else {
        Ok(PathBuf::from(trimmed))
    }
}

/// True when canonicalPath is a proper descendant of canonicalRoot.
fn is_inside(canonical_root: &Path, canonical_path: &Path) -> bool {
    if canonical_path == canonical_root {
        return false;
    }
    canonical_path.starts_with(canonical_root)
}

// ---- Segment checks (C# `SegmentProblem`) ----

/// Returns why a single name is unsafe, or `None` when it is safe. Never throws.
pub fn segment_problem(segment: Option<&str>) -> Option<String> {
    let Some(segment) = segment else {
        return Some("the name is empty".to_string());
    };

    if segment.trim().is_empty() {
        return Some("the name is empty".to_string());
    }

    if segment.trim_matches(['.', ' ']).is_empty() {
        return Some("the name has only dots and spaces".to_string());
    }

    if segment.contains(['/', '\\', ':'])
        || segment
            .chars()
            .any(|c| is_invalid_file_char(c) || (c as u32) < 32)
    {
        if segment.chars().any(|c| (c as u32) < 32 && c != '\0') {
            return Some("the name contains a control character".to_string());
        }
        return Some(
            "the name contains a separator, a colon or a character a file name cannot hold"
                .to_string(),
        );
    }

    let stem = segment
        .split('.')
        .next()
        .unwrap_or(segment)
        .trim_matches(' ');
    // Device names compare without case: "con", "Nul" and "aux.txt" are the
    // same reserved names on Windows as their upper-case spellings.
    if device_names().contains(stem.to_ascii_uppercase().as_str()) {
        return Some("the name is a reserved Windows device name".to_string());
    }

    None
}

/// The segment as it may appear in a message: shortened, control chars as '?'.
fn quote(segment: &str) -> String {
    let shown: String = segment.chars().take(MAX_SEGMENT_IN_MESSAGE).collect();
    let mut text = String::with_capacity(shown.len() + 2);
    text.push('\'');
    for c in shown.chars() {
        text.push(if (c as u32) < 32 { '?' } else { c });
    }
    if segment.chars().count() > MAX_SEGMENT_IN_MESSAGE {
        text.push_str("...");
    }
    text.push('\'');
    text
}

fn throw_if_unsafe_segment(segment: Option<&str>) -> PathResult<()> {
    match segment_problem(segment) {
        None => Ok(()),
        Some(problem) => {
            let named = match segment {
                Some(s) if !s.trim().is_empty() => format!(" {}", quote(s)),
                _ => String::new(),
            };
            Err(UnsafePathError(format!(
                "Unsafe path segment{named}: {problem}."
            )))
        }
    }
}

// ---- Public API ----

/// Join names under a root folder and return the full path, with no trailing
/// separator. Each name is checked first, and the joined result must lie
/// strictly inside the root.
pub fn child_path(root: &str, segments: &[&str]) -> PathResult<PathBuf> {
    let canonical_root = canonical(root).map_err(|e| UnsafePathError(format!("root: {}", e.0)))?;

    if segments.is_empty() {
        return Err(UnsafePathError("No path segments were given.".to_string()));
    }

    let mut current = canonical_root.clone();
    for segment in segments {
        throw_if_unsafe_segment(Some(segment))?;
        current.push(segment);
    }

    let full = canonical(&current.to_string_lossy()).map_err(|e| UnsafePathError(e.0))?;
    if !is_inside(&canonical_root, &full) {
        return Err(UnsafePathError(
            "The path would leave the allowed folder.".to_string(),
        ));
    }

    Ok(full)
}

/// Whether a single name is safe to use as one folder or file name. Never throws.
pub fn is_safe_child_name(name: Option<&str>) -> bool {
    segment_problem(name).is_none()
}

/// Whether a path may be handed to the shell (Explorer, xdg-open): an absolute
/// path of at most 4096 characters with no control character and no double
/// quote. Path arithmetic only; never throws.
pub fn is_safe_shell_path(path: Option<&str>) -> bool {
    let Some(path) = path else {
        return false;
    };
    if path.trim().is_empty() || path.len() > 4096 || !Path::new(path).is_absolute() {
        return false;
    }
    !path.chars().any(|c| (c as u32) < 32 || c == '"')
}

/// Clean a remote name so that [`child_path`] accepts it. Removes separators,
/// colons, control characters and the characters a file name cannot hold on
/// this runtime. Dots are kept, so a dot-only name is still refused later.
pub fn clean_segment(name: Option<&str>) -> String {
    let Some(name) = name else {
        return String::new();
    };
    name.chars()
        .filter(|c| {
            !(c.is_control() || *c == '/' || *c == '\\' || *c == ':' || is_invalid_file_char(*c))
        })
        .collect()
}

/// Check that a path lies strictly inside a root folder and return its full
/// form. Use it on a path that is already built, before it is written to or
/// deleted.
pub fn ensure_under_root(root: &str, path: &str) -> PathResult<PathBuf> {
    let canonical_root = canonical(root).map_err(|e| UnsafePathError(format!("root: {}", e.0)))?;
    let canonical_path = canonical(path).map_err(|e| UnsafePathError(e.0))?;
    if !is_inside(&canonical_root, &canonical_path) {
        return Err(UnsafePathError(
            "The path is not inside the allowed folder.".to_string(),
        ));
    }
    Ok(canonical_path)
}

fn is_drive_letter(part: &str) -> bool {
    let bytes = part.as_bytes();
    bytes.len() == 2
        && bytes[1] == b':'
        && (bytes[0].is_ascii_uppercase() || bytes[0].is_ascii_lowercase())
}

/// The full path of an archive entry under a target folder. Both kinds of
/// slash are accepted and a trailing slash (a folder entry) is removed.
/// Refused: a rooted name, a drive-letter name, and any segment that is
/// empty, dot-only or otherwise unsafe.
pub fn safe_entry_path(target_dir: &str, entry_name: &str) -> PathResult<PathBuf> {
    let canonical_target =
        canonical(target_dir).map_err(|e| UnsafePathError(format!("targetDir: {}", e.0)))?;

    let normalized = entry_name.replace('\\', "/");
    if normalized.is_empty() {
        return Err(UnsafePathError(
            "The archive entry has no name.".to_string(),
        ));
    }
    if normalized.starts_with('/') {
        return Err(UnsafePathError(
            "The archive entry name is rooted (it starts with a separator).".to_string(),
        ));
    }

    let normalized = normalized.trim_end_matches('/').to_string();
    let parts: Vec<&str> = normalized.split('/').collect();
    if is_drive_letter(parts[0]) {
        return Err(UnsafePathError(format!(
            "The archive entry name starts with a drive letter, in segment {}.",
            quote(parts[0])
        )));
    }

    let mut current = canonical_target.clone();
    for part in &parts {
        throw_if_unsafe_segment(Some(part))?;
        current.push(part);
    }

    let full = canonical(&current.to_string_lossy()).map_err(|e| UnsafePathError(e.0))?;
    if !is_inside(&canonical_target, &full) {
        return Err(UnsafePathError(
            "The archive entry would leave the target folder.".to_string(),
        ));
    }

    Ok(full)
}

/// Whether a folder may be deleted recursively. Refused: the root itself, a
/// parent of the root, anything outside the root, a file system root, the
/// user's home folder, and a parent of the home folder. When the home folder
/// cannot be found, every path is refused. Never throws.
pub fn is_safe_to_delete_directory(root: &str, path: &str, home: Option<&str>) -> bool {
    let Ok(canonical_root) = canonical(root) else {
        return false;
    };
    let Ok(canonical_path) = canonical(path) else {
        return false;
    };

    // The file system root of the path itself. `canonical()` guarantees roots
    // keep their trailing separator ("/" on Unix, "C:/"/"//server/share/" on
    // Windows) and non-roots never do.
    let path_text = canonical_path.to_string_lossy();
    if path_text == "/" || (path_text.ends_with('/') && path_text.len() > 1) {
        return false;
    }

    if canonical_path == canonical_root || is_inside(&canonical_path, &canonical_root) {
        return false;
    }
    if !is_inside(&canonical_root, &canonical_path) {
        return false;
    }

    let Some(home) = home else {
        return false;
    };
    if home.trim().is_empty() {
        return false;
    }
    let Ok(canonical_home) = canonical(home) else {
        return false;
    };
    canonical_path != canonical_home && !is_inside(&canonical_path, &canonical_home)
}

/// The home folder for [`is_safe_to_delete_directory`] (C# reads the user
/// profile folder from the environment). Windows exposes the profile path via
/// `USERPROFILE`; Unix via `HOME`. The other is honored as a fallback so a
/// missing variable on one platform does not disable every safety check.
pub fn user_profile_folder() -> Option<String> {
    #[cfg(target_os = "windows")]
    let (primary, fallback) = ("USERPROFILE", "HOME");
    #[cfg(not(target_os = "windows"))]
    let (primary, fallback) = ("HOME", "USERPROFILE");

    std::env::var(primary)
        .ok()
        .filter(|h| !h.trim().is_empty())
        .or_else(|| {
            std::env::var(fallback)
                .ok()
                .filter(|h| !h.trim().is_empty())
        })
}

#[cfg(test)]
mod windows_canonical_tests {
    #[cfg(windows)]
    use super::*;

    /// Drive letters survive canonicalization, so paths on different drives
    /// never compare equal and drive roots are detected as roots.
    #[cfg(windows)]
    #[test]
    fn canonical_keeps_the_drive_prefix() {
        assert_eq!(
            canonical(r"C:\Users\A\Downloads")
                .unwrap()
                .to_string_lossy(),
            "C:/Users/A/Downloads"
        );
        assert_eq!(canonical(r"C:\").unwrap().to_string_lossy(), "C:/");
        assert_eq!(canonical(r"C:").unwrap().to_string_lossy(), "C:/");
        assert_ne!(
            canonical(r"C:\Users\A\Downloads").unwrap(),
            canonical(r"D:\Users\A\Downloads").unwrap()
        );
        // A ".." at a drive root stays inside the drive.
        assert_eq!(
            canonical(r"C:\Users\A\..\B").unwrap().to_string_lossy(),
            "C:/Users/B"
        );
    }

    #[cfg(windows)]
    #[test]
    fn drive_roots_are_never_deletable() {
        assert!(!is_safe_to_delete_directory("C:/Users/A", "C:/", None));
        assert!(!is_safe_to_delete_directory("C:/Users/A", "C:", None));
        // A missing home refuses everything (fail-closed).
        assert!(!is_safe_to_delete_directory(
            "C:/Users/A",
            "C:/Users/A/Downloads/archives",
            None
        ));
        // With a home that is neither the folder nor above it, a folder under
        // the root is deletable.
        assert!(is_safe_to_delete_directory(
            "C:/Users/A",
            "C:/Users/A/Downloads/archives",
            Some("C:/Users/B")
        ));
    }
}

/// Returns why an archive is refused for its size, or `None` when it is within
/// the limits. The reason states the limit only.
pub fn archive_limit_problem(
    entry_count: usize,
    declared_uncompressed_bytes: i64,
) -> Option<String> {
    if entry_count > MAX_ARCHIVE_ENTRIES {
        return Some("the archive has more than 100,000 entries".to_string());
    }
    if declared_uncompressed_bytes > MAX_ARCHIVE_UNCOMPRESSED_BYTES {
        return Some("the archive would expand to more than 32 GiB".to_string());
    }
    None
}

/// Extract a zip archive into a folder. Entry count, declared size and every
/// entry name are checked before the first file is written, so a refused
/// archive or a bad entry writes nothing. Bytes actually written are counted
/// too, so an archive whose declared sizes lie is stopped at 32 GiB. Existing
/// files are not overwritten. Entries are written as regular files; no links.
pub fn extract_archive(archive_file: &Path, target_dir: &str) -> PathResult<()> {
    let file = std::fs::File::open(archive_file)
        .map_err(|e| UnsafePathError(format!("opening the archive failed: {e}")))?;
    let mut archive = zip::ZipArchive::new(file)
        .map_err(|e| UnsafePathError(format!("reading the archive failed: {e}")))?;

    let mut declared: i64 = 0;
    for i in 0..archive.len() {
        let entry = archive
            .by_index_raw(i)
            .map_err(|e| UnsafePathError(format!("reading the archive failed: {e}")))?;
        if declared > MAX_ARCHIVE_UNCOMPRESSED_BYTES - entry.size() as i64 {
            declared = MAX_ARCHIVE_UNCOMPRESSED_BYTES + 1;
            break;
        }
        declared += entry.size() as i64;
    }

    if let Some(limit) = archive_limit_problem(archive.len(), declared) {
        return Err(UnsafePathError(format!(
            "The archive was refused: {limit}."
        )));
    }

    // Every entry name is resolved before the first file is written.
    let mut destinations: Vec<(usize, PathBuf)> = Vec::with_capacity(archive.len());
    for i in 0..archive.len() {
        let entry = archive
            .by_index_raw(i)
            .map_err(|e| UnsafePathError(format!("reading the archive failed: {e}")))?;
        let destination = safe_entry_path(target_dir, entry.name())?;
        destinations.push((i, destination));
    }

    std::fs::create_dir_all(target_dir)
        .map_err(|e| UnsafePathError(format!("creating the target folder failed: {e}")))?;

    let mut written: i64 = 0;
    for (i, destination) in destinations {
        let mut entry = archive
            .by_index(i)
            .map_err(|e| UnsafePathError(format!("reading the archive failed: {e}")))?;
        let name = entry.name().to_string();
        if name.ends_with('/') || name.ends_with('\\') {
            std::fs::create_dir_all(&destination)
                .map_err(|e| UnsafePathError(format!("creating a folder failed: {e}")))?;
        } else {
            if let Some(parent) = destination.parent() {
                std::fs::create_dir_all(parent)
                    .map_err(|e| UnsafePathError(format!("creating a folder failed: {e}")))?;
            }
            // CreateNew: existing files are not overwritten.
            let mut out = std::fs::OpenOptions::new()
                .create_new(true)
                .write(true)
                .open(&destination)
                .map_err(|e| {
                    UnsafePathError(format!(
                        "a file already exists or could not be created: {e}"
                    ))
                })?;
            std::io::copy(&mut entry, &mut out)
                .map_err(|e| UnsafePathError(format!("extracting an entry failed: {e}")))?;
            written += entry.size() as i64;
            if written > MAX_ARCHIVE_UNCOMPRESSED_BYTES {
                return Err(UnsafePathError(
                    "The archive was refused: the archive expands to more than 32 GiB.".to_string(),
                ));
            }
        }
    }

    Ok(())
}

#[cfg(test)]
mod canonical_tests {
    use super::*;

    #[test]
    fn trailing_separators_are_trimmed_except_root() {
        // Absolute Unix-style expectations only hold on Unix: on Windows a
        // leading "/" is relative and resolves against the (drive-specific)
        // current directory, and backslash-separated inputs keep the drive
        // prefix.
        if !cfg!(windows) {
            assert_eq!(
                canonical("/home/alyx/x/").unwrap().to_string_lossy(),
                "/home/alyx/x"
            );
            assert_eq!(
                canonical("/home/alyx/x\\").unwrap().to_string_lossy(),
                "/home/alyx/x"
            );
        }
        // On Windows a leading "/" is drive-relative: GetFullPath resolves it
        // to the current drive's root ("D:/"), never the Unix root.
        if cfg!(windows) {
            let root = canonical("/").unwrap().to_string_lossy().to_string();
            assert_eq!(root.len(), 3, "drive root with separator: {root}");
            assert!(root.ends_with('/'));
            assert!(root.as_bytes()[1] == b':');
        } else {
            assert_eq!(canonical("/").unwrap().to_string_lossy(), "/");
        }
    }

    #[test]
    fn dot_dot_is_resolved_lexically() {
        if !cfg!(windows) {
            assert_eq!(
                canonical("/home/alyx/x/../y").unwrap().to_string_lossy(),
                "/home/alyx/y"
            );
            assert_eq!(
                canonical("/home/alyx/./y").unwrap().to_string_lossy(),
                "/home/alyx/y"
            );
        } else {
            assert_eq!(
                canonical(r"C:\Users\A\x\..\y").unwrap().to_string_lossy(),
                "C:/Users/A/y"
            );
            assert_eq!(
                canonical(r"C:\Users\A\.\y").unwrap().to_string_lossy(),
                "C:/Users/A/y"
            );
        }
    }

    #[test]
    fn empty_path_is_rejected() {
        assert!(canonical("").is_err());
        assert!(canonical("   ").is_err());
    }
}
