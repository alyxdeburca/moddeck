//! Pure app install / local copy rules (check-for-check ports of the subjects
//! exercised by `AppInstallChecks.cs`, `Ps4UsbCopyChecks.cs`,
//! `DetailDialogRulesChecks.cs`, `AddToModulesNameChecks.cs` and
//! `XboxLocalPathChecks.cs`):
//!
//! - the PS3 application install/uninstall planner
//!   (`Services/Extra/AppInstallPlanner.cs`)
//! - the PS4 local USB copy rules and copier (`Services/Adapters/Ps4UsbCopy.cs`)
//! - the detail dialog button rules
//!   (`Forms/Dialogs/Details/DetailDialogRules.cs`)
//! - the Xbox Add to Modules naming (`Services/Extra/AddToModulesName.cs`)
//! - the screenshot file name/folder/delete rules
//!   (`Forms/Tools/PS3/New/ScreenshotFilePaths.cs`)
//!
//! Pure rules only: the planner touches no files; the USB copier touches only
//! the scratch folders its caller hands it. No FTP, no dialogs.

use crate::enums::Platform;
use crate::models::{AppItemData, AppItemFile};
use crate::rules::backup_planner::{path_combine, path_get_directory_name, path_get_file_name};
use crate::rules::transfer_paths::usb_install_folder;
use crate::safe_path;

// ---- .NET path helpers (Mono 6.12 on Unix; not in backup_planner yet) ----

/// .NET `Path.GetFullPath` on Unix via the shared lexical canonicalizer:
/// absolutizes a relative path against the current directory, collapses `.`/
/// `..`, and drops trailing separators. `None` where the C# would throw
/// (empty text).
pub fn get_full_path(path: &str) -> Option<String> {
    safe_path::canonical(path)
        .ok()
        .map(|p| p.to_string_lossy().into_owned())
}

/// .NET `Path.HasExtension`: scans from the end for '.' before any separator;
/// a dot as the last character is no extension.
pub fn path_has_extension(path: &str) -> bool {
    let bytes = path.as_bytes();
    for i in (0..bytes.len()).rev() {
        match bytes[i] {
            b'.' => return i != bytes.len() - 1,
            b'/' | b'\\' | b':' => break,
            _ => {}
        }
    }
    false
}

/// .NET `Path.GetFileNameWithoutExtension` on Unix: the file name (after the
/// last '/') up to its last dot (if any).
pub fn path_get_file_name_without_extension(path: &str) -> String {
    let file = path_get_file_name(path);
    match file.rfind('.') {
        Some(last) => file[..last].to_string(),
        None => file,
    }
}

/// .NET `Path.GetExtension` on Unix: from the last dot in the file name
/// (including the dot), or "" when there is none.
pub fn path_get_extension(path: &str) -> String {
    let file = path_get_file_name(path);
    match file.rfind('.') {
        Some(last) => file[last..].to_string(),
        None => String::new(),
    }
}

// ---- App install planner (Services/Extra/AppInstallPlanner.cs) ----

/// One file to send to the console: the local file and the console path it is
/// uploaded to.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct AppUploadStep {
    /// The file on this computer.
    pub local_file: String,
    /// The absolute path on the console the file is uploaded to.
    pub console_path: String,
}

/// The uploads for one application install. `refusal` is `None` when the plan
/// is valid. A refused plan has no uploads.
#[derive(Debug, Clone, Default)]
pub struct AppInstallPlan {
    /// Why nothing is planned, in plain English and safe to show. None when
    /// the plan is valid.
    pub refusal: Option<String>,
    /// The files to upload, in order.
    pub uploads: Vec<AppUploadStep>,
    /// True for a PS4 application copied to a local USB device (old
    /// TransferDialog.cs:1869). Nothing is uploaded to a console; the copy is
    /// planned by [`ps4_usb_copy`].
    pub local_usb_copy: bool,
}

impl AppInstallPlan {
    /// True when there is no refusal.
    pub fn is_valid(&self) -> bool {
        self.refusal.is_none()
    }
}

/// The console work of one application uninstall. `refusal` is `None` when the
/// plan is valid.
#[derive(Debug, Clone, Default)]
pub struct AppUninstallPlan {
    /// Why nothing is planned, in plain English and safe to show. None when
    /// the plan is valid.
    pub refusal: Option<String>,
    /// Console files to delete.
    pub delete_paths: Vec<String>,
    /// Console files under dev_hdd0/game/. They are put back from the backup
    /// and never deleted.
    pub restore_paths: Vec<String>,
}

impl AppUninstallPlan {
    /// True when there is no refusal.
    pub fn is_valid(&self) -> bool {
        self.refusal.is_none()
    }
}

/// The console folder whose files are put back from a backup rather than
/// deleted.
pub const GAME_FOLDER_MARKER: &str = "dev_hdd0/game/";

