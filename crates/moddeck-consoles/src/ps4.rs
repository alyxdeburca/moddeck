//! PlayStation 4 transports: FTP session + USB copy (PLAN.md §9.3 — parity with
//! `Ps4ConnectChecks` and `Ps4UsbCopyChecks`).
//!
//! Direct PS4 remote PKG installation remains explicitly deferred (documented in `TODO.MD`).

use std::fs;
use std::path::{Path, PathBuf};

use anyhow::{Context, Result, bail};
use moddeck_core::safe_path;

pub use crate::ps3::ftp::{ConsoleFtpSession as Ps4FtpSession, FtpConfig};

/// Copies a local PS4 `.pkg` or homebrew file safely onto a mounted USB drive
/// (`Ps4UsbCopy` parity), guarding against path traversal and blank filenames.
pub fn copy_to_usb(
    local_file: &Path,
    usb_mount_root: &Path,
    subdir: Option<&str>,
) -> Result<PathBuf> {
    if !local_file.is_file() {
        bail!("source file does not exist: {}", local_file.display());
    }
    if !usb_mount_root.is_dir() {
        bail!(
            "USB mount root is not an accessible directory: {}",
            usb_mount_root.display()
        );
    }

    let file_name = local_file
        .file_name()
        .and_then(|n| n.to_str())
        .ok_or_else(|| anyhow::anyhow!("source file has no valid UTF-8 filename"))?;
    let safe_name = safe_path::clean_segment(Some(file_name));
    if safe_name.trim().is_empty() {
        bail!("sanitized filename is empty for {}", local_file.display());
    }

    let target_dir = match subdir {
        Some(sub) if !sub.trim().is_empty() => {
            let mut d = usb_mount_root.to_path_buf();
            for seg in sub.replace('\\', "/").split('/').filter(|s| !s.is_empty()) {
                if seg == "." || seg == ".." {
                    bail!("USB target subdir contains traversal segment: {sub}");
                }
                d.push(seg);
            }
            d
        }
        _ => usb_mount_root.to_path_buf(),
    };

    fs::create_dir_all(&target_dir)
        .with_context(|| format!("creating USB target directory {}", target_dir.display()))?;
    let dest = target_dir.join(&safe_name);
    fs::copy(local_file, &dest).with_context(|| {
        format!(
            "copying {} to USB path {}",
            local_file.display(),
            dest.display()
        )
    })?;
    Ok(dest)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn copies_pkg_to_usb_and_rejects_traversal() {
        let base =
            std::env::temp_dir().join(format!("moddeck-ps4-usb-test-{}", std::process::id()));
        let src_dir = base.join("src");
        let usb_dir = base.join("usb");
        fs::create_dir_all(&src_dir).unwrap();
        fs::create_dir_all(&usb_dir).unwrap();

        let src = src_dir.join("homebrew.pkg");
        fs::write(&src, b"PKG-DATA").unwrap();

        let copied = copy_to_usb(&src, &usb_dir, Some("packages")).unwrap();
        assert_eq!(copied, usb_dir.join("packages/homebrew.pkg"));
        assert_eq!(fs::read(&copied).unwrap(), b"PKG-DATA");

        assert!(copy_to_usb(&src, &usb_dir, Some("../escape")).is_err());
        let _ = fs::remove_dir_all(base);
    }
}
