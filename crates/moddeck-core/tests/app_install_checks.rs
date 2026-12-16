//! Rust translation of `Tests/SelfCheck/AppInstallChecks.cs`,
//! `Ps4UsbCopyChecks.cs`, `DetailDialogRulesChecks.cs`,
//! `AddToModulesNameChecks.cs` and `XboxLocalPathChecks.cs` — every
//! `SelfCheckCase` becomes one `#[test]` with the same name in a comment.
//!
//! The C# `CopyNewThenKeepThenOverwrite` / `VerifySizesMatchOnly` /
//! delete-guard round-trips use a fresh scratch folder under the temp path,
//! exactly as the C# used one beside the binary; nothing is deleted there and
//! no real device is touched.

use moddeck_core::app_install::app_install_planner::{plan_install, plan_uninstall};
use moddeck_core::app_install::ps4_usb_copier;
use moddeck_core::app_install::ps4_usb_copy_rules as rules;
use moddeck_core::app_install::screenshot_file_paths as paths;
#[cfg(not(unix))]
use moddeck_core::app_install::{TransferType, add_to_modules_name, detail_dialog_rules};
#[cfg(unix)]
use moddeck_core::app_install::{
    TransferType, add_to_modules_name, detail_dialog_rules, get_full_path,
    remove_invalid_file_name_chars,
};
use moddeck_core::enums::Platform;
use moddeck_core::models::{AppItemData, AppItemFile, DownloadFiles};

const TEMPLATE: &str = "/dev_hdd0/packages/{title_id}-{name}-{version}.pkg";
const LOCAL_FILE: &str = "local/PS3/Homebrew/Sample App/Sample Author/app1.00-7.pkg";

// ---------------------------------------------------------------- canned data

fn sample(name: &str) -> AppItemData {
    AppItemData {
        platform: Some("PS3".into()),
        id: 7,
        category_id: "ps3apps".into(),
        name: name.into(),
        created_by: "Sample Author".into(),
        title_id: Some("BLUS30001".into()),
        ..AppItemData::default()
    }
}

fn sample_file(name: &str, version: &str, install_path: &str) -> AppItemFile {
    AppItemFile {
        name: name.into(),
        version: Some(version.into()),
        install_path: install_path.into(),
        ..AppItemFile::default()
    }
}

fn expect_install_refused(plan: &moddeck_core::app_install::AppInstallPlan, what: &str) {
    assert!(
        plan.refusal.is_some(),
        "{}: the plan should be refused ({:?})",
        what,
        plan.refusal
    );
    assert_eq!(
        plan.uploads.len(),
        0,
        "{}: a refused plan has no uploads",
        what
    );
}

fn expect_uninstall_refused(plan: &moddeck_core::app_install::AppUninstallPlan, what: &str) {
    assert!(
        plan.refusal.is_some(),
        "{}: the plan should be refused ({:?})",
        what,
        plan.refusal
    );
    assert_eq!(
        plan.delete_paths.len(),
        0,
        "{}: a refused plan deletes nothing",
        what
    );
    assert_eq!(
        plan.restore_paths.len(),
        0,
        "{}: a refused plan restores nothing",
        what
    );
}

// ---------------------------------------------------------------- install

// AppInstall.Install.UploadsOneFileToResolvedPath
#[test]
fn install_uploads_one_file() {
    let plan = plan_install(
        Some(&sample("Sample App")),
        Some(&sample_file("app", "1.00", TEMPLATE)),
        Some(LOCAL_FILE),
        Platform::Ps3,
        false,
    );

    assert!(
        plan.refusal.is_none(),
        "A valid PS3 install is not refused: {:?}",
        plan.refusal
    );
    assert_eq!(plan.uploads.len(), 1, "One file is planned");
    assert_eq!(
        plan.uploads[0].local_file, LOCAL_FILE,
        "The local file is the one given"
    );
    assert_eq!(
        plan.uploads[0].console_path, "/dev_hdd0/packages/BLUS30001-app-1.00.pkg",
        "The console path is the resolved install path"
    );
}

// AppInstall.Install.SlashInLocalNameIsCleaned
#[test]
fn install_slash_in_local_name_is_cleaned() {
    // A slash in the app name is cleaned for the local folder only (as AppItemData does); the console path is unchanged.
    let plan = plan_install(
        Some(&sample("Sample/App")),
        Some(&sample_file("app", "1.00", TEMPLATE)),
        Some(LOCAL_FILE),
        Platform::Ps3,
        false,
    );

    assert!(
        plan.refusal.is_none(),
        "A cleaned local name is accepted: {:?}",
        plan.refusal
    );
    assert_eq!(
        plan.uploads[0].console_path, "/dev_hdd0/packages/BLUS30001-app-1.00.pkg",
        "The console path does not use the app name"
    );
}

// AppInstall.Install.BlankAppNameRefused
#[test]
fn install_blank_app_name() {
    // A C# null name behaves like an empty one in the rule, so the port passes "".
    expect_install_refused(
        &plan_install(
            Some(&sample("   ")),
            Some(&sample_file("app", "1.00", TEMPLATE)),
            Some(LOCAL_FILE),
            Platform::Ps3,
            false,
        ),
        "A blank app name",
    );
    expect_install_refused(
        &plan_install(
            Some(&sample("")),
            Some(&sample_file("app", "1.00", TEMPLATE)),
            Some(LOCAL_FILE),
            Platform::Ps3,
            false,
        ),
        "A null app name",
    );
}

// AppInstall.Install.DotDotAppNameRefused
#[test]
fn install_dot_dot_app_name() {
    expect_install_refused(
        &plan_install(
            Some(&sample("..")),
            Some(&sample_file("app", "1.00", TEMPLATE)),
            Some(LOCAL_FILE),
            Platform::Ps3,
            false,
        ),
        "An app named '..'",
    );
}

// AppInstall.Install.BlankFileNameRefused
#[test]
fn install_blank_file_name() {
    expect_install_refused(
        &plan_install(
            Some(&sample("Sample App")),
            Some(&sample_file("", "1.00", TEMPLATE)),
            Some(LOCAL_FILE),
            Platform::Ps3,
            false,
        ),
        "A blank file name",
    );
}

// AppInstall.Install.DotDotFileNameRefused
#[test]
fn install_dot_dot_file_name() {
    expect_install_refused(
        &plan_install(
            Some(&sample("Sample App")),
            Some(&sample_file("..", "1.00", TEMPLATE)),
            Some(LOCAL_FILE),
            Platform::Ps3,
            false,
        ),
        "A file named '..'",
    );
}

// AppInstall.Install.DotDotVersionRefused
#[test]
fn install_dot_dot_version() {
    expect_install_refused(
        &plan_install(
            Some(&sample("Sample App")),
            Some(&sample_file("app", "..", TEMPLATE)),
            Some(LOCAL_FILE),
            Platform::Ps3,
            false,
        ),
        "A version of '..'",
    );
}

