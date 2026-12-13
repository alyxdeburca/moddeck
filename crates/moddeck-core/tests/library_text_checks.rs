//! Rust translations of `Tests/SelfCheck/StatusTextChecks.cs` (13),
//! `LibraryStatusTextChecks.cs` and `LibraryStatusFilterChecks.cs` — the
//! status texts the old MainWindow set and the library Status column / filter
//! rules. Every SelfCheckCase becomes a Rust assert with the same meaning.

use std::cell::RefCell;
use std::rc::Rc;

use moddeck_core::library_text::library_status as LibraryStatus;
use moddeck_core::library_text::*;

// -- StatusTextChecks.cs ----------------------------------------------------

// StatusText.ConnectingTo.OldFormat
#[test]
fn status_text_connecting_to_old_format() {
    assert_eq!(
        connecting_to(Some("Bob"), Some("192.168.0.2")),
        "Connecting to: Bob (192.168.0.2)",
        "ConnectingTo"
    );
}

// StatusText.ConnectingTo.NullName
#[test]
fn status_text_connecting_to_null_name() {
    assert_eq!(
        connecting_to(None, Some("192.168.0.2")),
        "Connecting to:  (192.168.0.2)",
        "ConnectingTo null name"
    );
}

// StatusText.Connect.OldDoublePeriod
#[test]
fn status_text_connect_old_double_period() {
    assert_eq!(
        connect_succeeded(),
        "Successfully connected to console..",
        "ConnectSucceeded"
    );
}

// StatusText.Connect.UnableToConnect
#[test]
fn status_text_unable_to_connect() {
    assert_eq!(
        unable_to_connect(),
        "Unable to connect to console.",
        "UnableToConnect"
    );
}

// StatusText.Disconnect.Texts
#[test]
fn status_text_disconnect_texts() {
    assert_eq!(
        disconnecting(),
        "Disconnecting from console.",
        "Disconnecting"
    );
    assert_eq!(
        disconnected(),
        "Successfully disconnected from console.",
        "Disconnected"
    );
}

// StatusText.LogFile.NoErrorDetail
#[test]
fn status_text_log_file_no_detail() {
    assert_eq!(
        log_file_open_failed(),
        "Failed to open Log file...",
        "LogFileOpenFailed"
    );
}

// StatusText.Settings.LoadFailed.ErrorColon
#[test]
fn status_text_settings_load_failed_error_colon() {
    assert_eq!(
        settings_load_failed(Some("boom")),
        "Unable to load application settings data. Error: boom",
        "SettingsLoadFailed"
    );
}

// StatusText.WebMan.BusyAndDone
#[test]
fn status_text_webman_busy_and_done() {
    let expected: [(&str, &str, &str); 7] = [
        (
            "Shutdown",
            "webMAN Commands - Shutting Down Console...",
            "webMAN Commands - Successfully Shutdown Console.",
        ),
        (
            "Restart",
            "webMAN Commands - Restarting Console...",
            "webMAN Commands - Successfully Restarted Console.",
        ),
        (
            "SoftReboot",
            "webMAN Commands - Soft Rebooting Console...",
            "webMAN Commands - Successfully Soft Rebooted Console.",
        ),
        (
            "HardReboot",
            "webMAN Commands - Hard Rebooting Console...",
            "webMAN Commands - Successfully Hard Rebooted Console.",
        ),
        (
            "QuickReboot",
            "webMAN Commands - Quick Rebooting Console...",
            "webMAN Commands - Successfully Quick Rebooted Console.",
        ),
        (
            "OpenGameLauncher",
            "webMAN Commands - Opening Game Launcher...",
            "webMAN Commands - Successfully Opened Game Launcher.",
        ),
        (
            "Launch",
            "webMAN Commands - Launching Game...",
            "webMAN Commands - Successfully Launched Game.",
        ),
    ];
    for (kind, busy, done) in expected {
        assert_eq!(
            webman_busy(Some(kind)).as_deref(),
            Some(busy),
            "{kind} busy"
        );
        assert_eq!(
            webman_done(Some(kind)).as_deref(),
            Some(done),
            "{kind} done"
        );
    }
}

