//! Rust translation of `Tests/SelfCheck/InstallRulesChecks.cs` — the ask-once
//! backup rule, the backup steps, the USB device rule, and the game region
//! rules (which live in `GameRegionsXboxHdKeyChecks.cs` on the C# side).

use moddeck_core::rules::backup_planner::*;
use moddeck_core::rules::game_region_planner::*;

const REGIONS: [&str; 3] = ["USA", "EUR", "JPN"];

fn supported() -> Vec<String> {
    REGIONS.iter().map(|s| s.to_string()).collect()
}

// InstallRules.Backup.AskedOnceThenKeepsAnswer
#[test]
fn backup_asked_once_then_keeps_answer() {
    let mut decision = BackupDecision::new();
    let mut asks = 0;
    let mut ask = || {
        asks += 1;
        true
    };

    assert!(
        decision.evaluate(false, false, &mut ask),
        "the first file without a record: Yes answer backs it up"
    );
    assert!(
        decision.evaluate(false, false, &mut ask),
        "the second file keeps the first answer"
    );
    assert_eq!(
        asks, 1,
        "the user is asked once per install (old askedToBackupFiles)"
    );
}

// InstallRules.Backup.NoAskWhenAlwaysBackup
#[test]
fn backup_no_ask_when_always_backup() {
    let mut decision = BackupDecision::new();
    let mut asks = 0;
    let mut ask = || {
        asks += 1;
        false
    };

    assert!(
        decision.evaluate(false, true, &mut ask),
        "Settings.AlwaysBackupGameFiles backs up without asking"
    );
    assert_eq!(
        asks, 0,
        "no question when the setting is on (old TransferDialog.cs:~970)"
    );
}

// InstallRules.Backup.ExistingRecordDoesNotAsk
#[test]
fn backup_existing_record_does_not_ask() {
    let mut decision = BackupDecision::new();
    let mut asks = 0;
    let mut ask = || {
        asks += 1;
        true
    };

    assert!(
        !decision.evaluate(true, false, &mut ask),
        "a file with a backup record is not asked about, and the carried answer is No"
    );
    assert_eq!(asks, 0, "no question for a file that already has a record");
}

// InstallRules.Backup.NoAnswerNoBackup
#[test]
fn backup_no_answer_no_backup() {
    let mut decision = BackupDecision::new();
    let mut ask = || false;

    assert!(
        !decision.evaluate(false, false, &mut ask),
        "answer No: the file is not backed up"
    );
    assert!(
        decision.asked(),
        "after the question the decision is marked as asked"
    );
}

// InstallRules.PlanBackup.Steps
#[test]
fn plan_backup_steps() {
    assert_eq!(
        plan_backup(false, false, false),
        BackupStep::None,
        "no backup when not wanted"
    );
    assert_eq!(
        plan_backup(true, false, false),
        BackupStep::CreateNew,
        "wanted, no record: create one"
    );
    assert_eq!(
        plan_backup(true, true, true),
        BackupStep::KeepRecord,
        "record and local copy: keep it"
    );
    assert_eq!(
        plan_backup(true, true, false),
        BackupStep::Redownload,
        "record but no local copy: download again"
    );
}

// InstallRules.Usb.NeedsDevice
#[test]
fn usb_needs_device() {
    assert!(
        !can_install(InstallTarget::UsbDevice, Some("")),
        "a USB install without a device is skipped (old TransferDialog.cs:1043)"
    );
    assert!(
        !can_install(InstallTarget::UsbDevice, None),
        "a null device is skipped too"
    );
    assert!(
        can_install(InstallTarget::UsbDevice, Some("/dev_usb000")),
        "a USB install with a device can go ahead"
    );
    assert!(
        can_install(InstallTarget::Other, Some("")),
        "a non-USB install never needs a device"
    );
}

// InstallRules.Region.NoSelection
#[test]
fn region_no_selection() {
    let d = check_install_region(true, Some(""), false, &supported(), None, false, false);
    assert!(!d.can_install, "no region picked: the install stops");
    assert_eq!(
        d.failure,
        GameRegionFailure::NoRegionSelected,
        "failure is NoRegionSelected (old NO_GAME_REGION_SELECTED)"
    );
}

// InstallRules.Region.NotSupportedForAnyRegionMod
#[test]
fn region_not_supported() {
    let d = check_install_region(
        true,
        Some("ASIA"),
        true,
        &supported(),
        Some(&[]),
        false,
        false,
    );
    assert!(
        !d.can_install,
        "an any-region mod with an unsupported region stops"
    );
    assert_eq!(
        d.failure,
        GameRegionFailure::NotSupported,
        "failure is NotSupported (old TransferDialog.cs:871)"
    );
}

