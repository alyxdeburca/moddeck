//! PS3 console path helpers and guards (Rust ports of
//! `src/ModDeck Mono/Services/ConsolePaths.cs`,
//! `Services/Extra/ConsolePathGuard.cs`, `ConsolePathGuardUpload.cs`).
//! Forward-slash paths as seen over FTP. No I/O and no UI.

/// Folder names of the USB ports on a PS3, in probe order.
pub const USB_PORTS: [&str; 4] = ["dev_usb000", "dev_usb001", "dev_usb002", "dev_usb003"];

pub const HOME_FOLDER: &str = "/dev_hdd0/home/";

pub const GAMES_BD: &str = "GAMES/";
pub const GAMES_BD_ALT: &str = "GAMEZ/";
pub const GAMES_ISO: &str = "PS3ISO/";
pub const GAMES_PSN: &str = "GAMEI/";
pub const GAMES_PS2_ISO: &str = "PS2ISO/";
pub const GAMES_PSX_ISO: &str = "PSXISO/";
pub const GAMES_PSX_FOLDERS: &str = "PSXGAMES/";

/// Path of the file that holds the name of a console user.
pub fn local_user_name_file(user_id: &str) -> String {
    format!("{HOME_FOLDER}{user_id}/localusername")
}

/// Folder part of a console file path, with forward slashes and a trailing
/// slash. "/dev_hdd0/tmp/a.txt" gives "/dev_hdd0/tmp/". A path with no folder
/// gives "/". Backslashes are treated as separators, as the old code did with
/// Replace.
pub fn get_directory(console_file: &str) -> String {
    let normalized = console_file.replace('\\', "/");
    match normalized.rfind('/') {
        Some(last) => normalized[..last + 1].to_string(),
        None => "/".to_string(),
    }
}

/// Root of a game library folder on a device: the internal drive when
/// `usb_port` is None/empty, otherwise that USB port. `folder` is one of the
/// Games* constants.
pub fn library(usb_port: Option<&str>, folder: &str) -> String {
    match usb_port.filter(|p| !p.is_empty()) {
        None => format!("/dev_hdd0/{folder}"),
        Some(port) => format!("/{port}/{folder}"),
    }
}

/// The device roots to scan for games: the internal drive first (None entry),
/// then each USB port if `include_external` is true.
pub fn device_roots(include_external: bool) -> Vec<Option<String>> {
    let mut roots = vec![None];
    if include_external {
        roots.extend(USB_PORTS.iter().map(|p| Some(p.to_string())));
    }
    roots
}

/// First USB port name found in `root_folder_names` (the names under "/"), or
/// None if none. Matches by Contains, as the old code did.
pub fn find_usb_port(root_folder_names: Option<&[String]>) -> Option<String> {
    let names = root_folder_names?;
    USB_PORTS
        .iter()
        .find(|usb_port| names.iter().any(|name| name.contains(**usb_port)))
        .map(|p| p.to_string())
}

// ---- ConsolePathGuard ----

/// The internal drive, as its first segment in a console path (no slashes).
pub const INTERNAL_ROOT: &str = "dev_hdd0";

/// The fewest segments a path may have: the root, a folder and a name.
pub const MINIMUM_SEGMENTS: usize = 3;

/// Whether a file on the console may be deleted.
pub fn is_safe_console_file_path(path: Option<&str>) -> bool {
    problem_with(path, false).is_none()
}

/// Whether a folder on the console may be deleted recursively. The path must
/// not end with a separator; to check a folder written with the usual trailing
/// slash, pass it through [`without_trailing_slash`] first.
pub fn is_safe_console_folder(path: Option<&str>) -> bool {
    problem_with(path, true).is_none()
}

