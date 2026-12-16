//! Rust translation of `Tests/SelfCheck/DownloadsDeleteAllChecks.cs`.

use moddeck_core::downloads::*;
use std::path::Path;

fn plan_root() -> String {
    format!(
        "{}/moddeck-dda-plan-root",
        std::env::temp_dir().to_string_lossy()
    )
}

fn paths(root: &str, rels: &[&str]) -> Vec<String> {
    rels.iter()
        .map(|r| Path::new(root).join(r).to_string_lossy().to_string())
        .collect()
}

// DownloadsDeleteAll.Plan.ZipOnlyAnyCase
#[test]
fn plan_zip_only_any_case() {
    let root = plan_root();
    let plan = plan_delete_all(
        &root,
        Some(&paths(
            &root,
            &["a.zip", "B.ZIP", "c.txt", "d.zip.bak", "e.rar"],
        )),
    );

    assert_eq!(plan.to_delete.len(), 2, "zip count (a.zip and B.ZIP only)");
    assert_eq!(plan.refused.len(), 0, "nothing refused inside the root");
    assert!(
        plan.to_delete[0].ends_with("a.zip"),
        "first planned file is a.zip"
    );
    assert!(
        plan.to_delete[1].ends_with("B.ZIP"),
        "second planned file is B.ZIP"
    );
}

// DownloadsDeleteAll.Plan.NestedFilesInside
#[test]
fn plan_nested_files_inside() {
    let root = plan_root();
    let plan = plan_delete_all(&root, Some(&paths(&root, &["sub/deep/x.zip"])));
    assert_eq!(
        plan.to_delete.len(),
        1,
        "a zip in a subfolder is planned (old code used AllDirectories)"
    );
}

// DownloadsDeleteAll.Plan.RefusesOutsideRoot
#[test]
fn plan_refuses_outside_root() {
    let root = plan_root();
    let plan = plan_delete_all(&root, Some(&paths(&root, &["../outside.zip"])));
    assert_eq!(
        plan.to_delete.len(),
        0,
        "nothing planned for a path that leaves the root"
    );
    assert_eq!(plan.refused.len(), 1, "the escaping zip is refused");
}

// DownloadsDeleteAll.Plan.SiblingPrefixRefused
#[test]
fn plan_sibling_prefix_refused() {
    let root = plan_root();
    let sibling = format!("{root}-other/x.zip");
    let plan = plan_delete_all(&root, Some(&[sibling]));
    assert_eq!(
        plan.to_delete.len(),
        0,
        "a sibling folder whose name starts with the root is not inside it"
    );
    assert_eq!(plan.refused.len(), 1, "the sibling zip is refused");
}

// DownloadsDeleteAll.Plan.EmptyRootRefusesZips
#[test]
fn plan_empty_root_refuses_zips() {
    let plan = plan_delete_all("", Some(&paths(&plan_root(), &["a.zip"])));
    assert_eq!(plan.to_delete.len(), 0, "an empty root plans nothing");
    assert_eq!(plan.refused.len(), 1, "an empty root refuses the zip");
}

// DownloadsDeleteAll.Plan.NullAndBlankCandidates
#[test]
fn plan_null_and_blank_candidates() {
    let none = plan_delete_all(&plan_root(), None);
    assert_eq!(none.to_delete.len(), 0, "null list gives an empty plan");

    let blanks = plan_delete_all(&plan_root(), Some(&[String::new(), String::new()]));
    assert_eq!(
        blanks.to_delete.len(),
        0,
        "null and blank entries are skipped"
    );
    assert_eq!(
        blanks.refused.len(),
        0,
        "null and blank entries are not refused either"
    );
}

// DownloadsDeleteAll.Execute.DeletesOnlyZipsRecursively
#[test]
fn execute_deletes_only_zips() {
    let temp = std::env::temp_dir().join(format!("moddeck-dda-{}", std::process::id()));
    std::fs::remove_dir_all(&temp).ok();
    let sub = temp.join("sub");
    std::fs::create_dir_all(&sub).unwrap();
    std::fs::write(temp.join("a.zip"), "x").unwrap();
    std::fs::write(temp.join("B.ZIP"), "x").unwrap();
    std::fs::write(sub.join("c.zip"), "x").unwrap();
    std::fs::write(temp.join("keep.txt"), "x").unwrap();
    std::fs::write(sub.join("keep.dat"), "x").unwrap();

    let result = execute_delete_all(&temp.to_string_lossy());

    assert!(
        result.list_error.is_none(),
        "listing the temp folder should not fail"
    );
    assert_eq!(result.deleted.len(), 3, "deleted file count");
    assert_eq!(result.failed.len(), 0, "failed file count");
    assert!(!temp.join("a.zip").exists(), "a.zip should be gone");
    assert!(!temp.join("B.ZIP").exists(), "B.ZIP should be gone");
    assert!(!sub.join("c.zip").exists(), "sub/c.zip should be gone");
    assert!(temp.join("keep.txt").exists(), "keep.txt must stay");
    assert!(sub.join("keep.dat").exists(), "sub/keep.dat must stay");
    assert!(temp.exists(), "the root folder itself must stay");

    std::fs::remove_dir_all(&temp).ok();
}