/// Pure planning for installing and uninstalling a PS3 application: which
/// local file goes to which console path, and which console files are deleted
/// or restored. It does no file, network or console access; the caller does
/// the I/O. Port of the PS3 branches of TransferDialog.InstallApplication and
/// UninstallApplication.
///
/// Names that become a local folder or file name are cleaned the same way
/// `AppItemData` cleans them ([`safe_path::clean_segment`]), and the cleaned
/// result must still be a safe name. Names that become part of a console path
/// are not cleaned: each must be one safe segment
/// ([`safe_path::is_safe_child_name`]), so a separator, a dot-only name such
/// as '..', a blank name or a placeholder is refused.
///
/// C# nullable fields (`Name = null` in the checks) behave exactly like empty
/// strings in every rule here, so the port passes them as empty strings.
pub mod app_install_planner {
    use super::*;

    /// Plan the upload of one application file to the console.
    ///
    /// `app` / `file` are `None` where the C# passed null. `local_file` is the
    /// downloaded file on this computer. `install_to_local_usb` is the old
    /// "install game mods to a USB device" setting — not planned: it needs the
    /// local USB picker.
    pub fn plan_install(
        app: Option<&AppItemData>,
        file: Option<&AppItemFile>,
        local_file: Option<&str>,
        platform: Platform,
        install_to_local_usb: bool,
    ) -> AppInstallPlan {
        let mut plan = AppInstallPlan::default();

        // PS4 applications: the local USB copy is the PS4 install (old
        // TransferDialog.cs:1869). It is allowed now.
        if platform == Platform::Ps4 && install_to_local_usb {
            if app.is_none() || file.is_none() {
                plan.refusal = Some("There is no application or download file to install.".into());
                return plan;
            }

            plan.local_usb_copy = true;
            return plan;
        }

        if platform != Platform::Ps3 {
            plan.refusal =
                Some("Installing an application is planned for PS3 consoles only.".into());
            return plan;
        }

        if install_to_local_usb {
            plan.refusal = Some(
                "Installing an application to a local USB device is not available in this build \
                 (it needs the local USB picker)."
                    .into(),
            );
            return plan;
        }

        let (Some(app), Some(file)) = (app, file) else {
            plan.refusal = Some("There is no application or download file to install.".into());
            return plan;
        };

        if let Some(problem) = local_names_problem(app, file) {
            plan.refusal = Some(problem);
            return plan;
        }

        if local_file.is_none_or(|f| f.trim().is_empty()) {
            plan.refusal = Some("The downloaded file has no local path.".into());
            return plan;
        }

        let console_path = match console_path_problem(app, file) {
            Ok(console_path) => console_path,
            Err(problem) => {
                plan.refusal = Some(problem);
                return plan;
            }
        };

        if path_get_file_name(&console_path).is_empty() {
            plan.refusal = Some("The install path does not end in a file name.".into());
            return plan;
        }

        plan.uploads.push(AppUploadStep {
            local_file: local_file.unwrap_or_default().to_string(),
            console_path,
        });
        plan
    }

    /// Plan the console side of an uninstall of one application file. A path
    /// with no file name plans nothing, as the old code did.
    pub fn plan_uninstall(
        app: Option<&AppItemData>,
        file: Option<&AppItemFile>,
        platform: Platform,
    ) -> AppUninstallPlan {
        let mut plan = AppUninstallPlan::default();

        if platform != Platform::Ps3 {
            plan.refusal =
                Some("Uninstalling an application is planned for PS3 consoles only.".into());
            return plan;
        }

        let (Some(app), Some(file)) = (app, file) else {
            plan.refusal = Some("There is no application or download file to uninstall.".into());
            return plan;
        };

        let console_path = match console_path_problem(app, file) {
            Ok(console_path) => console_path,
            Err(problem) => {
                plan.refusal = Some(problem);
                return plan;
            }
        };

        if !path_has_extension(&console_path) {
            return plan;
        }

        if console_path.contains(GAME_FOLDER_MARKER) {
            plan.restore_paths.push(console_path);
        } else {
            plan.delete_paths.push(console_path);
        }

        plan
    }

    /// Returns why the local folder or file name would be unsafe, or None.
    /// Only the names that build the local path are checked.
    fn local_names_problem(app: &AppItemData, file: &AppItemFile) -> Option<String> {
        if !local_name_ok(Some(&app.name)) {
            return Some("The application has no usable name.".into());
        }

        if !app.created_by.trim().is_empty() && !local_name_ok(Some(&app.created_by)) {
            return Some("The application's author name cannot be used as a folder name.".into());
        }

        if !local_name_ok(Some(&file.name)) {
            return Some("The download file has no usable name.".into());
        }

        if file
            .version
            .as_deref()
            .is_some_and(|v| !v.trim().is_empty())
            && !local_name_ok(file.version.as_deref())
        {
            return Some("The download file's version cannot be used in a file name.".into());
        }

        None
    }