// AppInstall.Install.BlankTitleIdRefused
#[test]
fn install_blank_title_id() {
    let mut app = sample("Sample App");
    app.title_id = Some("  ".into());

    expect_install_refused(
        &plan_install(
            Some(&app),
            Some(&sample_file("app", "1.00", TEMPLATE)),
            Some(LOCAL_FILE),
            Platform::Ps3,
            false,
        ),
        "A blank title id in the path",
    );
}

// AppInstall.Install.SeparatorInConsoleNameRefused
#[test]
fn install_separator_in_console_name() {
    expect_install_refused(
        &plan_install(
            Some(&sample("Sample App")),
            Some(&sample_file("x/../../dev_hdd0/game/evil", "1.00", TEMPLATE)),
            Some(LOCAL_FILE),
            Platform::Ps3,
            false,
        ),
        "A file name with separators",
    );
}

// AppInstall.Install.TraversalInTemplateRefused
#[test]
fn install_traversal_in_template() {
    expect_install_refused(
        &plan_install(
            Some(&sample("Sample App")),
            Some(&sample_file("app", "1.00", "/dev_hdd0/../dev_hdd0/x.pkg")),
            Some(LOCAL_FILE),
            Platform::Ps3,
            false,
        ),
        "A '..' folder in the install path",
    );
}

// AppInstall.Install.PlaceholderLeftRefused
#[test]
fn install_placeholder_left() {
    expect_install_refused(
        &plan_install(
            Some(&sample("Sample App")),
            Some(&sample_file("app", "1.00", "/dev_hdd0/{region}/x.pkg")),
            Some(LOCAL_FILE),
            Platform::Ps3,
            false,
        ),
        "A placeholder that is not filled",
    );
}

// AppInstall.Install.RelativePathRefused
#[test]
fn install_relative_path() {
    expect_install_refused(
        &plan_install(
            Some(&sample("Sample App")),
            Some(&sample_file("app", "1.00", "dev_hdd0/packages/x.pkg")),
            Some(LOCAL_FILE),
            Platform::Ps3,
            false,
        ),
        "A path that is not absolute",
    );
}

// AppInstall.Install.NoFileNameRefused
#[test]
fn install_no_file_name() {
    expect_install_refused(
        &plan_install(
            Some(&sample("Sample App")),
            Some(&sample_file("app", "1.00", "/dev_hdd0/packages/")),
            Some(LOCAL_FILE),
            Platform::Ps3,
            false,
        ),
        "A path with no file name",
    );
}

// AppInstall.Install.Ps4ProfileRefused
#[test]
fn install_ps4_refused() {
    expect_install_refused(
        &plan_install(
            Some(&sample("Sample App")),
            Some(&sample_file("app", "1.00", TEMPLATE)),
            Some(LOCAL_FILE),
            Platform::Ps4,
            false,
        ),
        "A PS4 profile",
    );
}

// AppInstall.Install.LocalUsbSettingRefused
#[test]
fn install_local_usb_refused() {
    expect_install_refused(
        &plan_install(
            Some(&sample("Sample App")),
            Some(&sample_file("app", "1.00", TEMPLATE)),
            Some(LOCAL_FILE),
            Platform::Ps3,
            true,
        ),
        "The local USB setting",
    );
}

// AppInstall.Install.NullFileRefused
#[test]
fn install_null_file_refused() {
    expect_install_refused(
        &plan_install(
            Some(&sample("Sample App")),
            None,
            Some(LOCAL_FILE),
            Platform::Ps3,
            false,
        ),
        "No download file",
    );
}

// AppInstall.Install.BlankLocalPathRefused
#[test]
fn install_blank_local_path_refused() {
    expect_install_refused(
        &plan_install(
            Some(&sample("Sample App")),
            Some(&sample_file("app", "1.00", TEMPLATE)),
            Some("  "),
            Platform::Ps3,
            false,
        ),
        "A blank local path",
    );
}

// ---------------------------------------------------------------- uninstall

// AppInstall.Uninstall.DeletesResolvedFile
#[test]
fn uninstall_deletes_resolved_file() {
    let plan = plan_uninstall(
        Some(&sample("Sample App")),
        Some(&sample_file("app", "1.00", TEMPLATE)),
        Platform::Ps3,
    );

    assert!(
        plan.refusal.is_none(),
        "A valid PS3 uninstall is not refused: {:?}",
        plan.refusal
    );
    assert_eq!(plan.delete_paths.len(), 1, "One file is deleted");
    assert_eq!(
        plan.delete_paths[0], "/dev_hdd0/packages/BLUS30001-app-1.00.pkg",
        "The deleted path is the resolved install path"
    );
    assert_eq!(plan.restore_paths.len(), 0, "Nothing is restored");
}

// AppInstall.Uninstall.GameFolderFileRestoredNotDeleted
#[test]
fn uninstall_game_folder_restored() {
    let plan = plan_uninstall(
        Some(&sample("Sample App")),
        Some(&sample_file(
            "EBOOT.BIN",
            "1.00",
            "/dev_hdd0/game/BLUS30001/USRDIR/EBOOT.BIN",
        )),
        Platform::Ps3,
    );

    assert!(
        plan.refusal.is_none(),
        "A game folder file is planned: {:?}",
        plan.refusal
    );
    assert_eq!(
        plan.delete_paths.len(),
        0,
        "A game folder file is not deleted"
    );
    assert_eq!(
        plan.restore_paths.len(),
        1,
        "A game folder file is put back from the backup"
    );
}

// AppInstall.Uninstall.NoFileNamePlansNothing
#[test]
fn uninstall_no_file_name_plans_nothing() {
    let plan = plan_uninstall(
        Some(&sample("Sample App")),
        Some(&sample_file("app", "1.00", "/dev_hdd0/packages/")),
        Platform::Ps3,
    );

    assert!(
        plan.refusal.is_none(),
        "A path with no file name is not refused on uninstall: {:?}",
        plan.refusal
    );
    assert_eq!(plan.delete_paths.len(), 0, "Nothing is deleted");
    assert_eq!(plan.restore_paths.len(), 0, "Nothing is restored");
}

// AppInstall.Uninstall.DotDotFileNameRefused
#[test]
fn uninstall_dot_dot_file_name_refused() {
    expect_uninstall_refused(
        &plan_uninstall(
            Some(&sample("Sample App")),
            Some(&sample_file("..", "1.00", TEMPLATE)),
            Platform::Ps3,
        ),
        "A file named '..' on uninstall",
    );
}

// AppInstall.Uninstall.Ps4ProfileRefused
#[test]
fn uninstall_ps4_refused() {
    expect_uninstall_refused(
        &plan_uninstall(
            Some(&sample("Sample App")),
            Some(&sample_file("app", "1.00", TEMPLATE)),
            Platform::Ps4,
        ),
        "A PS4 profile on uninstall",
    );
}

// ---------------------------------------------------------------- Ps4Usb

const ROOT: &str = "/media/usb";

