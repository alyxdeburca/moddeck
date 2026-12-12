//! Transfer path and text rules (Rust ports of
//! `src/ModDeck Mono/Services/Transfers/{TransferPlaceholders,
//! TransferLocalPaths, TransferXboxPaths, TransferFileRules,
//! TransferStatusText}.cs`). Pure string work.

use crate::rules::backup_planner::{path_combine, path_get_directory_name, path_get_file_name};

// ---- TransferPlaceholders ----

/// Replaces {CATEGORYID} with the category id in upper case.
pub fn resolve_category_id(template: &str, category_id: &str) -> String {
    template.replace("{CATEGORYID}", &category_id.to_uppercase())
}

/// Replaces {AURORAPATH} with the Aurora folder path from the settings.
pub fn resolve_aurora_path(template: &str, aurora_folder_path: &str) -> String {
    template.replace("{AURORAPATH}", aurora_folder_path)
}

/// Replaces {USBDEV} only (InstallBackupPlanner covers {REGION}/{USERID}).
pub fn resolve_usb_device(template: &str, usb_device: &str) -> String {
    template.replace("{USBDEV}", usb_device)
}

// ---- TransferLocalPaths ----

fn normalize_separators(path: Option<&str>) -> String {
    path.unwrap_or_default().replace('\\', "/")
}

/// USB target folder: drive + kindFolder + first + second, trailing separator.
/// `kind_folder` may hold the old backslash text (e.g. "PS4\Homebrew").
pub fn usb_install_folder(drive: &str, kind_folder: &str, first: &str, second: &str) -> String {
    format!(
        "{}/",
        path_combine(&[
            drive,
            &normalize_separators(Some(kind_folder)),
            first,
            second
        ])
    )
}

/// Download folder for a package install: downloads + name, trailing separator.
pub fn package_install_download_folder(downloads: &str, name: &str) -> String {
    format!("{}/", path_combine(&[downloads, name]))
}

/// Download folder for a package download: downloads/Packages/name (region).
/// No trailing separator.
pub fn package_download_folder(downloads: &str, name: &str, region: &str) -> String {
    path_combine(&[downloads, "Packages", &format!("{name} ({region})")])
}

/// A file inside a folder. A trailing separator on the folder is fine and is
/// not doubled.
pub fn file_in_folder(folder: &str, file_name: &str) -> String {
    path_combine(&[folder, file_name])
}

/// Copy target used by the local copy loops: folder + the file name of the
/// local path.
pub fn copy_target(folder: &str, local_file_path: &str) -> String {
    path_combine(&[folder, &path_get_file_name(local_file_path)])
}

// ---- TransferXboxPaths ----
// Xbox paths use backslashes and "Hdd:\"; these helpers keep that text exactly
// as the dialog wrote it.

/// Category folder under Hdd:\ArisenStudio\, upper-cased, trailing backslash.
pub fn xbox_category_folder(category: &str) -> String {
    format!("Hdd:\\ArisenStudio\\{}\\", category.to_uppercase())
}

/// Trainers folder for one title, trailing backslash.
pub fn xbox_trainers_title_folder(title_id: &str) -> String {
    format!("Hdd:\\ArisenStudio\\Trainers\\{title_id}\\")
}

/// Trainers folder for one title, no trailing backslash.
pub fn xbox_trainers_title_folder_no_slash(title_id: &str) -> String {
    format!("Hdd:\\ArisenStudio\\Trainers\\{title_id}")
}

/// Trainer name folder: Hdd:\ArisenStudio\ + titleId upper-cased + \ + name + \.
/// This one has no "Trainers\" part and upper-cases the id, unlike the two
/// above — that mismatch is in the old code and is kept as written.
pub fn xbox_trainer_name_folder(title_id: &str, trainer_name: &str) -> String {
    format!(
        "Hdd:\\ArisenStudio\\{}\\{trainer_name}\\",
        title_id.to_uppercase()
    )
}

/// Folder part of a path, then a backslash. Under Mono on Linux,
/// GetDirectoryName does not split on backslashes, so this differs from
/// Windows for Xbox paths — kept as the dialog produced it.
pub fn xbox_parent_folder_with_backslash(path: &str) -> String {
    format!("{}\\", path_get_directory_name(path).unwrap_or_default())
}