    /// A name that is one folder or file name on this computer, after the same
    /// cleaning AppItemData.LocalFilePath uses.
    fn local_name_ok(name: Option<&str>) -> bool {
        let Some(name) = name else {
            return false;
        };
        if name.trim().is_empty() {
            return false;
        }
        safe_path::is_safe_child_name(Some(&safe_path::clean_segment(Some(name))))
    }

    /// Fills the install path of the file from the app and the file, and
    /// checks every filled-in value and every folder and file name. Returns
    /// the refusal, or the console path.
    fn console_path_problem(app: &AppItemData, file: &AppItemFile) -> Result<String, String> {
        let path = &file.install_path;
        if path.trim().is_empty() {
            return Err("The download file has no install path on the console.".into());
        }

        let mut path = path.clone();
        if path.contains("{title_id}") {
            if !is_console_name(app.title_id.as_deref()) {
                return Err("The title id is blank or is not a safe name.".into());
            }
            path = path.replace("{title_id}", app.title_id.as_deref().unwrap_or_default());
        }

        if path.contains("{name}") {
            if !is_console_name(Some(&file.name)) {
                return Err("The download file's name is blank or is not a safe name.".into());
            }
            path = path.replace("{name}", &file.name);
        }

        if path.contains("{version}") {
            if !is_console_name(file.version.as_deref()) {
                return Err("The download file's version is blank or is not a safe name.".into());
            }
            path = path.replace("{version}", file.version.as_deref().unwrap_or_default());
        }

        if path.contains('{') || path.contains('}') {
            return Err("The install path has a placeholder that is not known.".into());
        }

        if !path.starts_with('/') {
            return Err("The install path is not an absolute path on the console.".into());
        }

        for part in path.split('/') {
            if part.is_empty() {
                continue;
            }
            if !safe_path::is_safe_child_name(Some(part)) {
                return Err("The install path has a folder or file name that is not safe.".into());
            }
        }

        Ok(path)
    }

    /// One value that goes into a console path: a single safe segment with no
    /// braces. Never cleaned.
    fn is_console_name(value: Option<&str>) -> bool {
        safe_path::is_safe_child_name(value) && !value.is_some_and(|v| v.contains(['{', '}']))
    }
}

// ---- PS4 local USB copy (Services/Adapters/Ps4UsbCopy.cs) ----

/// One planned file of the PS4 application copy to a local USB device: the
/// local file and the new file it would become. `exists` is true when the
/// destination already has a file with that name.
#[derive(Debug, Clone, Default)]
pub struct Ps4UsbCopyItem {
    pub source: String,
    pub destination: String,
    pub exists: bool,
}

/// The result of one copy run.
#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct Ps4UsbCopyResult {
    pub copied: usize,
    pub skipped: usize,
}

/// The copy failed on one file. `file_name` is the file that was being copied.
#[derive(Debug, Clone)]
pub struct Ps4UsbCopyError {
    pub file_name: String,
    pub message: String,
}

/// Rules of the PS4 application copy to a local USB device (old
/// TransferDialog.cs:1869: the folder `{device}PS4\Homebrew\{category}\
/// {application}\`, the files copied flat into it). Pure: no file is read or
/// written here, so the rules can be checked without a device.
///
/// The rules, in short: the destination must be inside the device the user
/// picked; every file name must be one plain name; an existing file is never
/// replaced without the user's yes; nothing is deleted or moved.
pub mod ps4_usb_copy_rules {
    use super::*;

    /// The kind folder of the PS4 homebrew on a USB device (old code:
    /// "PS4\Homebrew").
    pub const KIND_FOLDER: &str = "PS4\\Homebrew";

    /// True when the application is a PS4 item, by its own Platform text
    /// ("PS4"). AppItemData.GetPlatform() is not used: it returns PS4 for
    /// every item, PS3 applications included.
    pub fn is_ps4_application(app: Option<&AppItemData>) -> bool {
        app.is_some_and(|app| {
            app.platform
                .as_deref()
                .unwrap_or_default()
                .trim()
                .eq_ignore_ascii_case("PS4")
        })
    }

    /// The destination folder for one application: root, PS4, Homebrew,
    /// category, application, with the old name cleaning.
    pub fn destination_folder(root: &str, category_title: &str, app_name: &str) -> String {
        usb_install_folder(
            root,
            KIND_FOLDER,
            &remove_invalid_file_name_chars(Some(category_title)),
            &remove_invalid_file_name_chars(Some(app_name)),
        )
    }

    /// True when the name is one plain file name: no separator, no drive
    /// colon, not "." or "..", and it passes
    /// [`safe_path::is_safe_child_name`].
    pub fn is_safe_file_name(name: Option<&str>) -> bool {
        let Some(name) = name else {
            return false;
        };
        if name.is_empty() || name == "." || name == ".." {
            return false;
        }
        if name.contains(['/', '\\', ':']) {
            return false;
        }
        safe_path::is_safe_child_name(Some(name))
    }

