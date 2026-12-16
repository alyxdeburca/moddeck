//! Archive extraction and validation (port of `BlankNameArchiveChecks` and
//! `ModDeckUpdater` / transfer archive safety rules).
//!
//! Enforces:
//! - Blank/whitespace-only entry names are rejected.
//! - Zip-slip path traversal (`..`, absolute paths, drive prefixes, NUL bytes) is rejected.
//! - Entry count and total decompressed byte ceilings prevent zip bombs.

use std::fs::{self, File};
use std::io::{self, Read};
use std::path::{Component, Path, PathBuf};

use anyhow::{Context, Result, bail};

/// Default ceiling on entries in a single archive (matches `ModDeckUpdater.MaxArchiveEntries`).
pub const DEFAULT_MAX_ENTRIES: usize = 5_000;
/// Default ceiling on total extracted bytes (512 MiB).
pub const DEFAULT_MAX_EXTRACTED_BYTES: u64 = 512 * 1024 * 1024;

/// Constraints applied during safe archive extraction.
#[derive(Debug, Clone, Copy)]
pub struct ExtractLimits {
    pub max_entries: usize,
    pub max_extracted_bytes: u64,
}

impl Default for ExtractLimits {
    fn default() -> Self {
        Self {
            max_entries: DEFAULT_MAX_ENTRIES,
            max_extracted_bytes: DEFAULT_MAX_EXTRACTED_BYTES,
        }
    }
}

/// Result summary of extracting an archive safely into a destination folder.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct ExtractReport {
    pub files: Vec<PathBuf>,
    pub total_bytes: u64,
}

/// Validates and normalizes a single archive entry name to a safe relative path.
///
/// Rejects:
/// - empty or whitespace-only names (`BlankNameArchiveChecks`)
/// - NUL characters
/// - absolute paths (`/etc/passwd`, `\windows\...`, `C:\...`)
/// - parent directory traversal (`..`, and the Windows-normalized forms `.. `
///   and `...`, which Win32 strips to `..`)
/// - empty path segments after stripping trailing directory slashes
/// - Windows reserved device names (`CON`, `NUL`, `COM1`, ...), in any letter
///   case and with or without an extension
/// - colons in any segment beyond the drive-prefix check (alternate data
///   streams like `file.txt:stream`)
///
/// The segment rules are `safe_path::segment_problem`'s, so both extractors
/// enforce the same Windows-aware name checks.
pub fn sanitize_archive_entry_name(raw_name: &str) -> Result<PathBuf> {
    if raw_name.trim().is_empty() {
        bail!("archive contains an entry with a blank name");
    }
    if raw_name.contains('\0') {
        bail!("archive entry name contains a NUL byte");
    }

    let normalized = raw_name.replace('\\', "/");
    if normalized.starts_with('/') {
        bail!("archive entry uses an absolute path: {raw_name}");
    }
    if normalized.len() >= 2 && normalized.as_bytes()[1] == b':' {
        bail!("archive entry uses a Windows drive prefix: {raw_name}");
    }

    let trimmed = normalized.trim_end_matches('/');
    if trimmed.trim().is_empty() {
        bail!("archive entry resolves to a blank path: {raw_name}");
    }

    let mut clean = PathBuf::new();
    for part in trimmed.split('/') {
        if part.is_empty() || part == "." {
            continue;
        }
        if part == ".." {
            bail!("archive entry attempts directory traversal: {raw_name}");
        }
        // Windows strips trailing dots and spaces from every path component,
        // so segments like ".. ", "..." or "con." normalize to traversal or
        // reserved device names there. `safe_path::segment_problem` already
        // refuses dot/space-only names, separators, colons (alternate data
        // streams), control characters and device names — this sanitizer
        // applies the same rules to every segment.
        if let Some(problem) = crate::safe_path::segment_problem(Some(part)) {
            bail!("archive entry has an unsafe segment ({problem}): {raw_name}");
        }
        clean.push(part);
    }

    if clean.as_os_str().is_empty() {
        bail!("archive entry resolves to an empty relative path: {raw_name}");
    }
    for comp in clean.components() {
        match comp {
            Component::Normal(_) => {}
            _ => bail!("archive entry has a disallowed path component: {raw_name}"),
        }
    }

    Ok(clean)
}

/// Lists validated entry names inside a `.zip` file without extracting it.
pub fn list_zip_entries(archive_path: &Path) -> Result<Vec<PathBuf>> {
    let file = File::open(archive_path)
        .with_context(|| format!("opening archive {}", archive_path.display()))?;
    let mut zip = zip::ZipArchive::new(file)
        .with_context(|| format!("reading zip directory of {}", archive_path.display()))?;

    let mut out = Vec::with_capacity(zip.len());
    for i in 0..zip.len() {
        let entry = zip.by_index(i)?;
        let rel = sanitize_archive_entry_name(entry.name())?;
        if !entry.is_dir() {
            out.push(rel);
        }
    }
    Ok(out)
}