// StatusText.WebMan.Unmount.NoFinalPeriod
#[test]
fn status_text_webman_unmount_no_period() {
    assert_eq!(
        webman_busy(Some("Unmount")).as_deref(),
        Some("webMAN Commands - Unmounting Game..."),
        "Unmount busy"
    );
    assert_eq!(
        webman_done(Some("Unmount")).as_deref(),
        Some("webMAN Commands - Successfully Unmounted Game"),
        "Unmount done"
    );
}

// StatusText.WebMan.UnknownKind.Null
#[test]
fn status_text_webman_unknown_kind() {
    assert!(webman_busy(Some("Nope")).is_none(), "unknown busy is null");
    assert!(webman_done(None).is_none(), "null done is null");
}

// StatusText.WebMan.Notify.Texts
#[test]
fn status_text_webman_notify_texts() {
    assert_eq!(
        NO_MESSAGE_CANCELLED, "No message was entered. Cancelled.",
        "NoMessageCancelled"
    );
    assert_eq!(
        notify_busy(),
        "webMAN Commands - Notifying Message...",
        "NotifyBusy"
    );
    assert_eq!(
        notify_done(Some("hi")),
        "webMAN Commands - Message Notified: hi",
        "NotifyDone"
    );
}

// StatusText.Localised.UsesTheResourceText
#[test]
fn status_text_localised_uses_the_resource_text() {
    // The en_US values: CONNECTING_TO_CONSOLE "Connecting to: {0}",
    // SUCCESS_CONNECTED "Successfully connected to console."
    assert_eq!(
        connecting_to_localised(Some("Connecting to: {0}"), Some("Bob"), Some("192.168.0.2")),
        "Connecting to: Bob (192.168.0.2)",
        "ConnectingTo template"
    );
    assert_eq!(
        connecting_to_localised(Some("Conectando a: {0}"), Some("Bob"), Some("10.0.0.1")),
        "Conectando a: Bob (10.0.0.1)",
        "ConnectingTo other language"
    );
    assert_eq!(
        connect_succeeded_localised(Some("Successfully connected to console.")),
        "Successfully connected to console..",
        "ConnectSucceeded keeps the old double period"
    );
    assert_eq!(
        disconnected_localised(Some("Desconectado.")),
        "Desconectado.",
        "Disconnected localised"
    );
    assert_eq!(
        settings_load_failed_localised(Some("Erro"), Some("boom")),
        "Unable to load application settings data. Erro: boom",
        "SettingsLoadFailed localised word"
    );
}

// StatusText.Localised.NullFallsBackToEnglish
#[test]
fn status_text_localised_null_falls_back_to_english() {
    assert_eq!(
        connecting_to_localised(None, Some("Bob"), Some("192.168.0.2")),
        "Connecting to: Bob (192.168.0.2)",
        "ConnectingTo null template"
    );
    assert_eq!(
        connect_succeeded_localised(None),
        "Successfully connected to console..",
        "ConnectSucceeded null"
    );
    assert_eq!(
        disconnecting_localised(None),
        "Disconnecting from console.",
        "Disconnecting null"
    );
    assert_eq!(
        settings_load_failed_localised(None, Some("boom")),
        "Unable to load application settings data. Error: boom",
        "SettingsLoadFailed null word"
    );
}

// -- LibraryStatusTextChecks.cs ---------------------------------------------

/// Identity translator: returns the fallback, as PageUi.Text does when the key
/// is missing.
fn fallback(key: &str, fallback: &str) -> String {
    let _ = key;
    fallback.to_string()
}

// LibraryStatusText.Display.InstalledFallback
#[test]
fn library_status_text_display_installed_fallback() {
    assert_eq!(
        display(Some(LibraryStatus::INSTALLED), Some(&mut fallback)),
        "Installed",
        "installed, English fallback"
    );
}