/// Replaces each pair of backslashes with one, once.
pub fn collapse_backslashes_once(path: &str) -> String {
    path.replace("\\\\", "\\")
}

/// Replaces each pair of backslashes with one, applied twice in a row, as the
/// dialog chains it.
pub fn collapse_backslashes_twice(path: &str) -> String {
    collapse_backslashes_once(&collapse_backslashes_once(path))
}

/// Splits an Aurora folder path such as Hdd:\Aurora\ into its last folder name
/// and the path that leads to it. Trailing backslashes and slashes are
/// trimmed, then only a backslash is searched for. When none is found, both
/// outputs are empty and `false` is returned (the dialog logs
/// "Invalid Aurora Path").
pub fn try_split_aurora_folder(aurora_folder_path: &str) -> Option<(String, String)> {
    let normalized = aurora_folder_path.trim_end_matches(['\\', '/']);
    let last = normalized.rfind('\\')?;
    Some((
        normalized[last + 1..].to_string(),
        format!("{}\\", &normalized[..last]),
    ))
}

// ---- TransferFileRules ----

/// True when the install file name equals the file name of the local path,
/// ignoring case (ordinal).
pub fn file_names_match_ignore_case(install_file_name: &str, local_file_path: &str) -> bool {
    path_get_file_name(local_file_path).eq_ignore_ascii_case(install_file_name)
}

/// True when the path contains "dev_hdd0/tmp/", the test that marks a tmp
/// folder on the console.
pub fn is_tmp_folder_path(path: &str) -> bool {
    path.contains("dev_hdd0/tmp/")
}

// ---- TransferStatusText ----
// The localised words are passed in by the caller; only the joining happens
// here.

/// Header label: first line, a newline, then the second line, with each
/// ampersand doubled so the label does not show a mnemonic.
pub fn header_label(first: &str, second: &str) -> String {
    format!("{first}\n{second}").replace('&', "&&")
}

/// Header label for a package or application: the second line is
/// "name (detail)", then the same ampersand doubling.
pub fn header_label_with_detail(first: &str, name: &str, detail: &str) -> String {
    format!("{first}\n{name} ({detail})").replace('&', "&&")
}

/// "name (index/total)" used in file progress lines.
pub fn file_counter(name: &str, index: i64, total: i64) -> String {
    format!("{name} ({index}/{total})")
}

/// "Installing file: name (index/total) to destination", the Xbox status line.
pub fn xbox_installing_line(name: &str, index: i64, total: i64, destination: &str) -> String {
    format!("Installing file: {name} ({index}/{total}) to {destination}")
}

/// "name vVersion", used in the "already installed" and "replace" prompts.
pub fn name_with_version(name: &str, version: &str) -> String {
    format!("{name} v{version}")
}

/// "name (category)", used in the package prompts.
pub fn name_with_category(name: &str, category: &str) -> String {
    format!("{name} ({category})")
}

/// webMAN popup after an install: categoryTitle, newline,
/// "Installed name (n files)". Note there is no colon after "Installed".
pub fn installed_popup(category_title: &str, item_name: &str, file_count: i64) -> String {
    format!("{category_title}\nInstalled {item_name} ({file_count} files)")
}

/// webMAN popup after an uninstall: categoryTitle, newline,
/// "Uninstalled: name (n files)". Note the colon after "Uninstalled".
pub fn uninstalled_popup(category_title: &str, item_name: &str, file_count: i64) -> String {
    format!("{category_title}\nUninstalled: {item_name} ({file_count} files)")
}

/// Adds one space and a suffix to a finished-status text. An empty suffix
/// still leaves the trailing space, as the dialog does.
pub fn with_suffix(text: &str, suffix: &str) -> String {
    format!("{text} {suffix}")
}

/// Opening status line for an install or download:
/// prefix + " : name (categoryId)".
pub fn preparing_line(prefix: &str, name: &str, category_id: &str) -> String {
    format!("{prefix} : {name} ({category_id})")
}