/// Extracts a `.zip` file safely into `dest_dir`, enforcing blank-name,
/// zip-slip, entry count, and decompressed-byte ceilings.
pub fn extract_zip_safely(
    archive_path: &Path,
    dest_dir: &Path,
    limits: ExtractLimits,
) -> Result<ExtractReport> {
    let file = File::open(archive_path)
        .with_context(|| format!("opening archive {}", archive_path.display()))?;
    let mut zip = zip::ZipArchive::new(file)
        .with_context(|| format!("opening zip archive {}", archive_path.display()))?;

    if zip.len() > limits.max_entries {
        bail!(
            "archive has {} entries, exceeding limit of {}",
            zip.len(),
            limits.max_entries
        );
    }

    fs::create_dir_all(dest_dir)
        .with_context(|| format!("creating extraction directory {}", dest_dir.display()))?;
    let canon_dest = fs::canonicalize(dest_dir)?;

    let mut extracted_files = Vec::new();
    let mut total_bytes: u64 = 0;

    for i in 0..zip.len() {
        let entry = zip.by_index(i)?;
        let raw_name = entry.name().to_string();
        let is_dir = entry.is_dir() || raw_name.ends_with('/') || raw_name.ends_with('\\');
        let rel = sanitize_archive_entry_name(&raw_name)?;
        let target = canon_dest.join(&rel);

        if !target.starts_with(&canon_dest) {
            bail!("archive entry escapes destination root: {raw_name}");
        }

        if is_dir {
            fs::create_dir_all(&target)?;
            continue;
        }

        if let Some(parent) = target.parent() {
            fs::create_dir_all(parent)?;
        }

        let remaining = limits.max_extracted_bytes.saturating_sub(total_bytes);
        let mut limited = entry.take(remaining.saturating_add(1));
        let mut out = File::create(&target)
            .with_context(|| format!("creating extracted file {}", target.display()))?;
        let copied = io::copy(&mut limited, &mut out)?;
        if copied > remaining {
            let _ = fs::remove_file(&target);
            bail!(
                "archive decompressed size exceeds limit of {} bytes",
                limits.max_extracted_bytes
            );
        }
        total_bytes += copied;
        extracted_files.push(target);
    }

    Ok(ExtractReport {
        files: extracted_files,
        total_bytes,
    })
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::io::Write;
    use zip::write::SimpleFileOptions;

    fn make_zip(entries: &[(&str, &[u8])]) -> (PathBuf, PathBuf) {
        let base = std::env::temp_dir().join(format!(
            "moddeck-archive-test-{}-{}",
            std::process::id(),
            jiff::Timestamp::now().as_nanosecond()
        ));
        fs::create_dir_all(&base).unwrap();
        let zip_path = base.join("sample.zip");
        let file = File::create(&zip_path).unwrap();
        let mut w = zip::ZipWriter::new(file);
        for (name, data) in entries {
            w.start_file(*name, SimpleFileOptions::default()).unwrap();
            w.write_all(data).unwrap();
        }
        w.finish().unwrap();
        (base, zip_path)
    }

    #[test]
    fn rejects_blank_and_traversal_entry_names() {
        assert!(sanitize_archive_entry_name("").is_err());
        assert!(sanitize_archive_entry_name("   ").is_err());
        assert!(sanitize_archive_entry_name("dir/   /file.bin").is_err());
        assert!(sanitize_archive_entry_name("../evil.bin").is_err());
        assert!(sanitize_archive_entry_name("a/../../evil.bin").is_err());
        assert!(sanitize_archive_entry_name("/etc/passwd").is_err());
        assert!(sanitize_archive_entry_name(r"C:\Windows\evil.dll").is_err());
        assert!(sanitize_archive_entry_name("ok\0bad").is_err());

        assert_eq!(
            sanitize_archive_entry_name(r"USRDIR\mod\EBOOT.BIN").unwrap(),
            PathBuf::from("USRDIR/mod/EBOOT.BIN")
        );
    }

    #[test]
    fn rejects_windows_normalized_and_device_name_segments() {
        // Windows strips trailing dots and spaces from a component, so these
        // all normalize to `..` (zip-slip) there.
        assert!(sanitize_archive_entry_name("dir/.. /evil.bin").is_err());
        assert!(sanitize_archive_entry_name("dir/../evil.bin").is_err());
        assert!(sanitize_archive_entry_name("dir/.../evil.bin").is_err());
        assert!(sanitize_archive_entry_name("dir/. ./evil.bin").is_err());

        // Reserved device names, in any letter case, with or without an
        // extension.
        assert!(sanitize_archive_entry_name("CON.txt").is_err());
        assert!(sanitize_archive_entry_name("con").is_err());
        assert!(sanitize_archive_entry_name("mod/Nul").is_err());
        assert!(sanitize_archive_entry_name("mod/com1.bin").is_err());
        assert!(sanitize_archive_entry_name(r"mod\LPT9").is_err());

        // Alternate data stream colons are refused beyond the drive check.
        assert!(sanitize_archive_entry_name("mod/file.txt:stream").is_err());

        // Ordinary names keep passing: a trailing dot on a normal name is
        // fine, and so are dots inside a name.
        assert!(sanitize_archive_entry_name("mod/Game./notes.txt").is_ok());
        assert!(sanitize_archive_entry_name("mod/EBOOT.BIN").is_ok());
    }

    #[test]
    fn extracts_valid_zip_and_enforces_byte_limit() {
        let (base, zip_path) =
            make_zip(&[("mod/EBOOT.BIN", b"hello-mod"), ("mod/readme.txt", b"ok")]);
        let dest = base.join("out");

        let report = extract_zip_safely(&zip_path, &dest, ExtractLimits::default()).unwrap();
        assert_eq!(report.files.len(), 2);
        assert_eq!(report.total_bytes, 11);
        assert_eq!(fs::read(dest.join("mod/EBOOT.BIN")).unwrap(), b"hello-mod");

        let tiny = ExtractLimits {
            max_entries: 10,
            max_extracted_bytes: 5,
        };
        assert!(extract_zip_safely(&zip_path, &base.join("out2"), tiny).is_err());

        let _ = fs::remove_dir_all(base);
    }

    #[test]
    fn rejects_zip_with_blank_entry_name() {
        let (base, zip_path) = make_zip(&[("   ", b"bad")]);
        assert!(list_zip_entries(&zip_path).is_err());
        assert!(
            extract_zip_safely(&zip_path, &base.join("out"), ExtractLimits::default()).is_err()
        );
        let _ = fs::remove_dir_all(base);
    }
}