// Ps4Usb.Destination.OldShape
#[test]
fn ps4_usb_destination_old_shape() {
    let destination = rules::destination_folder(ROOT, "Games", "Sample App");
    assert!(
        destination
            .replace('\\', "/")
            .ends_with("PS4/Homebrew/Games/Sample App/"),
        "the destination is root/PS4/Homebrew/<category>/<application>/ (old TransferDialog.cs:1869)"
    );
    assert!(
        destination.starts_with(ROOT),
        "the destination starts with the chosen root"
    );
}

// Ps4Usb.Name.Rules
#[test]
fn ps4_usb_name_rules() {
    assert!(
        rules::is_safe_file_name(Some("app.pkg")),
        "a plain file name is safe"
    );
    assert!(!rules::is_safe_file_name(Some("..")), "'..' is refused");
    assert!(!rules::is_safe_file_name(Some(".")), "'.' is refused");
    assert!(!rules::is_safe_file_name(Some("a/b")), "a slash is refused");
    assert!(
        !rules::is_safe_file_name(Some("a\\b")),
        "a backslash is refused"
    );
    assert!(!rules::is_safe_file_name(Some("C:x")), "a colon is refused");
    assert!(
        !rules::is_safe_file_name(Some("")),
        "an empty name is refused"
    );
    assert!(!rules::is_safe_file_name(None), "a null name is refused");
}

// Ps4Usb.Root.Inside
#[test]
fn ps4_usb_root_inside() {
    assert!(
        rules::is_inside_root(ROOT, "/media/usb/PS4/Homebrew/Games/App/"),
        "a folder under the root is inside"
    );
    assert!(
        !rules::is_inside_root(ROOT, "/media/usb/../etc/app"),
        "'..' that climbs out is refused"
    );
    assert!(
        !rules::is_inside_root(ROOT, "/media/other/app"),
        "a folder on another device is refused"
    );
    assert!(
        !rules::is_inside_root("", "/media/usb/app"),
        "an empty root is refused"
    );
}

// Ps4Usb.Root.SiblingPrefixRefused
#[test]
fn ps4_usb_root_sibling_prefix_refused() {
    assert!(
        !rules::is_inside_root(ROOT, "/media/usb2/PS4/app"),
        "/media/usb2 is not inside /media/usb (prefix trap)"
    );
}

// Ps4Usb.Plan.UnsafeNameRefused
#[test]
fn ps4_usb_plan_unsafe_name_refused() {
    let destination = format!("{ROOT}/PS4/Homebrew/Games/App/");
    let (plan, problem) =
        rules::build_plan(ROOT, &destination, &["/local/..", "/local/ok.pkg"], |_| {
            false
        });

    assert!(
        problem.is_some(),
        "an unsafe local name refuses the whole plan"
    );
    assert_eq!(plan.len(), 0, "a refused plan has no items");
}

// Ps4Usb.Plan.OutsideRootRefused
#[test]
fn ps4_usb_plan_outside_root_refused() {
    let (plan, problem) =
        rules::build_plan(ROOT, "/elsewhere/PS4/app/", &["/local/app.pkg"], |_| false);

    assert!(
        problem.is_some(),
        "a destination outside the root is refused"
    );
    assert_eq!(plan.len(), 0, "a refused plan has no items");
}

// Ps4Usb.Plan.ExistsFlags
#[test]
fn ps4_usb_plan_exists_flags() {
    let destination = format!("{ROOT}/PS4/Homebrew/Games/App/");
    let (plan, problem) =
        rules::build_plan(ROOT, &destination, &["/local/a.pkg", "/local/b.pkg"], |p| {
            p.ends_with("a.pkg")
        });

    assert!(problem.is_none(), "a valid plan has no problem");
    assert_eq!(plan.len(), 2, "two files are planned");
    assert!(plan[0].exists, "a.pkg exists in the destination");
    assert!(!plan[1].exists, "b.pkg is new");
    assert!(
        rules::any_existing(Some(&plan)),
        "AnyExisting is true when one file exists"
    );
}

// Ps4Usb.Plan.EmptyRefused
#[test]
fn ps4_usb_plan_empty_refused() {
    let (plan, problem) = rules::build_plan(ROOT, &format!("{ROOT}/PS4/app/"), &[], |_| false);

    assert!(problem.is_some(), "no files to copy is a refusal");
    assert_eq!(plan.len(), 0, "no items");
}

// Ps4Usb.Overwrite.Rules
#[test]
fn ps4_usb_overwrite_rules() {
    assert!(
        rules::should_copy(false, false),
        "a new file is always copied"
    );
    assert!(
        rules::should_copy(false, true),
        "a new file is copied when overwrite is allowed too"
    );
    assert!(
        !rules::should_copy(true, false),
        "an existing file is kept when the user did not say yes"
    );
    assert!(
        rules::should_copy(true, true),
        "an existing file is replaced only after a yes"
    );
    assert!(!rules::any_existing(None), "no plan means nothing exists");
}

// Ps4Usb.Ps4Application.ByPlatformText
#[test]
fn ps4_usb_ps4_application_by_platform_text() {
    let ps4 = AppItemData {
        platform: Some("PS4".into()),
        ..AppItemData::default()
    };
    let spaced = AppItemData {
        platform: Some(" ps4 ".into()),
        ..AppItemData::default()
    };
    let ps3 = AppItemData {
        platform: Some("PS3".into()),
        ..AppItemData::default()
    };

    assert!(
        rules::is_ps4_application(Some(&ps4)),
        "PS4 text is a PS4 application"
    );
    assert!(
        rules::is_ps4_application(Some(&spaced)),
        "the check ignores case and spaces"
    );
    assert!(
        !rules::is_ps4_application(Some(&ps3)),
        "a PS3 application is not a PS4 application"
    );
    assert!(
        !rules::is_ps4_application(None),
        "no application is not a PS4 application"
    );
}

fn sample_app(platform: &str) -> AppItemData {
    AppItemData {
        platform: Some(platform.into()),
        id: 7,
        category_id: "apps".into(),
        name: "Sample App".into(),
        created_by: "Author".into(),
        version: Some("1.00".into()),
        ..AppItemData::default()
    }
}

// Ps4Usb.Planner.Ps4LocalUsbAllowed
#[test]
fn ps4_usb_planner_ps4_local_usb_allowed() {
    let plan = plan_install(
        Some(&sample_app("PS4")),
        Some(&AppItemFile {
            name: "app".into(),
            version: Some("1.00".into()),
            ..AppItemFile::default()
        }),
        Some("local/app.pkg"),
        Platform::Ps4,
        true,
    );

    assert!(plan.is_valid(), "a PS4 local USB copy is no longer refused");
    assert!(
        plan.local_usb_copy,
        "the plan is marked as a local USB copy"
    );
    assert_eq!(
        plan.uploads.len(),
        0,
        "nothing is uploaded to a console for the local copy"
    );
}