// LibraryStatusText.Display.DownloadedFallback
#[test]
fn library_status_text_display_downloaded_fallback() {
    assert_eq!(
        display(Some(LibraryStatus::DOWNLOADED), Some(&mut fallback)),
        "Downloaded",
        "downloaded, English fallback"
    );
}

// LibraryStatusText.Display.NotInstalledOldCapital
#[test]
fn library_status_text_display_not_installed_old_capital() {
    // The filter constant is "Not installed"; the shown text is the old en_US
    // "Not Installed" (LABEL_NOT_INSTALLED).
    assert_eq!(
        display(Some(LibraryStatus::NOT_INSTALLED), Some(&mut fallback)),
        "Not Installed",
        "not installed, old English text"
    );
}

// LibraryStatusText.Display.TranslatedKeyUsed
#[test]
fn library_status_text_display_translated_key_used() {
    let seen = Rc::new(RefCell::new(String::new()));
    let seen_key = seen.clone();
    let mut translate = |key: &str, _fallback: &str| -> String {
        *seen_key.borrow_mut() = key.to_string();
        "Installiert".to_string()
    };
    assert_eq!(
        display(Some(LibraryStatus::INSTALLED), Some(&mut translate)),
        "Installiert",
        "translator result is shown"
    );
    assert_eq!(
        seen.borrow().as_str(),
        "LABEL_INSTALLED",
        "old key passed to the translator"
    );
}

// LibraryStatusText.Display.TransferTextUnchanged
#[test]
fn library_status_text_display_transfer_text_unchanged() {
    assert_eq!(
        display(Some("Verifying..."), Some(&mut fallback)),
        "Verifying...",
        "a text with no key is shown as it is"
    );
}

// LibraryStatusText.Display.TransferStatusesMapped
#[test]
fn library_status_text_display_transfer_statuses_mapped() {
    assert_eq!(
        display(Some(LibraryStatus::DOWNLOADING), Some(&mut fallback)),
        "Downloading",
        "downloading, no ellipsis"
    );
    assert_eq!(
        display(Some(LibraryStatus::INSTALLING), Some(&mut fallback)),
        "Installing",
        "installing, no ellipsis"
    );
    assert_eq!(
        display(Some(LibraryStatus::UNINSTALLING), Some(&mut fallback)),
        "Uninstalling",
        "uninstalling, no ellipsis"
    );
}

// LibraryStatusText.Display.TransferStatusKeysUsed
#[test]
fn library_status_text_display_transfer_status_keys_used() {
    let keys: RefCell<Vec<String>> = RefCell::new(Vec::new());
    let mut record = |key: &str, fallback: &str| -> String {
        keys.borrow_mut().push(key.to_string());
        fallback.to_string()
    };
    display(Some(LibraryStatus::DOWNLOADING), Some(&mut record));
    display(Some(LibraryStatus::INSTALLING), Some(&mut record));
    display(Some(LibraryStatus::UNINSTALLING), Some(&mut record));
    assert_eq!(
        keys.borrow().join(","),
        "DOWNLOADING,INSTALLING,UNINSTALLING",
        "old keys of the row writer (MainWindow.cs:10166)"
    );
}

// LibraryStatusText.Display.NullTranslatorReturnsRaw
#[test]
fn library_status_text_display_null_translator_returns_raw() {
    assert_eq!(
        display(Some(LibraryStatus::INSTALLED), None),
        LibraryStatus::INSTALLED,
        "no translator: raw value"
    );
}

// LibraryStatusText.Display.EmptyIsEmpty
#[test]
fn library_status_text_display_empty_is_empty() {
    assert_eq!(
        display(None, Some(&mut fallback)),
        "",
        "null status shows empty text"
    );
}

// LibraryFilterChoice.ValueOf.ChoiceGivesValue
#[test]
fn library_filter_choice_value_of_choice_gives_value() {
    let choice = LibraryFilterChoice::new(LibraryStatus::NOT_INSTALLED, "Not Installed");
    assert_eq!(
        value_of(Some(FilterItem::Choice(&choice))).as_deref(),
        Some(LibraryStatus::NOT_INSTALLED),
        "filter matches the raw value"
    );
    assert_eq!(
        choice.to_string(),
        "Not Installed",
        "drop-down shows the text"
    );
}

