//! Downloads page rules (Rust ports of
//! `src/ModDeck Mono/Services/Extra/DownloadsDeleteAllPlanner.cs` and the
//! pure helpers of `Services/Adapters/DownloadsDataSource.cs` and
//! `Forms/Dashboard/DashboardModels.cs`).

use crate::safe_path::ensure_under_root;
use std::path::Path;

/// What the Downloads page's Delete All command would remove. Filled by
/// [`plan_delete_all`].
#[derive(Debug, Default)]
pub struct DownloadsDeleteAllPlan {
    /// Full paths of the .zip files to delete, in the order they were given.
    pub to_delete: Vec<String>,
    /// Candidate .zip paths refused because they do not lie strictly inside
    /// the downloads root.
    pub refused: Vec<String>,
}

/// The outcome of running Delete All for real. `list_error` is set when the
/// folder could not be listed; nothing was deleted in that case and the caller
/// must not clear its records.
#[derive(Debug, Default)]
pub struct DownloadsDeleteAllResult {
    /// Files that were deleted.
    pub deleted: Vec<String>,
    /// Planned files that could not be deleted. The shell keeps every record
    /// when this is not empty (open decision D2), so the user can retry.
    pub failed: Vec<String>,
    /// Candidates refused by the root check.
    pub refused: Vec<String>,
    /// The message from listing the folder, or None when the listing worked
    /// (or the folder does not exist).
    pub list_error: Option<String>,
}

/// Keep the candidates that are .zip files and that lie strictly inside the
/// root (via `SafePath.EnsureUnderRoot`, so the root itself is never a target
/// and a sibling folder whose name starts with the root's name is refused).
/// Never throws for bad input: a bad root refuses every .zip candidate.
pub fn plan_delete_all(root: &str, candidate_files: Option<&[String]>) -> DownloadsDeleteAllPlan {
    let mut plan = DownloadsDeleteAllPlan::default();
    let Some(candidates) = candidate_files else {
        return plan;
    };

    for candidate in candidates {
        if !is_zip_name(Some(candidate)) {
            continue;
        }
        match ensure_under_root(root, candidate) {
            Ok(full) => plan.to_delete.push(full.to_string_lossy().to_string()),
            Err(_) => plan.refused.push(candidate.clone()),
        }
    }

    plan
}

/// Whether a path's extension is .zip, in any letter case. Never throws; a
/// None or empty name gives false. A name the file system cannot hold cannot
/// be a downloaded zip either.
pub fn is_zip_name(path: Option<&str>) -> bool {
    let Some(path) = path.filter(|p| !p.is_empty()) else {
        return false;
    };
    Path::new(path)
        .extension()
        .is_some_and(|ext| ext.eq_ignore_ascii_case("zip"))
}

/// Run Delete All on a folder: list every file under it (subfolders
/// included), plan, and delete the planned files. Each file is tried on its
/// own, so one locked file does not stop the rest. A folder that does not
/// exist has nothing to delete and is not an error. The folder itself is
/// never deleted.
pub fn execute_delete_all(root: &str) -> DownloadsDeleteAllResult {
    let mut result = DownloadsDeleteAllResult::default();
    if root.is_empty() || !Path::new(root).is_dir() {
        return result;
    }

    let files = match list_all_files(root) {
        Ok(files) => files,
        Err(err) => {
            result.list_error = Some(err.to_string());
            return result;
        }
    };

    let plan = plan_delete_all(root, Some(&files));
    for file in &plan.to_delete {
        match std::fs::remove_file(file) {
            Ok(()) => result.deleted.push(file.clone()),
            Err(_) => result.failed.push(file.clone()),
        }
    }
    result.refused.extend(plan.refused);
    result
}

fn list_all_files(root: &str) -> std::io::Result<Vec<String>> {
    let mut files = Vec::new();
    let mut stack = vec![root.to_string()];
    while let Some(dir) = stack.pop() {
        let entries = std::fs::read_dir(&dir)?;
        for entry in entries {
            let entry = entry?;
            let path = entry.path();
            // `DirEntry::file_type` does not follow symlinks (the C# port's
            // Mono listing did): a symlinked directory is never traversed, so
            // nothing outside the root can be listed (and then deleted)
            // through a link, and a symlink cycle cannot hang the walk. The
            // link itself is listed as a file; removing it only unlinks the
            // link, never its target.
            if entry.file_type()?.is_dir() {
                stack.push(path.to_string_lossy().to_string());
            } else {
                files.push(path.to_string_lossy().to_string());
            }
        }
    }
    Ok(files)
}

// ---- DownloadsDataSource pure helpers ----

/// The "File Missing" mark (the old en_US text, `MissingFileText`).
pub const MISSING_FILE_TEXT: &str = "File Missing";

/// Region column text: a package row with an empty region shows "n/a"; a mod
/// row shows nothing; a stored region is shown as it is.
pub fn region_text(is_package_row: bool, region: Option<&str>) -> String {
    let value = region.unwrap_or_default();
    if is_package_row && value.is_empty() {
        "n/a".to_string()
    } else {
        value.to_string()
    }
}

/// Marks a file name whose file is missing.
pub fn mark_missing(file_name: &str) -> String {
    format!("{file_name} ({MISSING_FILE_TEXT})")
}

// ---- DownloadsTotalRules (Forms/Dashboard/DashboardModels.cs) ----

/// True when the stats file may be fetched at start-up: never in smoke mode.
pub fn should_fetch_stats(smoke_mode: bool) -> bool {
    !smoke_mode
}

/// The total to show: the stats total when the stats are known, otherwise 0.
pub fn total_value(has_stats: bool, total_downloads: i64) -> i64 {
    if has_stats { total_downloads } else { 0 }
}

#[cfg(test)]
mod basics {
    use super::*;

    #[test]
    fn zip_names_any_case() {
        assert!(is_zip_name(Some("a.zip")));
        assert!(is_zip_name(Some("B.ZIP")));
        assert!(!is_zip_name(Some("c.txt")));
        assert!(!is_zip_name(Some("d.zip.bak")));
        assert!(!is_zip_name(Some("e.rar")));
        assert!(!is_zip_name(None));
        assert!(!is_zip_name(Some("")));
    }

    #[test]
    fn region_and_missing_marks() {
        assert_eq!(
            region_text(false, Some("")),
            "",
            "a mod row with no region shows nothing"
        );
        assert_eq!(
            region_text(false, None),
            "",
            "a null region on a mod row shows nothing"
        );
        assert_eq!(
            region_text(true, Some("")),
            "n/a",
            "a package row with no region shows n/a"
        );
        assert_eq!(
            region_text(false, Some("PAL")),
            "PAL",
            "a stored region is shown as it is"
        );
        assert_eq!(
            region_text(true, Some("NTSC")),
            "NTSC",
            "a stored region is shown as it is"
        );
        assert_eq!(mark_missing("sample.zip"), "sample.zip (File Missing)");
        assert_eq!(mark_missing("a b.rar"), "a b.rar (File Missing)");
    }

    #[test]
    fn stats_rules() {
        assert!(
            !should_fetch_stats(true),
            "smoke mode makes no network call"
        );
        assert!(should_fetch_stats(false), "normal start fetches once");
        assert_eq!(total_value(false, 123), 0, "no stats yet shows 0");
        assert_eq!(total_value(true, 123), 123, "known stats show the total");
        assert_eq!(total_value(true, 0), 0, "a known zero total shows 0");
    }
}