// Ps4Usb.Planner.Ps3LocalUsbStillRefused
#[test]
fn ps4_usb_planner_ps3_local_usb_refused() {
    let plan = plan_install(
        Some(&sample_app("PS3")),
        Some(&AppItemFile {
            name: "app".into(),
            version: Some("1.00".into()),
            ..AppItemFile::default()
        }),
        Some("local/app.pkg"),
        Platform::Ps3,
        true,
    );

    assert!(
        !plan.is_valid(),
        "a PS3 local USB install is still refused (no picker for PS3 apps)"
    );
}

// Ps4Usb.Cleanup.RefusesOutsideDownloads
#[test]
fn ps4_usb_cleanup_refuses_outside_downloads() {
    let downloads = "/srv/ModDeckDownloads";

    assert!(
        !rules::can_delete_download_folder(Some(downloads), Some("/srv/other/app")),
        "a folder outside the downloads folder is refused"
    );
    assert!(
        !rules::can_delete_download_folder(Some(downloads), Some("/srv")),
        "a parent of the downloads folder is refused"
    );
    assert!(
        !rules::can_delete_download_folder(Some(downloads), Some("/")),
        "the file system root is refused"
    );
    assert!(
        !rules::can_delete_archive_file(
            Some(downloads),
            Some("/srv/other/app.zip"),
            Some("/srv/other/app.zip"),
        ),
        "an archive outside the downloads folder is refused"
    );
    assert!(
        !rules::can_delete_archive_file(
            Some(downloads),
            Some(""),
            Some("/srv/ModDeckDownloads/app.zip"),
        ),
        "an empty archive path is refused"
    );
    assert!(
        !rules::can_delete_archive_file(
            Some(""),
            Some("/srv/ModDeckDownloads/app.zip"),
            Some("/srv/ModDeckDownloads/app.zip"),
        ),
        "an empty downloads root refuses everything"
    );
}

// Ps4Usb.Cleanup.RefusesRootAndTraversal
#[test]
fn ps4_usb_cleanup_refuses_root_and_traversal() {
    let downloads = "/srv/ModDeckDownloads";

    assert!(
        !rules::can_delete_download_folder(Some(downloads), Some(downloads)),
        "the downloads folder itself is refused"
    );
    assert!(
        !rules::can_delete_download_folder(Some(downloads), Some(&format!("{downloads}/../x"))),
        "'..' that climbs out is refused"
    );
    assert!(
        !rules::can_delete_archive_file(
            Some(downloads),
            Some(&format!("{downloads}/../app.zip")),
            Some(&format!("{downloads}/../app.zip")),
        ),
        "an archive reached by '..' is refused"
    );
    assert!(
        !rules::can_delete_archive_file(
            Some(downloads),
            Some(&format!("{downloads}/x/..")),
            Some(&format!("{downloads}/x/..")),
        ),
        "an archive whose name is '..' is refused"
    );
    assert!(
        !rules::can_delete_archive_file(Some(downloads), Some(downloads), Some(downloads)),
        "the downloads folder is not an archive file"
    );
}

// Ps4Usb.Cleanup.AllowsFolderInsideDownloads
#[test]
fn ps4_usb_cleanup_allows_folder_inside_downloads() {
    let scratch = new_scratch_folder("ps4-usb-cleanup");
    let downloads = moddeck_core::rules::backup_planner::path_combine(&[&scratch, "Downloads"]);
    let folder =
        moddeck_core::rules::backup_planner::path_combine(&[&downloads, "Apps", "Sample App"]);
    let archive = moddeck_core::rules::backup_planner::path_combine(&[&folder, "app.zip"]);
    std::fs::create_dir_all(&folder).expect("the scratch folder is created");
    std::fs::write(&archive, "archive").expect("the scratch archive is written");

    assert!(
        rules::can_delete_download_folder(Some(&downloads), Some(&folder)),
        "a folder inside the downloads folder may be deleted"
    );
    assert!(
        rules::can_delete_archive_file(Some(&downloads), Some(&archive), Some(&archive)),
        "the recorded archive inside the downloads folder may be deleted"
    );
    assert!(
        !rules::can_delete_archive_file(
            Some(&downloads),
            Some(&moddeck_core::rules::backup_planner::path_combine(&[
                &downloads,
                "Apps",
                "Other",
                "other.zip",
            ])),
            Some(&archive),
        ),
        "another file in a subfolder is refused when it is not the recorded archive"
    );

    let _ = std::fs::remove_dir_all(&scratch);
}

// Ps4Usb.Verify.SizesMatchOnly
#[test]
fn ps4_usb_verify_sizes_match_only() {
    let scratch = new_scratch_folder("ps4-usb-verify");
    let source = format!("{scratch}/src.pkg");
    let copy = format!("{scratch}/dst.pkg");
    let missing = format!("{scratch}/missing.pkg");
    std::fs::create_dir_all(&scratch).expect("the scratch folder is created");
    std::fs::write(&source, "same length").expect("the source is written");
    std::fs::copy(&source, &copy).expect("the copy is made");

    let good = vec![moddeck_core::app_install::Ps4UsbCopyItem {
        source: source.clone(),
        destination: copy.clone(),
        exists: false,
    }];
    assert!(
        ps4_usb_copier::verify_copies(Some(&good)),
        "a copy with the same size verifies"
    );

    std::fs::write(&copy, "short").expect("the copy is shortened");
    assert!(
        !ps4_usb_copier::verify_copies(Some(&good)),
        "a copy with a different size does not verify"
    );

    let absent = vec![moddeck_core::app_install::Ps4UsbCopyItem {
        source: source.clone(),
        destination: missing.clone(),
        exists: false,
    }];
    assert!(
        !ps4_usb_copier::verify_copies(Some(&absent)),
        "a missing copy does not verify"
    );
    assert!(
        !ps4_usb_copier::verify_copies(Some(&[])),
        "an empty plan does not verify"
    );

    let _ = std::fs::remove_dir_all(&scratch);
}