// DownloadsDeleteAll.Execute.MissingFolderIsEmpty
#[test]
fn execute_missing_folder_is_empty() {
    let missing = std::env::temp_dir().join(format!("moddeck-dda-missing-{}", std::process::id()));
    std::fs::remove_dir_all(&missing).ok();

    let result = execute_delete_all(&missing.to_string_lossy());

    assert!(
        result.list_error.is_none(),
        "a folder that does not exist is not a listing error"
    );
    assert_eq!(
        result.deleted.len(),
        0,
        "nothing deleted from a missing folder"
    );
    assert!(!missing.exists(), "Execute must not create the folder");
}

// Audit R2: Delete All must never leave the downloads root through a
// symlinked directory, and a symlink cycle must not hang the walk.
#[cfg(unix)]
#[test]
fn execute_delete_all_never_follows_symlinked_directories() {
    let scratch = std::env::temp_dir().join(format!("moddeck-dda-symlink-{}", std::process::id()));
    std::fs::remove_dir_all(&scratch).ok();
    let root = scratch.join("downloads");
    let outside = scratch.join("outside");
    std::fs::create_dir_all(&root).expect("the downloads root is created");
    std::fs::create_dir_all(&outside).expect("the outside folder is created");
    std::fs::write(root.join("keep.zip"), "inside").expect("keep.zip is written");
    std::fs::write(outside.join("victim.zip"), "outside").expect("victim.zip is written");
    std::os::unix::fs::symlink(&outside, root.join("link"))
        .expect("the symlinked directory is created");

    let result = execute_delete_all(&root.to_string_lossy());

    assert_eq!(
        result.deleted,
        vec![root.join("keep.zip").to_string_lossy().to_string()],
        "only the zip physically inside the root is deleted"
    );
    assert!(
        outside.join("victim.zip").exists(),
        "the zip outside the root is untouched"
    );
    assert!(result.list_error.is_none(), "the listing itself worked");

    // A cycle (root/cycle -> root) is a symlink, so the walk ends instead of
    // looping forever.
    std::os::unix::fs::symlink(&root, root.join("cycle")).expect("the cycle symlink is created");
    let result = execute_delete_all(&root.to_string_lossy());
    assert!(
        result.list_error.is_none(),
        "the cycle did not error the walk"
    );

    std::fs::remove_dir_all(&scratch).ok();
}

// Audit 039 medium: a subfolder that cannot be listed must surface as a
// listing error (nothing was fully listed, so nothing may be deleted).
#[cfg(unix)]
#[test]
fn execute_delete_all_reports_unreadable_subfolders() {
    use std::os::unix::fs::PermissionsExt;

    let root = std::env::temp_dir().join(format!("moddeck-dda-locked-{}", std::process::id()));
    std::fs::remove_dir_all(&root).ok();
    let sub = root.join("locked");
    std::fs::create_dir_all(&sub).expect("the subfolder is created");
    std::fs::write(sub.join("a.zip"), "x").expect("a.zip is written");
    std::fs::set_permissions(&sub, std::fs::Permissions::from_mode(0o000))
        .expect("the subfolder is locked");

    // As root the permission check does not bite; skip instead of failing.
    let locked_writes_denied = std::fs::read_dir(&sub).is_err();
    if locked_writes_denied {
        let result = execute_delete_all(&root.to_string_lossy());
        assert!(
            result.list_error.is_some(),
            "an unreadable subfolder is a listing error"
        );
        assert_eq!(
            result.deleted.len(),
            0,
            "nothing is deleted when the listing fails"
        );
    }

    // Unlock first: the test process cannot look inside the locked folder
    // either, so the zip's survival is checked after the permissions are
    // restored.
    std::fs::set_permissions(&sub, std::fs::Permissions::from_mode(0o755))
        .expect("the subfolder is unlocked");
    if locked_writes_denied {
        assert!(
            sub.join("a.zip").exists(),
            "the zip in the unreadable subfolder stays"
        );
    }
    std::fs::remove_dir_all(&root).ok();
}