    /// True when the destination is inside the root: no ".." segment in the
    /// text, and the full path starts with the full root and a separator. A
    /// sibling folder with the root as a prefix (for example /media/usb2 next
    /// to /media/usb) is refused.
    pub fn is_inside_root(root: &str, destination: &str) -> bool {
        if root.is_empty() || destination.is_empty() {
            return false;
        }

        if destination.split(['/', '\\']).any(|s| s == "..") {
            return false;
        }

        let (Some(full_root), Some(full_destination)) =
            (get_full_path(root), get_full_path(destination))
        else {
            return false;
        };
        let full_root = full_root.trim_end_matches(['/', '\\']);
        let full_destination = full_destination.trim_end_matches(['/', '\\']);

        format!("{full_root}/").len() <= full_destination.len()
            && full_destination.starts_with(&format!("{full_root}/"))
    }

    /// Plans the copy of the local files into the destination.
    /// `destination_exists` tells whether a destination file already exists.
    /// On a refusal the plan is empty and the problem says why, in plain
    /// English, safe to show. On success the problem is `None`.
    pub fn build_plan(
        root: &str,
        destination: &str,
        local_files: &[&str],
        destination_exists: impl Fn(&str) -> bool,
    ) -> (Vec<Ps4UsbCopyItem>, Option<String>) {
        let mut plan = Vec::new();

        if !is_inside_root(root, destination) {
            return (
                plan,
                Some(
                    "The destination is not inside the chosen USB device, so nothing was copied."
                        .into(),
                ),
            );
        }

        for local_file in local_files {
            let name = path_get_file_name(local_file);

            if !is_safe_file_name(Some(&name)) {
                return (
                    Vec::new(),
                    Some(format!(
                        "The file name is not safe, so nothing was copied: {name}"
                    )),
                );
            }

            let target = path_combine(&[destination, &name]);

            if !is_inside_root(root, &target) {
                return (
                    Vec::new(),
                    Some("The destination is not inside the chosen USB device, so nothing was copied.".into()),
                );
            }

            plan.push(Ps4UsbCopyItem {
                source: (*local_file).to_string(),
                exists: destination_exists(&target),
                destination: target,
            });
        }

        if plan.is_empty() {
            return (plan, Some("There are no files to copy.".into()));
        }

        (plan, None)
    }

    /// True when any planned destination already has a file, so the user must
    /// be asked. No plan means nothing exists.
    pub fn any_existing(plan: Option<&[Ps4UsbCopyItem]>) -> bool {
        plan.is_some_and(|plan| plan.iter().any(|item| item.exists))
    }

    /// Whether one file is copied. A new file is always copied. An existing
    /// file is copied only when the user said yes to overwriting; otherwise it
    /// is kept as it is.
    pub fn should_copy(exists: bool, overwrite_allowed: bool) -> bool {
        !exists || overwrite_allowed
    }

    /// True when the download folder of this install may be deleted after the
    /// copy: it must be inside the downloads folder, not the downloads folder
    /// itself, not a parent of it, and pass
    /// [`safe_path::is_safe_to_delete_directory`]. Any other path is refused,
    /// and nothing is deleted. Never throws.
    pub fn can_delete_download_folder(downloads_root: Option<&str>, folder: Option<&str>) -> bool {
        let (Some(downloads_root), Some(folder)) = (downloads_root, folder) else {
            return false;
        };
        if downloads_root.is_empty() || folder.is_empty() {
            return false;
        }

        if !is_inside_root(downloads_root, folder) {
            return false;
        }

        let (Some(full_root), Some(full_folder)) =
            (get_full_path(downloads_root), get_full_path(folder))
        else {
            return false;
        };
        if full_root.trim_end_matches(['/', '\\']) == full_folder.trim_end_matches(['/', '\\']) {
            return false;
        }

        safe_path::is_safe_to_delete_directory(
            downloads_root,
            folder,
            safe_path::user_profile_folder().as_deref(),
        )
    }

    /// True only when the archive to delete is the exact file this install
    /// downloaded. `recorded_archive_file` is the path the install recorded
    /// before the download; `archive_file` must be that same file, compared as
    /// full paths. The file must also be inside the downloads folder (no ".."
    /// segment) and have a plain file name. Any other file is refused,
    /// including another file in a subfolder of the downloads folder. Never
    /// throws.
    pub fn can_delete_archive_file(
        downloads_root: Option<&str>,
        archive_file: Option<&str>,
        recorded_archive_file: Option<&str>,
    ) -> bool {
        let (Some(downloads_root), Some(archive_file), Some(recorded_archive_file)) =
            (downloads_root, archive_file, recorded_archive_file)
        else {
            return false;
        };
        if downloads_root.is_empty() || archive_file.is_empty() || recorded_archive_file.is_empty()
        {
            return false;
        }

        if !is_same_file_path(archive_file, recorded_archive_file) {
            return false;
        }

        let name = path_get_file_name(archive_file);
        if !is_safe_file_name(Some(&name)) {
            return false;
        }

        is_inside_root(downloads_root, archive_file)
    }