// Ps4Usb.Copy.NewThenKeepThenOverwrite
#[test]
fn ps4_usb_copy_new_then_keep_then_overwrite() {
    let scratch = new_scratch_folder("ps4-usb-copy");
    let source = format!("{scratch}/local");
    let device = format!("{scratch}/usb");
    let destination = format!("{device}/PS4/Homebrew/Games/App");

    std::fs::create_dir_all(&source).expect("the scratch source is created");
    std::fs::write(format!("{source}/one.pkg"), "first").expect("one.pkg is written");
    std::fs::write(format!("{source}/two.pkg"), "second").expect("two.pkg is written");

    let files = [
        format!("{source}/one.pkg").leak() as &str,
        format!("{source}/two.pkg").leak() as &str,
    ];

    let (plan, problem) = rules::build_plan(&device, &destination, &files, |p| {
        std::path::Path::new(p).exists()
    });
    assert!(problem.is_none(), "the scratch plan is valid");

    let first = ps4_usb_copier::copy(&plan, &destination, false, None::<fn(usize, usize, &str)>)
        .expect("the first copy succeeds");
    assert_eq!(first.copied, 2, "two new files are copied");
    assert!(
        std::path::Path::new(&format!("{destination}/one.pkg")).exists(),
        "one.pkg is in the destination"
    );

    // Second run: the files exist now. Without a yes they are kept, and their content does not change.
    std::fs::write(format!("{source}/one.pkg"), "changed").expect("one.pkg is changed");
    let (again, problem) = rules::build_plan(&device, &destination, &files, |p| {
        std::path::Path::new(p).exists()
    });
    assert!(problem.is_none());
    assert!(
        rules::any_existing(Some(&again)),
        "the second plan sees the existing files"
    );

    let kept = ps4_usb_copier::copy(&again, &destination, false, None::<fn(usize, usize, &str)>)
        .expect("the kept run succeeds");
    assert_eq!(
        kept.skipped, 2,
        "without a yes both existing files are kept"
    );
    assert_eq!(
        std::fs::read_to_string(format!("{destination}/one.pkg")).expect("one.pkg is read"),
        "first",
        "a kept file is not changed"
    );

    // With a yes the existing files are replaced.
    let replaced = ps4_usb_copier::copy(&again, &destination, true, None::<fn(usize, usize, &str)>)
        .expect("the replaced run succeeds");
    assert_eq!(replaced.copied, 2, "with a yes both files are replaced");
    assert_eq!(
        std::fs::read_to_string(format!("{destination}/one.pkg")).expect("one.pkg is read"),
        "changed",
        "the replaced file has the new content"
    );

    let _ = std::fs::remove_dir_all(&scratch);
}

/// A fresh scratch folder under the system temp path (the C# used one beside
/// the binary, named selfcheck-scratch/<guid>).
fn new_scratch_folder(label: &str) -> String {
    let unique = format!(
        "moddeck-selfcheck-{label}-{}-{}",
        std::process::id(),
        std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .unwrap_or_default()
            .as_nanos()
    );
    std::env::temp_dir()
        .join(unique)
        .to_string_lossy()
        .into_owned()
}

// ---------------------------------------------------------------- DetailDialogRules

// DetailDialogRules.HeaderInstallNeedsFiles
#[test]
fn detail_dialog_rules_header_install_needs_files() {
    assert!(
        !detail_dialog_rules::header_install_enabled(0, true, true),
        "no files must disable header Install"
    );
}

// DetailDialogRules.HeaderInstallNeedsConsoleOrFlag
#[test]
fn detail_dialog_rules_header_install_needs_console_or_flag() {
    assert!(
        !detail_dialog_rules::header_install_enabled(1, false, false),
        "no console and no flag must disable header Install"
    );
    assert!(
        detail_dialog_rules::header_install_enabled(1, true, false),
        "a connected console must enable header Install"
    );
    assert!(
        detail_dialog_rules::header_install_enabled(2, false, true),
        "the USB flag must enable header Install"
    );
}

// DetailDialogRules.RowInstallVisible
#[test]
fn detail_dialog_rules_row_install_visible() {
    assert!(
        !detail_dialog_rules::row_install_visible(false, false),
        "no console and no flag must hide row Install"
    );
    assert!(
        detail_dialog_rules::row_install_visible(true, false),
        "a connected console must show row Install"
    );
    assert!(
        detail_dialog_rules::row_install_visible(false, true),
        "the USB flag must show row Install"
    );
}

// DetailDialogRules.RowInstallUninstallsWhenInstalled
#[test]
fn detail_dialog_rules_row_install_uninstalls_when_installed() {
    assert_eq!(
        detail_dialog_rules::row_install_transfer(false),
        TransferType::InstallMods,
        "a file not installed must Install"
    );
    assert_eq!(
        detail_dialog_rules::row_install_transfer(true),
        TransferType::UninstallMods,
        "an installed file must Uninstall"
    );
}

// DetailDialogRules.LatestFileIsLast
#[test]
fn detail_dialog_rules_latest_file_is_last() {
    let first = DownloadFiles {
        name: "first.zip".into(),
        ..DownloadFiles::default()
    };
    let second = DownloadFiles {
        name: "second.zip".into(),
        ..DownloadFiles::default()
    };
    let third = DownloadFiles {
        name: "third.zip".into(),
        ..DownloadFiles::default()
    };
    let files = vec![first, second, third];

    let latest = detail_dialog_rules::latest_file(Some(&files)).expect("the list has a file");
    assert_eq!(
        latest.name, "third.zip",
        "the latest file must be the last one"
    );
    assert!(
        detail_dialog_rules::latest_file(Some(&[])).is_none(),
        "an empty list must give no latest file"
    );
    assert!(
        detail_dialog_rules::latest_file(None).is_none(),
        "a null list must give no latest file"
    );
}

// DetailDialogRules.NeedsFilePickerOnlyForSeveral
#[test]
fn detail_dialog_rules_needs_file_picker_only_for_several() {
    assert!(
        !detail_dialog_rules::needs_file_picker(0),
        "no files must not show the picker"
    );
    assert!(
        !detail_dialog_rules::needs_file_picker(1),
        "one file must not show the picker"
    );
    assert!(
        detail_dialog_rules::needs_file_picker(2),
        "two files must show the picker"
    );
}

// DetailDialogRules.PickerValueRoundTrip
#[test]
fn detail_dialog_rules_picker_value_round_trip() {
    for i in 0..5 {
        let back = detail_dialog_rules::try_parse_picker_value(
            Some(&detail_dialog_rules::picker_value(i)),
            5,
        )
        .unwrap_or_else(|| panic!("picker value {} must parse", i));
        assert_eq!(i, back, "picker value round trip");
    }
}

// DetailDialogRules.PickerValueRejectsBadInput
#[test]
fn detail_dialog_rules_picker_value_rejects_bad_input() {
    let bad: [Option<&str>; 9] = [
        None,
        Some(""),
        Some("5"),
        Some("-1"),
        Some("+1"),
        Some(" 1"),
        Some("1 "),
        Some("x"),
        Some("1.0"),
    ];
    for value in bad {
        assert!(
            detail_dialog_rules::try_parse_picker_value(value, 5).is_none(),
            "bad picker value must be rejected: [{}]",
            value.unwrap_or("null")
        );
    }
}

// ---------------------------------------------------------------- AddToModules

// AddToModules.Name.NoKeepsFileName
#[test]
fn add_to_modules_name_no_keeps_file_name() {
    assert_eq!(
        add_to_modules_name::try_resolve(false, Some("default.xex"), None),
        Some("default.xex".to_string()),
        "No keeps the console file name"
    );
}

// AddToModules.Name.NoIgnoresTypedName
#[test]
fn add_to_modules_name_no_ignores_typed_name() {
    assert_eq!(
        add_to_modules_name::try_resolve(false, Some("default.xex"), Some("Other")),
        Some("default.xex".to_string()),
        "No must not use the typed text"
    );
}