/// Removes one trailing forward slash, so "/dev_hdd0/game/BLUS30001/" gives
/// "/dev_hdd0/game/BLUS30001". A path with no trailing slash, a None path and
/// the single slash "/" are returned unchanged.
pub fn without_trailing_slash(path: Option<&str>) -> Option<String> {
    path.map(|p| {
        if p.len() > 1 && p.ends_with('/') {
            p[..p.len() - 1].to_string()
        } else {
            p.to_string()
        }
    })
}

/// The reason a console path is refused, or `None` when it is accepted. Never
/// throws. The reason never includes the path itself, so it can be shown next
/// to the path in a status line.
pub fn problem_with(path: Option<&str>, is_folder: bool) -> Option<String> {
    let Some(path) = path.filter(|p| !p.trim().is_empty()) else {
        return Some("the path is empty".to_string());
    };

    if !path.starts_with('/') {
        return Some("the path is not absolute".to_string());
    }

    for c in path.chars() {
        if c < ' ' {
            return Some("the path contains a control character".to_string());
        }
        if c == '\\' {
            return Some("the path contains a backslash".to_string());
        }
        if c == '{' || c == '}' {
            return Some("the path has a placeholder that was not filled in".to_string());
        }
    }

    if is_folder && path.len() > 1 && path.ends_with('/') {
        return Some("the folder path ends with a separator".to_string());
    }

    let segments: Vec<&str> = path[1..].split('/').collect();

    for segment in &segments {
        if segment.is_empty() {
            return Some("the path has an empty segment".to_string());
        }
        if segment.trim().is_empty() {
            return Some("the path has a segment with only spaces".to_string());
        }
        if *segment == "." || *segment == ".." {
            return Some(format!("the path has a '{segment}' segment"));
        }
    }

    if segments.len() < MINIMUM_SEGMENTS {
        return Some("the path is too shallow: it needs a root, a folder and a name".to_string());
    }

    if !is_known_root(segments[0]) {
        return Some(format!(
            "the path is not under {INTERNAL_ROOT} or a USB port"
        ));
    }

    None
}

/// The root-only check the install planner runs before it downloads anything
/// (D-109). Accepts a path that is absolute and whose first segment is
/// `dev_hdd0` or a USB port; refuses "/dev_flash/...", "/dev_hdd1/...",
/// "/dev_bdvd/..." and every other root. A template whose root is a
/// placeholder ("/{USBDEV}/...") is accepted here, because its root is only
/// known after the fill; [`problem_with`] checks it then. The reason never
/// includes the path.
pub fn root_problem_with(template: Option<&str>) -> Option<String> {
    let Some(template) = template.filter(|t| !t.is_empty()) else {
        return Some("the install path is empty".to_string());
    };

    if !template.starts_with('/') {
        return Some("the install path is not absolute".to_string());
    }

    let root = template[1..].split('/').next().unwrap_or("");

    if root.starts_with('{') {
        return None;
    }

    if !is_known_root(root) {
        return Some(format!(
            "the install path is not under {INTERNAL_ROOT} or a USB port"
        ));
    }

    None
}

fn is_known_root(segment: &str) -> bool {
    segment == INTERNAL_ROOT || USB_PORTS.contains(&segment)
}

// ---- ConsolePathGuardUpload ----

/// The reason a console upload target is refused, or `None`.
pub fn upload_problem_with(template: Option<&str>, console_path: Option<&str>) -> Option<String> {
    let Some(template) = template else {
        return Some("the install path template is missing".to_string());
    };

    let segments: Vec<&str> = template.split('/').collect();
    for segment in &segments {
        if *segment == ".." {
            return Some("the install path template has a '..' segment".to_string());
        }
        if *segment == "." {
            return Some("the install path template has a '.' segment".to_string());
        }
    }

    if template.contains('{') || template.contains('}') {
        return Some(
            "the install path template has a placeholder that is not filled in".to_string(),
        );
    }

    problem_with(console_path, false)
}

/// True when the target is accepted.
pub fn is_safe_console_upload_target(template: Option<&str>, console_path: Option<&str>) -> bool {
    upload_problem_with(template, console_path).is_none()
}