    /// True when both paths give the same full path. Never throws (a path
    /// that cannot be read is not the same).
    fn is_same_file_path(first: &str, second: &str) -> bool {
        match (get_full_path(first), get_full_path(second)) {
            (Some(full_first), Some(full_second)) => full_first == full_second,
            _ => false,
        }
    }
}

/// Removes characters that are not allowed in a file name, and trims spaces
/// and dots from both ends. Port of ToolFormSupport.RemoveInvalidFileNameChars
/// (`Path.GetInvalidFileNameChars()` on this runtime is `{'\0', '/'}` —
/// verified against the installed Mono 6.12, see [`safe_path`]).
pub fn remove_invalid_file_name_chars(name: Option<&str>) -> String {
    let Some(name) = name else {
        return String::new();
    };
    if name.is_empty() {
        return String::new();
    }
    name.chars()
        .filter(|c| *c != '\0' && *c != '/')
        .collect::<String>()
        .trim_matches([' ', '.'])
        .to_string()
}

/// Copies a plan made by [`ps4_usb_copy_rules::build_plan`]. Only plain file
/// copies are used: a new file is copied with overwrite off, so an existing
/// file is never replaced by accident; an existing file is replaced only when
/// the caller allowed it. Nothing is deleted or moved. Stops at the first
/// failure, with the file name in the error. (The C# cancellation token and
/// the per-file progress callback are carried over; the checks pass none.)
pub mod ps4_usb_copier {
    use super::*;
    use std::io;
    use std::path::Path;

    /// True when every planned file is in its destination with the same size
    /// as its source. This is the check before the downloaded files are
    /// cleaned up (a size check, not a hash). An empty plan is not verified.
    /// Never throws.
    pub fn verify_copies(plan: Option<&[Ps4UsbCopyItem]>) -> bool {
        let Some(plan) = plan else {
            return false;
        };
        if plan.is_empty() {
            return false;
        }

        plan.iter().all(|item| {
            let source = Path::new(&item.source);
            let destination = Path::new(&item.destination);
            // .NET File.Exists is false for folders.
            if !is_file(source) || !is_file(destination) {
                return false;
            }
            match (std::fs::metadata(source), std::fs::metadata(destination)) {
                (Ok(source), Ok(destination)) => source.len() == destination.len(),
                _ => false,
            }
        })
    }

    /// Copy the plan into `destination_folder` (created when missing).
    /// `overwrite_allowed` is true when the user said yes to replacing the
    /// files that exist. `on_file` is called before each file with its number
    /// (1-based), the total and the file name; pass `None`.
    pub fn copy(
        plan: &[Ps4UsbCopyItem],
        destination_folder: &str,
        overwrite_allowed: bool,
        mut on_file: Option<impl FnMut(usize, usize, &str)>,
    ) -> Result<Ps4UsbCopyResult, Ps4UsbCopyError> {
        let mut result = Ps4UsbCopyResult::default();

        if plan.is_empty() {
            return Ok(result);
        }

        if !Path::new(destination_folder).is_dir() {
            std::fs::create_dir_all(destination_folder).map_err(|e| Ps4UsbCopyError {
                file_name: String::new(),
                message: format!("The destination folder could not be created: {e}"),
            })?;
        }

        for (index, item) in plan.iter().enumerate() {
            let name = path_get_file_name(&item.destination);

            if let Some(on_file) = on_file.as_mut() {
                on_file(index + 1, plan.len(), &name);
            }

            if !ps4_usb_copy_rules::should_copy(item.exists, overwrite_allowed) {
                result.skipped += 1;
                continue;
            }

            // The plan was built earlier, against a device that can be
            // swapped or tampered with: revalidate that every destination
            // still lies inside `destination_folder` before anything is
            // written.
            if safe_path::ensure_under_root(destination_folder, &item.destination).is_err() {
                return Err(Ps4UsbCopyError {
                    file_name: name.clone(),
                    message: format!(
                        "The destination is not inside the destination folder: {name}"
                    ),
                });
            }

            // A symlink at the destination (or inside its path) would make
            // the copy follow through to a host file outside the device.
            // `symlink_metadata` never follows the link itself.
            let destination = Path::new(&item.destination);
            if std::fs::symlink_metadata(destination)
                .is_ok_and(|meta| meta.file_type().is_symlink())
            {
                return Err(Ps4UsbCopyError {
                    file_name: name.clone(),
                    message: format!("The destination file is a symbolic link: {name}"),
                });
            }
            let mut ancestor = destination;
            while let Some(parent) = ancestor.parent() {
                ancestor = parent;
                if parent == Path::new(destination_folder) {
                    break;
                }
                if std::fs::symlink_metadata(parent).is_ok_and(|meta| meta.file_type().is_symlink())
                {
                    return Err(Ps4UsbCopyError {
                        file_name: name.clone(),
                        message: format!("The destination path contains a symbolic link: {name}"),
                    });
                }
            }

            // Overwrite only a file that existed and was allowed to be
            // replaced; a new file is copied without overwrite (the C# passes
            // `item.Exists` as File.Copy's overwrite flag).
            let copy = if item.exists {
                std::fs::copy(&item.source, &item.destination)
            } else if Path::new(&item.destination).exists() {
                Err(io::Error::new(
                    io::ErrorKind::AlreadyExists,
                    "the destination file already exists",
                ))
            } else {
                std::fs::copy(&item.source, &item.destination)
            };

            copy.map_err(|e| Ps4UsbCopyError {
                file_name: name.clone(),
                message: format!("The file could not be copied: {name} ({e})"),
            })?;

            result.copied += 1;
        }

        Ok(result)
    }