// AddToModules.Name.YesUsesTrimmedName
#[test]
fn add_to_modules_name_yes_uses_trimmed_name() {
    assert_eq!(
        add_to_modules_name::try_resolve(true, Some("default.xex"), Some("  My Mod ")),
        Some("My Mod.xex".to_string()),
        "Yes uses the typed name, trimmed, with the extension put back"
    );
}

// AddToModules.Name.DefaultRenameWithoutExtension
#[test]
fn add_to_modules_name_default_rename_without_extension() {
    assert_eq!(
        add_to_modules_name::default_rename_text(Some("default.xex")),
        "default",
        "prompt starts without .xex"
    );
    assert_eq!(
        add_to_modules_name::default_rename_text(None),
        "",
        "null name gives empty prompt"
    );
}

// AddToModules.Name.YesKeepsTypedExtension
#[test]
fn add_to_modules_name_yes_keeps_typed_extension() {
    assert_eq!(
        add_to_modules_name::try_resolve(true, Some("default.xex"), Some("Other.XEX")),
        Some("Other.XEX".to_string()),
        "a typed extension is not added twice"
    );
}

// AddToModules.Name.YesBlankRefused
#[test]
fn add_to_modules_name_yes_blank_refused() {
    assert!(
        add_to_modules_name::try_resolve(true, Some("default.xex"), Some("")).is_none(),
        "Yes with empty text must be refused"
    );
    assert!(
        add_to_modules_name::try_resolve(true, Some("default.xex"), Some("   ")).is_none(),
        "Yes with spaces must be refused"
    );
}

// AddToModules.Name.YesCancelRefused
#[test]
fn add_to_modules_name_yes_cancel_refused() {
    assert!(
        add_to_modules_name::try_resolve(true, Some("default.xex"), None).is_none(),
        "Yes with a cancelled prompt must be refused"
    );
}

// ---------------------------------------------------------------- XboxLocalPaths

// XboxLocalPaths.ScreenshotFolder
#[test]
fn xbox_local_paths_screenshot_folder() {
    let app_data =
        moddeck_core::rules::backup_planner::path_combine(&["/home/sample", ".config", "ModDeck"])
            + "/";
    let folder = paths::folder_for(&app_data, "Xbox");

    assert_eq!(
        folder,
        moddeck_core::rules::backup_planner::path_combine(&[&app_data, "Screenshots", "Xbox"]),
        "FolderFor"
    );
    assert!(
        !folder.ends_with('/'),
        "FolderFor has a trailing separator: {}",
        folder
    );
    assert!(
        !folder.contains('\\'),
        "FolderFor has a backslash: {}",
        folder
    );
}

// XboxLocalPaths.ScreenshotDefaultName
#[test]
fn xbox_local_paths_screenshot_default_name() {
    let when = jiff::civil::date(2026, 11, 12).at(9, 5, 7, 0);

    // D-216: the Linux-safe default used by both screenshot forms.
    let name = paths::default_name(when);
    assert_eq!(name, "Screenshot-2026-11-12_09-05-07", "DefaultName");
    assert!(
        !name.contains(['/', '\\', ':']),
        "DefaultName kept a separator: {}",
        name
    );

    // The old Xbox form name is still computed by OldStyleDefaultName (kept for reference only).
    let old = paths::old_style_default_name(when);
    assert_eq!(old, "Screenshot-11122026 090507", "OldStyleDefaultName");
}

// XboxLocalPaths.ScreenshotTypedName
#[test]
fn xbox_local_paths_screenshot_typed_name() {
    const FALLBACK: &str = "Fallback";

    assert_eq!(
        paths::file_name_from_text(Some(""), FALLBACK),
        FALLBACK,
        "empty box"
    );
    assert_eq!(
        paths::file_name_from_text(Some("   "), FALLBACK),
        FALLBACK,
        "blank box"
    );
    assert_eq!(
        paths::file_name_from_text(Some("my shot.png"), FALLBACK),
        "my shot",
        "typed extension dropped"
    );
    assert_eq!(
        paths::file_name_from_text(Some("a:b*c?"), FALLBACK),
        "abc",
        "Windows punctuation removed"
    );
    assert_eq!(
        paths::file_name_from_text(Some("a\\b"), FALLBACK),
        "ab",
        "backslash removed"
    );
    assert_eq!(
        paths::file_name_from_text(Some("x|<y>z"), FALLBACK),
        "xyz",
        "pipe and angle brackets removed"
    );
    assert_eq!(
        paths::file_name_from_text(Some("///"), FALLBACK),
        FALLBACK,
        "only invalid characters gives the fallback"
    );
    assert_eq!(
        paths::file_name_from_text(Some("shot/x.png"), FALLBACK),
        "x",
        "typed folder part and extension dropped (old code gave x)"
    );
    assert_eq!(
        paths::file_name_from_text(Some("CON"), FALLBACK),
        FALLBACK,
        "Windows device name gives the fallback"
    );
    assert_eq!(
        paths::file_name_from_text(Some("com1.png"), FALLBACK),
        FALLBACK,
        "Windows device name with extension gives the fallback"
    );
    assert_eq!(
        paths::file_name_from_text(Some("CONSOLE"), FALLBACK),
        "CONSOLE",
        "a name that only starts with a device name is kept"
    );
}

// XboxLocalPaths.ScreenshotNextFreePath
#[test]
fn xbox_local_paths_screenshot_next_free_path() {
    let folder = "/tmp/shots";
    let taken =
        std::collections::HashSet::from([format!("{folder}/S.bmp"), format!("{folder}/S-1.bmp")]);

    assert_eq!(
        paths::next_free_path(folder, "S", |p| taken.contains(p)),
        format!("{folder}/S-2.bmp"),
        "after S and S-1"
    );
    assert_eq!(
        paths::next_free_path(folder, "Free", |p| taken.contains(p)),
        format!("{folder}/Free.bmp"),
        "nothing taken"
    );
}

// XboxLocalPaths.DeleteGuard.AcceptsOwnFile
#[test]
fn xbox_local_paths_delete_guard_accepts() {
    let root = new_scratch_folder("xbox-delete-accepts");
    let folder = moddeck_core::rules::backup_planner::path_combine(&[&root, "Screenshots", "Xbox"]);
    std::fs::create_dir_all(&folder).expect("the scratch folder is created");
    let file = moddeck_core::rules::backup_planner::path_combine(&[&folder, "Shot.bmp"]);
    std::fs::write(&file, [0x42, 0x4D]).expect("the screenshot is written");

    assert!(
        paths::is_own_screenshot(
            Some(&folder),
            Some(&file),
            Some(&|p| { std::path::Path::new(p).is_file() })
        ),
        "the saved screenshot should be deletable"
    );

    let _ = std::fs::remove_dir_all(&root);
}