// InstallRules.Region.DefaultCancelsWhenFolderMissing
#[test]
fn region_default_cancels_when_folder_missing() {
    // The old message "Unable to find the game update folder for this region" means: cancel when missing.
    let d = check_install_region(
        true,
        Some("EUR"),
        false,
        &supported(),
        Some(&["BLES".to_string()]),
        false,
        false,
    );
    assert!(
        !d.can_install,
        "default: the region folder is missing, so cancel"
    );
    assert_eq!(
        d.failure,
        GameRegionFailure::NoRegionFolder,
        "failure is NoRegionFolder"
    );
}

// InstallRules.Region.DefaultInstallsWhenFolderPresent
#[test]
fn region_default_installs_when_folder_present() {
    let d = check_install_region(
        true,
        Some("EUR"),
        false,
        &supported(),
        Some(&["BLES_EUR_folder".to_string()]),
        false,
        false,
    );
    assert!(
        d.can_install,
        "default: the region folder is present, so install"
    );
    assert_eq!(d.region, "EUR", "the chosen region is returned");
}

// InstallRules.Region.LegacyCancelsWhenFolderPresent
#[test]
fn region_legacy_cancels_when_folder_present() {
    // Old code (TransferDialog.cs:881): cancels when a folder for the region IS found. Kept behind the flag only.
    let d = check_install_region(
        true,
        Some("EUR"),
        false,
        &supported(),
        Some(&["EUR".to_string()]),
        false,
        true,
    );
    assert!(!d.can_install, "legacy flag: a present folder cancels");
}

// InstallRules.Region.RememberOnlyWhenSettingOn
#[test]
fn region_remember_only_when_setting_on() {
    let on = check_install_region(
        true,
        Some("USA"),
        false,
        &supported(),
        Some(&["USA".to_string()]),
        true,
        false,
    );
    let off = check_install_region(
        true,
        Some("USA"),
        false,
        &supported(),
        Some(&["USA".to_string()]),
        false,
        false,
    );
    assert!(
        on.remember_region,
        "RememberGameRegions on: the region is remembered (old :889-894)"
    );
    assert!(
        !off.remember_region,
        "RememberGameRegions off: nothing is remembered"
    );
}

// Extra: GameRegionsXboxHdKeyChecks.cs region-side cases (probe/apply rules).
#[test]
fn game_region_planner_probe_and_apply() {
    assert_eq!(probe_path(Some("EUR")), "/dev_hdd0/game/EUR");
    assert_eq!(probe_path(None), "/dev_hdd0/game/");

    let probes = plan_probes(
        "BLUS30001",
        Some(&["USA".to_string(), "".to_string(), "EUR".to_string()]),
    );
    assert_eq!(probes.len(), 2, "blank regions are skipped");
    assert_eq!(probes[0].console_path, "/dev_hdd0/game/USA");

    let detection = plan_detection([
        ("G1", ["A".to_string()].as_slice()),
        ("G2", ["B".to_string(), "C".to_string()].as_slice()),
    ]);
    assert_eq!(
        detection.len(),
        3,
        "detection is game by game, region in order"
    );

    let mut saved = vec![];
    let applied = apply_detected(
        &mut saved,
        &[
            GameRegionProbe {
                game_id: "G1".into(),
                region: "A".into(),
                console_path: String::new(),
            },
            GameRegionProbe {
                game_id: "g1".into(),
                region: "B".into(),
                console_path: String::new(),
            },
            GameRegionProbe {
                game_id: String::new(),
                region: "C".into(),
                console_path: String::new(),
            },
        ],
        true,
    );
    assert_eq!(applied, 2, "empty game ids are skipped");
    assert_eq!(
        saved.len(),
        1,
        "the second hit upserts the same game (last one wins)"
    );
    assert_eq!(saved[0].region.as_deref(), Some("B"));

    assert!(remove_at(&mut saved, 0));
    assert!(!remove_at(&mut saved, 5), "outside the list returns false");
}

// Extra: FindFirstInvalid + message (the Save All check).
#[test]
fn find_first_invalid_row() {
    let rows = [
        GameRegionRow {
            game_id: "G1".into(),
            game_title: "Game One".into(),
            region: "USA".into(),
            supported_regions: supported(),
        },
        GameRegionRow {
            game_id: "G2".into(),
            game_title: "Game Two".into(),
            region: "ASIA".into(),
            supported_regions: supported(),
        },
    ];
    let bad = find_first_invalid(rows.iter()).unwrap();
    assert_eq!(bad.game_id, "G2");
    let msg = invalid_region_message(bad);
    assert!(msg.contains("Game Region: ASIA"));
    assert!(msg.contains("is not supported for Game Title: Game Two"));
    assert!(msg.contains("Please change it to one that's supported for this game."));
}