    fn is_file(path: &Path) -> bool {
        std::fs::metadata(path)
            .map(|m| m.is_file())
            .unwrap_or(false)
    }
}

// ---- Detail dialog rules (Forms/Dialogs/Details/DetailDialogRules.cs) ----

/// Transfer action sent by the per-file Install/Uninstall buttons.
/// Values use the stable enum discriminators (`InstallCustom = 0`,
/// `UninstallCustom = 1`, `InstallMods = 2`, ...).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
#[repr(i32)]
pub enum TransferType {
    InstallMods = 2,
    UninstallMods = 3,
}

/// Pure rules behind the header and per-file buttons of HomebrewDialog and
/// ResourceDialog. Nothing here reads a settings object, a console or a form:
/// the caller passes the flags in, so the checks can call every rule directly.
/// Each rule cites the old file it was taken from.
pub mod detail_dialog_rules {
    use super::*;
    use crate::models::DownloadFiles;

    /// Header Install is enabled when the item has at least one download file
    /// and either a console is connected or the USB install flag is set. Pass
    /// the game-mod flag (InstallGameModsToUsbDevice) for Homebrew and the
    /// resource flag (InstallResourcesToUsbDevice) for Resource, as the old
    /// forms did. Old: HomebrewDialog.cs:69 and ResourceDialog.cs:68. The
    /// file-count guard is new; the old form had none.
    pub fn header_install_enabled(
        file_count: i32,
        console_connected: bool,
        usb_install_flag: bool,
    ) -> bool {
        file_count > 0 && (console_connected || usb_install_flag)
    }

    /// Per-file Install is shown when a console is connected or the category
    /// USB install flag is set. Old: DownloadFileItem.cs:60-75 (the old row
    /// hid the install icon in that case).
    pub fn row_install_visible(console_connected: bool, usb_install_flag: bool) -> bool {
        console_connected || usb_install_flag
    }

    /// Per-file Install sends Uninstall when the item is recorded as
    /// installed, otherwise Install. Old: DownloadFileItem.cs:98-110
    /// (ImageInstall_Click). The header buttons never uninstall:
    /// HomebrewDialog.cs:570-577 and ResourceDialog.cs:127-130 always send
    /// InstallMods.
    pub fn row_install_transfer(installed: bool) -> TransferType {
        if installed {
            TransferType::UninstallMods
        } else {
            TransferType::InstallMods
        }
    }

    /// The file the header Download and Install of HomebrewDialog use: the
    /// last file of the list. Old: HomebrewDialog.cs:125 and 130
    /// (DownloadFiles.Last()). Returns None for an empty or null list.
    pub fn latest_file(files: Option<&[DownloadFiles]>) -> Option<&DownloadFiles> {
        files.and_then(|files| files.last())
    }

    /// True when the header Download and Install of ResourceDialog must ask
    /// which file to use. Old: ModItemData.GetDownloadFiles
    /// (ModItemData.cs:130-141) lists the files only when there are two or
    /// more.
    pub fn needs_file_picker(file_count: i32) -> bool {
        file_count > 1
    }

    /// The text value the picker stores for a file index. Invariant culture,
    /// so the value is the same on every machine.
    pub fn picker_value(index: i32) -> String {
        index.to_string()
    }

    /// Reads a picker value back to an index in [0, file_count). Returns None
    /// for anything else: null, empty, signs, spaces, letters, decimals or an
    /// index out of range. NumberStyles.None rejects "+1" and " 1".
    pub fn try_parse_picker_value(value: Option<&str>, file_count: i32) -> Option<i32> {
        let value = value?;
        let parsed: i32 = value.parse().ok()?;
        if value.starts_with(['+', '-']) || value.trim() != value {
            return None;
        }
        if (0..file_count).contains(&parsed) {
            Some(parsed)
        } else {
            None
        }
    }
}