// XboxLocalPaths.DeleteGuard.Refuses
#[test]
fn xbox_local_paths_delete_guard_refuses() {
    let root = new_scratch_folder("xbox-delete-refuses");
    let folder = moddeck_core::rules::backup_planner::path_combine(&[&root, "Screenshots", "Xbox"]);
    std::fs::create_dir_all(&folder).expect("the scratch folder is created");

    let outside = moddeck_core::rules::backup_planner::path_combine(&[&root, "Outside.bmp"]);
    std::fs::write(&outside, [1]).expect("the outside file is written");

    let wrong_extension =
        moddeck_core::rules::backup_planner::path_combine(&[&folder, "notes.txt"]);
    std::fs::write(&wrong_extension, [1]).expect("the text file is written");

    let folder_named_bmp = moddeck_core::rules::backup_planner::path_combine(&[&folder, "Dir.bmp"]);
    std::fs::create_dir_all(&folder_named_bmp).expect("the folder named .bmp is created");

    // Two levels up from Screenshots/Xbox is the root, where the real file outside.bmp is.
    let traversal = format!("{folder}/../../Outside.bmp");
    let missing = moddeck_core::rules::backup_planner::path_combine(&[&folder, "Gone.bmp"]);
    let is_file = |p: &str| std::path::Path::new(p).is_file();

    assert!(
        !paths::is_own_screenshot(Some(&folder), Some(&outside), Some(&is_file)),
        "a file outside the screenshot folder was accepted"
    );
    assert!(
        !paths::is_own_screenshot(Some(&folder), Some(&wrong_extension), Some(&is_file)),
        "a non-.bmp file was accepted"
    );
    assert!(
        !paths::is_own_screenshot(Some(&folder), Some(&folder_named_bmp), Some(&is_file)),
        "a folder named .bmp was accepted"
    );
    assert!(
        !paths::is_own_screenshot(Some(&folder), Some(&traversal), Some(&is_file)),
        "a ../ path that leaves the folder was accepted"
    );
    assert!(
        !paths::is_own_screenshot(Some(&folder), Some(&missing), Some(&is_file)),
        "a missing file was accepted"
    );
    assert!(
        !paths::is_own_screenshot(Some(&folder), Some(&folder), Some(&is_file)),
        "the folder itself was accepted"
    );
    assert!(
        !paths::is_own_screenshot(Some(&folder), None, Some(&is_file)),
        "a null path was accepted"
    );
    assert!(
        !paths::is_own_screenshot(None, Some(&outside), Some(&is_file)),
        "a null folder was accepted"
    );
    assert!(
        !paths::is_own_screenshot(
            Some(&folder),
            Some(&moddeck_core::rules::backup_planner::path_combine(&[
                &folder, "Shot.bmp"
            ])),
            None
        ),
        "a null file test was accepted"
    );

    assert!(
        std::path::Path::new(&outside).exists(),
        "the refused file outside the folder must still exist"
    );
    assert!(
        std::path::Path::new(&wrong_extension).exists(),
        "the refused non-.bmp file must still exist"
    );
    assert!(
        std::path::Path::new(&folder_named_bmp).is_dir(),
        "the refused folder must still exist"
    );

    let _ = std::fs::remove_dir_all(&root);
}

// XboxLocalPaths.SourceLocalLiterals
#[test]
fn xbox_local_paths_source_local_literals() {
    // A local path literal with a backslash is the bug (plan X39). Console-side
    // literals such as "Hdd:\" are not in these files. Lines that start with a
    // comment marker are skipped, so the doc comments may name the old paths.
    let source_files = [
        "Forms/Tools/XBOX/New/TakeScreenshot.cs",
        "Forms/Tools/XBOX/New/DashlaunchEditor.cs",
        "Forms/Tools/XBOX/New/GameSaveResigner.cs",
        "Forms/Tools/PS3/New/ScreenshotFormBase.cs",
        "Forms/Tools/PS3/New/ScreenshotFilePaths.cs",
    ];

    // Same search order as the other source checks: the source root, then the
    // working directory and its parents (the C# SKIPs when the tree is absent;
    // the Rust check skips too).
    let Some(tree) = find_source_tree() else {
        eprintln!(
            "SKIP: the ModDeck Mono source tree was not found (this is the intended SKIP result when the source root is not given)"
        );
        return;
    };

    for relative in source_files {
        let Some(path) = find_source(&tree, relative) else {
            eprintln!("SKIP: source file {relative} not found");
            continue;
        };
        let text = std::fs::read_to_string(&path).expect("the source file is readable");
        for (i, line) in text.replace("\r\n", "\n").split('\n').enumerate() {
            let trimmed = line.trim();
            if trimmed.starts_with("//") {
                continue;
            }

            // Char literals are blanked first, so '"' and '\\' do not start a
            // string. "\n" and the other single escapes are fine; a verbatim
            // string with any backslash, or a normal string with an escaped
            // backslash (two characters in the source), is a Windows-style
            // local path.
            let code = blank_char_literals(line);

            for (text, verbatim) in string_literals(&code) {
                let backslash = if verbatim {
                    text.contains('\\')
                } else {
                    text.contains("\\\\")
                };

                assert!(
                    !backslash,
                    "{} line {} has a backslash in a string literal: {}",
                    relative,
                    i + 1,
                    trimmed
                );
            }
        }
    }
}

/// The ModDeck Mono source tree, found by walking up from this crate
/// (crates/moddeck-core) the way the C# checks walk up from the executable.
fn find_source_tree() -> Option<std::path::PathBuf> {
    let manifest = std::path::Path::new(env!("CARGO_MANIFEST_DIR"));
    let mut folder = manifest.to_path_buf();
    for _ in 0..8 {
        if folder.join("src").join("ModDeck Mono").is_dir() {
            return Some(folder.join("src").join("ModDeck Mono"));
        }
        folder = folder.parent()?.to_path_buf();
    }
    None
}

fn find_source(tree: &std::path::Path, relative: &str) -> Option<std::path::PathBuf> {
    let direct = tree.join(relative);
    direct.is_file().then_some(direct)
}

/// Replaces every C# character literal (an escape pair or one ordinary
/// character between single quotes) with '', as the C# check's CharLiteral
/// regex did before the string scan.
fn blank_char_literals(line: &str) -> String {
    let chars: Vec<char> = line.chars().collect();
    let mut out = String::with_capacity(line.len());
    let mut i = 0;
    while i < chars.len() {
        if chars[i] == '\'' {
            // '\' + one char + '\''
            if i + 2 < chars.len() && chars[i + 1] == '\\' && chars[i + 3] == '\'' {
                out.push('\'');
                out.push('\'');
                i += 4;
                continue;
            }
            // ' + one non-quote non-backslash char + '
            if i + 2 < chars.len()
                && chars[i + 1] != '\''
                && chars[i + 1] != '\\'
                && chars[i + 2] == '\''
            {
                out.push('\'');
                out.push('\'');
                i += 3;
                continue;
            }
        }
        out.push(chars[i]);
        i += 1;
    }
    out
}