// LibraryFilterChoice.ValueOf.StringGivesItself
#[test]
fn library_filter_choice_value_of_string_gives_itself() {
    assert_eq!(
        value_of(Some(FilterItem::Text("Category"))).as_deref(),
        Some("Category"),
        "plain string item"
    );
}

// LibraryFilterChoice.ValueOf.NullGivesNull
#[test]
fn library_filter_choice_value_of_null_gives_null() {
    assert!(value_of(None).is_none(), "no item");
}

// -- LibraryStatusFilterChecks.cs -------------------------------------------

// LibraryStatusFilter.DownloadedIncludesInstalled
#[test]
fn library_status_filter_downloaded_includes_installed() {
    assert!(
        filter_matches(
            Some(LibraryStatus::INSTALLED),
            true,
            Some(LibraryStatus::DOWNLOADED)
        ),
        "installed and downloaded counts as downloaded"
    );
}

// LibraryStatusFilter.DownloadedOnly
#[test]
fn library_status_filter_downloaded_only() {
    assert!(
        filter_matches(
            Some(LibraryStatus::DOWNLOADED),
            true,
            Some(LibraryStatus::DOWNLOADED)
        ),
        "downloaded, not installed"
    );
}

// LibraryStatusFilter.DownloadedExcludesNotDownloaded
#[test]
fn library_status_filter_downloaded_excludes_not_downloaded() {
    assert!(
        !filter_matches(
            Some(LibraryStatus::NOT_INSTALLED),
            false,
            Some(LibraryStatus::DOWNLOADED)
        ),
        "not downloaded is left out"
    );
}

// LibraryStatusFilter.NotInstalledIncludesDownloaded
#[test]
fn library_status_filter_not_installed_includes_downloaded() {
    assert!(
        filter_matches(
            Some(LibraryStatus::DOWNLOADED),
            true,
            Some(LibraryStatus::NOT_INSTALLED)
        ),
        "downloaded but not installed is not installed"
    );
}

// LibraryStatusFilter.NotInstalledExcludesInstalled
#[test]
fn library_status_filter_not_installed_excludes_installed() {
    assert!(
        !filter_matches(
            Some(LibraryStatus::INSTALLED),
            true,
            Some(LibraryStatus::NOT_INSTALLED)
        ),
        "installed is left out"
    );
}

// LibraryStatusFilter.InstalledOnly
#[test]
fn library_status_filter_installed_only() {
    assert!(
        filter_matches(
            Some(LibraryStatus::INSTALLED),
            false,
            Some(LibraryStatus::INSTALLED)
        ),
        "installed passes"
    );
    assert!(
        !filter_matches(
            Some(LibraryStatus::DOWNLOADED),
            true,
            Some(LibraryStatus::INSTALLED)
        ),
        "downloaded only is left out"
    );
}

// LibraryStatusFilter.EmptyChoiceSelectsAll
#[test]
fn library_status_filter_empty_choice_selects_all() {
    assert!(
        filter_matches(Some(LibraryStatus::NOT_INSTALLED), false, None),
        "null choice selects everything"
    );
    assert!(
        filter_matches(Some(LibraryStatus::NOT_INSTALLED), false, Some("")),
        "empty choice selects everything"
    );
}

// LibraryStatusFilter.OtherChoiceIsEqualityIgnoringCase
#[test]
fn library_status_filter_other_choice_is_equality_ignoring_case() {
    assert!(
        filter_matches(Some("Downloading..."), false, Some("downloading...")),
        "other text compares ignoring case"
    );
    // "Uninstalling..." is not one of the rule's own choices, so it reaches
    // the equality branch. (A check with "Installed" would pass by the
    // Installed rule, not by equality.)
    assert!(
        !filter_matches(Some("Downloading..."), false, Some("Uninstalling...")),
        "different text is left out"
    );
}