// ---- Add to Modules naming (Services/Extra/AddToModulesName.cs) ----

/// Chooses the module name for Xbox Add to Modules. Pure: no dialogs, no
/// console, no settings. Old app: Forms/Windows/MainWindow.cs:4272-4281.
/// Answering "No" to the rename question keeps the console file name.
/// Answering "Yes" uses the typed name; a blank or cancelled name is refused
/// (the caller shows the warning). D-135: the rename prompt starts with the
/// file name WITHOUT its extension, and the extension is put back
/// automatically when the typed name does not already end with it.
pub mod add_to_modules_name {
    use super::*;

    /// The text the rename prompt starts with: the file name without its
    /// extension (default.xex gives default).
    pub fn default_rename_text(file_name: Option<&str>) -> String {
        let Some(file_name) = file_name else {
            return String::new();
        };
        if file_name.trim().is_empty() {
            return String::new();
        }
        path_get_file_name_without_extension(file_name)
    }

    /// Returns the module name when a name can be chosen, or `None` when the
    /// caller must refuse.
    ///
    /// `rename_requested` is true when the user answered Yes to the rename
    /// question. `file_name` is the console file name, for example
    /// default.xex (kept as it is, not trimmed). `typed_name` is the name
    /// typed after Yes; `None` when the prompt was cancelled.
    pub fn try_resolve(
        rename_requested: bool,
        file_name: Option<&str>,
        typed_name: Option<&str>,
    ) -> Option<String> {
        if !rename_requested {
            let file_name = file_name?;
            if file_name.trim().is_empty() {
                return None;
            }
            return Some(file_name.to_string());
        }

        let typed_name = typed_name?;
        if typed_name.trim().is_empty() {
            return None;
        }

        let mut name = typed_name.trim().to_string();
        let extension = path_get_extension(file_name.unwrap_or_default());
        if !name.to_lowercase().ends_with(&extension.to_lowercase()) {
            name.push_str(&extension);
        }

        Some(name)
    }
}

// ---- Screenshot file paths (Forms/Tools/PS3/New/ScreenshotFilePaths.cs) ----

/// Pure file name, folder and delete rules for the screenshot tools (PS3 and
/// Xbox 360). No WinForms, no settings and no disk access: the caller passes
/// in whether a file exists. Old sources:
/// Forms/Tools/XBOX/TakeScreenshot.cs:44-75 (folder, default name, file name),
/// Extensions/StringExtensions.cs:45-53 (RemoveInvalidChars),
/// Extensions/IoExtensions.cs:58-71 (GetNextFileName: name, name-1, name-2 ...).
/// The invalid-character set is the Windows set, written out, so the names
/// come out the same on Linux and on Windows.
pub mod screenshot_file_paths {
    use super::*;

    /// Extension of every saved screenshot.
    pub const EXTENSION: &str = ".bmp";

    /// Whether `c` is in the Windows invalid file name set: control
    /// characters 0 to 31, then " < > | : * ? \ / (the C# writes the set out,
    /// so it is not runtime-dependent).
    fn is_invalid_name_char(c: char) -> bool {
        (c as u32) < 32 || matches!(c, '"' | '<' | '>' | '|' | ':' | '*' | '?' | '\\' | '/')
    }

    /// The same set without the two separators, so a typed folder part
    /// survives until the extension is dropped (L1).
    fn is_invalid_path_char(c: char) -> bool {
        is_invalid_name_char(c) && c != '/' && c != '\\'
    }

    /// Folder for one platform's screenshots: <appData>/Screenshots/
    /// <platformFolder>, with no trailing separator. The old code added a
    /// literal backslash after it (TakeScreenshot.cs:48); that is not carried
    /// over.
    pub fn folder_for(app_data_path: &str, platform_folder: &str) -> String {
        path_combine(&[app_data_path, "Screenshots", platform_folder])
    }

    /// Remove every character that Windows does not allow in a file name (old
    /// RemoveInvalidChars, with the Windows set).
    pub fn sanitize_name(text: &str) -> String {
        text.chars().filter(|c| !is_invalid_name_char(*c)).collect()
    }

    /// Default name the old Xbox screenshot form used: "Screenshot-" plus
    /// MM/dd/yyyy HH:mm:ss with the invalid characters removed, so "/" and ":"
    /// disappear. Example: 2026-11-12 09:05:07 gives
    /// "Screenshot-11122026 090507". Original: TakeScreenshot.cs:53 (format)
    /// and :66 (RemoveInvalidChars).
    pub fn old_style_default_name(now: jiff::civil::DateTime) -> String {
        sanitize_name(&format!(
            "Screenshot-{:02}/{:02}/{:04} {:02}:{:02}:{:02}",
            now.month(),
            now.day(),
            now.year(),
            now.hour(),
            now.minute(),
            now.second()
        ))
    }