/// Finds every C# string literal in one (already char-blanked) line: verbatim
/// @"..." with "" as the escaped quote, or ordinary "..." with \ as the
/// escape. Returns (literal_text, is_verbatim).
fn string_literals(code: &str) -> Vec<(String, bool)> {
    let chars: Vec<char> = code.chars().collect();
    let mut found = Vec::new();
    let mut i = 0;
    while i < chars.len() {
        if chars[i] == '@' && i + 1 < chars.len() && chars[i + 1] == '"' {
            // Verbatim string: scan for the closing quote, "" is one quote.
            let start = i;
            i += 2;
            while i < chars.len() {
                if chars[i] == '"' {
                    if i + 1 < chars.len() && chars[i + 1] == '"' {
                        i += 2;
                        continue;
                    }
                    i += 1;
                    break;
                }
                i += 1;
            }
            found.push((chars[start..i].iter().collect(), true));
            continue;
        }
        if chars[i] == '"' {
            // Ordinary string: \ escapes the next character.
            let start = i;
            i += 1;
            while i < chars.len() {
                if chars[i] == '\\' {
                    i += 2;
                    continue;
                }
                if chars[i] == '"' {
                    i += 1;
                    break;
                }
                i += 1;
            }
            found.push((chars[start..i.min(chars.len())].iter().collect(), false));
            continue;
        }
        i += 1;
    }
    found
}

// ---- Compile-time use of the remaining ported helpers ----
// The expectations are `.NET Path.GetFullPath` **on Unix** (the runtime the
// C# app targets): on Windows a leading "/" is drive-relative and resolves
// against the current drive, so the same inputs give "D:/media/etc/app".
#[test]
#[cfg(unix)]
fn path_helpers_match_mono() {
    // .NET Path.GetFullPath on Unix: relative input is resolved against the
    // current directory, ".." collapses, trailing separators are dropped.
    assert_eq!(
        get_full_path("/media/usb/../etc/app").as_deref(),
        Some("/media/etc/app")
    );
    assert_eq!(
        get_full_path("/srv/ModDeckDownloads/").as_deref(),
        Some("/srv/ModDeckDownloads")
    );

    // ToolFormSupport.RemoveInvalidFileNameChars (the runtime's invalid file
    // name set is only NUL and '/', verified against Mono 6.12).
    assert_eq!(remove_invalid_file_name_chars(Some("Games")), "Games");
    assert_eq!(remove_invalid_file_name_chars(Some(" a/b.c ")), "ab.c");
    assert_eq!(remove_invalid_file_name_chars(Some(" x. ")), "x");
    assert_eq!(remove_invalid_file_name_chars(None), "");
}

// Audit R5: a hostile device can put a symlink where the plan wants to copy;
// the copier must never write through it, and every destination must still
// lie inside the destination folder this call was given.
#[cfg(unix)]
#[test]
fn ps4_usb_copier_refuses_symlink_destinations() {
    let scratch = new_scratch_folder("ps4-usb-symlink");
    let source = format!("{scratch}/local");
    let device = format!("{scratch}/usb");
    let destination = format!("{device}/PS4/Homebrew/App");

    std::fs::create_dir_all(&source).expect("the scratch source is created");
    std::fs::create_dir_all(&destination).expect("the destination folder is created");
    std::fs::write(format!("{source}/one.pkg"), "payload").expect("one.pkg is written");
    let outside = format!("{scratch}/host-file.txt");
    std::fs::write(&outside, "host").expect("the host file is written");
    std::os::unix::fs::symlink(&outside, format!("{destination}/link.pkg"))
        .expect("the destination symlink is created");
    // A symlinked folder inside the destination folder, with an existing
    // file behind it.
    let outside_dir = format!("{scratch}/host-dir");
    std::fs::create_dir_all(&outside_dir).expect("the outside folder is created");
    std::fs::write(format!("{outside_dir}/inner.pkg"), "host-inner")
        .expect("the inner file is written");
    std::os::unix::fs::symlink(&outside_dir, format!("{destination}/sub"))
        .expect("the intermediate symlink is created");

    let plan = vec![moddeck_core::app_install::Ps4UsbCopyItem {
        source: format!("{source}/one.pkg"),
        destination: format!("{destination}/link.pkg"),
        exists: true,
    }];
    let err = ps4_usb_copier::copy(&plan, &destination, true, None::<fn(usize, usize, &str)>)
        .expect_err("a symlink destination is refused");
    assert!(
        err.message.contains("symbolic link"),
        "the error names the symlink: {}",
        err.message
    );
    assert_eq!(
        std::fs::read_to_string(&outside).expect("the host file is read"),
        "host",
        "the symlink target is untouched"
    );

    // A symlinked folder inside the destination is refused too, and an
    // existing file that a plan tries to overwrite through it stays.
    let through_link = vec![moddeck_core::app_install::Ps4UsbCopyItem {
        source: format!("{source}/one.pkg"),
        destination: format!("{destination}/sub/inner.pkg"),
        exists: true,
    }];
    let err = ps4_usb_copier::copy(
        &through_link,
        &destination,
        true,
        None::<fn(usize, usize, &str)>,
    )
    .expect_err("a destination under a symlinked folder is refused");
    assert!(
        err.message.contains("symbolic link"),
        "the error names the symlink: {}",
        err.message
    );
    assert_eq!(
        std::fs::read_to_string(format!("{destination}/sub/inner.pkg"))
            .expect("the inner file is read"),
        "host-inner",
        "the file behind the link is untouched"
    );

    // A hand-built or stale plan pointing outside the destination folder is
    // refused before anything is copied.
    let outside_plan = vec![moddeck_core::app_install::Ps4UsbCopyItem {
        source: format!("{source}/one.pkg"),
        destination: format!("{scratch}/elsewhere.pkg"),
        exists: false,
    }];
    let err = ps4_usb_copier::copy(
        &outside_plan,
        &destination,
        false,
        None::<fn(usize, usize, &str)>,
    )
    .expect_err("a destination outside the folder is refused");
    assert!(
        err.message.contains("destination folder"),
        "the error names the containment failure: {}",
        err.message
    );
    assert!(
        !std::path::Path::new(&format!("{scratch}/elsewhere.pkg")).exists(),
        "nothing was written outside the destination folder"
    );

    // A normal copy through the hardened path still works.
    std::fs::remove_file(format!("{destination}/link.pkg")).ok();
    let ok_plan = vec![moddeck_core::app_install::Ps4UsbCopyItem {
        source: format!("{source}/one.pkg"),
        destination: format!("{destination}/link.pkg"),
        exists: false,
    }];
    let ok = ps4_usb_copier::copy(
        &ok_plan,
        &destination,
        false,
        None::<fn(usize, usize, &str)>,
    )
    .expect("a plain destination is copied");
    assert_eq!(ok.copied, 1);

    let _ = std::fs::remove_dir_all(&scratch);
}
