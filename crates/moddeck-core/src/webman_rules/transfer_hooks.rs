//! The PS3 directory-probe and upload path hooks (Rust port of the pure path
//! guards in `src/ModDeck Mono/Runtime/FullShellIntegration.cs`,
//! `ConsoleDirectoryProbeAllowed` and `ConsoleUploadRemotePathAllowed`,
//! cross-area granted, Delaunay).
//!
//! D-169: a console directory is probed only when the console path guard
//! ([`crate::console_paths`]) accepts it as a folder path, and a remote upload
//! target is allowed only when the guard accepts it as a file path. Refused
//! paths are never sent to the console.

use crate::console_paths;

/// D-169 for directory probes: a console directory is probed only when the
/// guard accepts it as a folder path.
pub fn console_directory_probe_allowed(console_path: Option<&str>) -> bool {
    console_path.is_some_and(|p| !p.is_empty())
        && console_paths::is_safe_console_folder(console_path)
}

/// D-169 for uploads: the remote path must pass the guard as a file path.
pub fn console_upload_remote_path_allowed(console_file: Option<&str>) -> bool {
    console_file.is_some_and(|p| !p.is_empty())
        && console_paths::is_safe_console_file_path(console_file)
}