    /// Default name used by both screenshot forms when the file name box is
    /// empty (D-216): "Screenshot-" plus yyyy-MM-dd_HH-mm-ss. Only letters,
    /// digits, "-" and "_" are used, so "/" and ":" never reach a Linux path.
    /// Example: 2026-11-12 09:05:07 gives "Screenshot-2026-11-12_09-05-07".
    /// Collisions are handled by [`next_free_path`] (-1, -2).
    pub fn default_name(now: jiff::civil::DateTime) -> String {
        format!(
            "Screenshot-{:04}-{:02}-{:02}_{:02}-{:02}-{:02}",
            now.year(),
            now.month(),
            now.day(),
            now.hour(),
            now.minute(),
            now.second()
        )
    }

    /// The base file name (no folder, no extension) for the text in the file
    /// name box. An empty or blank box gives `default_name`. An extension
    /// typed by the user is dropped (old TakeScreenshot.cs:56-59), and a typed
    /// folder part is dropped with it: "shot/x.png" gives "x", as the old code
    /// did. Only the invalid path characters are removed before the extension
    /// is found; then the name is cleaned fully, so the .NET path call cannot
    /// throw. A name that is empty after cleaning, or is a Windows device name
    /// (CON, NUL, COM1 ...), also gives `default_name`: the old code wrote
    /// ".bmp" then, and a device name fails at file creation on Windows.
    pub fn file_name_from_text(typed: Option<&str>, default_name: &str) -> String {
        let Some(typed) = typed else {
            return default_name.to_string();
        };
        if typed.trim().is_empty() {
            return default_name.to_string();
        }

        let name = typed
            .chars()
            .filter(|c| !is_invalid_path_char(*c))
            .collect::<String>()
            .replace('\\', "/");

        let name = if path_has_extension(&name) {
            path_get_file_name_without_extension(&name)
        } else {
            name
        };

        let name = sanitize_name(&name);

        if name.trim().is_empty() || is_windows_device_name(&name) {
            return default_name.to_string();
        }

        name
    }

    /// True for CON, PRN, AUX, NUL and COM1 to COM9 and LPT1 to LPT9, with any
    /// case, trailing spaces, or an extension.
    fn is_windows_device_name(name: &str) -> bool {
        let mut upper = name.trim().to_uppercase();
        if let Some(dot) = upper.find('.') {
            upper.truncate(dot);
        }

        if upper == "CON" || upper == "PRN" || upper == "AUX" || upper == "NUL" {
            return true;
        }

        upper.len() == 4
            && (upper.starts_with("COM") || upper.starts_with("LPT"))
            && (upper.as_bytes()[3] as char).is_ascii_digit()
            && upper.as_bytes()[3] != b'0'
    }

    /// First path in `folder` that is free: name.bmp, then name-1.bmp,
    /// name-2.bmp and so on. `exists` says whether a full path is taken
    /// (File.Exists in the form; a set in the check). Original:
    /// IoExtensions.GetNextFileName (Extensions/IoExtensions.cs:58-71).
    pub fn next_free_path(folder: &str, name: &str, exists: impl Fn(&str) -> bool) -> String {
        let mut candidate = path_combine(&[folder, &format!("{name}{EXTENSION}")]);
        let mut counter = 0;

        while exists(&candidate) {
            counter += 1;
            candidate = path_combine(&[folder, &format!("{name}-{counter}{EXTENSION}")]);
        }

        candidate
    }

    /// True only when `candidate` is a file (not a folder) that sits directly
    /// in `saved_folder`, has the screenshot extension, and has no path tricks
    /// left in it after the full path is worked out. Used before any delete.
    /// It does not compare with the saved path; the form only ever passes the
    /// path it saved, and this rejects anything else. `is_file` may be `None`
    /// (the C# null check): that refuses.
    pub fn is_own_screenshot(
        saved_folder: Option<&str>,
        candidate: Option<&str>,
        is_file: Option<&dyn Fn(&str) -> bool>,
    ) -> bool {
        let (Some(saved_folder), Some(candidate), Some(is_file)) =
            (saved_folder, candidate, is_file)
        else {
            return false;
        };
        if saved_folder.trim().is_empty() || candidate.trim().is_empty() {
            return false;
        }

        let (Some(folder), Some(full)) = (get_full_path(saved_folder), get_full_path(candidate))
        else {
            return false;
        };

        let parent = path_get_directory_name(&full).unwrap_or_default();
        let file_name = path_get_file_name(&full);

        if folder.is_empty() || parent.trim_end_matches(['/', '\\']) != folder {
            return false;
        }

        if file_name.is_empty() || file_name == "." || file_name == ".." {
            return false;
        }

        if !path_get_extension(&file_name).eq_ignore_ascii_case(EXTENSION) {
            return false;
        }

        is_file(&full)
    }
}
