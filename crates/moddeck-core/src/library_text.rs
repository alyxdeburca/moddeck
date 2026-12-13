//! Status-bar texts the old MainWindow set (`src/ModDeck Mono/Services/Extra/
//! StatusTexts.cs`) and the library Status column / Status filter texts and
//! rules (`src/ModDeck Mono/Forms/Pages/Library/LibrarySupport.cs`:
//! `LibraryStatus`, `LibraryStatusText`, `LibraryStatusFilter`,
//! `LibraryFilterChoice`).
//!
//! English texts are the literals the old code had (typos included — note the
//! old double period in `connect_succeeded`). Pure: no UI, no resource lookup,
//! no file or network access; localisation is passed in as a translator.

// ---------------------------------------------------------------------------
// StatusTexts (Services/Extra/StatusTexts.cs)
// ---------------------------------------------------------------------------

/// Old MainWindow.cs:1011: an empty notify message cancels.
pub const NO_MESSAGE_CANCELLED: &str = "No message was entered. Cancelled.";

/// Old MainWindow.cs:1096 formats CONNECTING_TO_CONSOLE ("Connecting to: {0}",
/// en_US) with "Name (Address)".
pub fn connecting_to(console_name: Option<&str>, address: Option<&str>) -> String {
    format!(
        "Connecting to: {} ({})",
        console_name.unwrap_or_default(),
        address.unwrap_or_default()
    )
}

/// Old MainWindow.cs:1248 appends "." to SUCCESS_CONNECTED, whose en_US value
/// already ends in a period. The old bar therefore shows two periods. Kept for
/// parity; the owner may decide to drop one.
pub fn connect_succeeded() -> String {
    "Successfully connected to console..".to_string()
}

/// Localised form of [`connecting_to`]: `template` is the CONNECTING_TO_CONSOLE
/// text ("Connecting to: {0}"), and the argument is "name (address)", as the
/// old MainWindow.cs:1096 passed it. A `None` template gives the English text.
pub fn connecting_to_localised(
    template: Option<&str>,
    console_name: Option<&str>,
    address: Option<&str>,
) -> String {
    let argument = format!(
        "{} ({})",
        console_name.unwrap_or_default(),
        address.unwrap_or_default()
    );
    // C# string.Format leaves unknown/garbage templates alone only in newer
    // runtimes; the old code's templates always carry exactly "{0}", so a
    // simple replace of the first "{0}" mirrors the real input space.
    let template = template.unwrap_or("Connecting to: {0}");
    template.replacen("{0}", &argument, 1)
}

/// Localised [`connect_succeeded`]: the SUCCESS_CONNECTED text plus "." (old
/// MainWindow.cs:1248). A `None` text gives the English text.
pub fn connect_succeeded_localised(success_connected_text: Option<&str>) -> String {
    format!(
        "{}.",
        success_connected_text.unwrap_or("Successfully connected to console.")
    )
}

/// Localised disconnecting text (DISCONNECTING_FROM_CONSOLE, old
/// MainWindow.cs:1289).
pub fn disconnecting_localised(text: Option<&str>) -> String {
    text.unwrap_or("Disconnecting from console.").to_string()
}

/// Localised disconnected text (SUCCESS_DISCONNECTED, old MainWindow.cs:1336).
pub fn disconnected_localised(text: Option<&str>) -> String {
    text.unwrap_or("Successfully disconnected from console.")
        .to_string()
}

/// Localised settings-load failure: "Unable to load application settings data.
/// " + ERROR + ": " + message (MainWindow.cs:10572). `error_word` is the ERROR
/// text; `None` gives "Error".
pub fn settings_load_failed_localised(error_word: Option<&str>, message: Option<&str>) -> String {
    format!(
        "Unable to load application settings data. {}: {}",
        error_word.unwrap_or("Error"),
        message.unwrap_or_default()
    )
}

/// Old MainWindow.cs:1267 (UNABLE_TO_CONNECT). The exception goes to the error
/// dialog, not the bar.
pub fn unable_to_connect() -> String {
    "Unable to connect to console.".to_string()
}

/// Old MainWindow.cs:1289 (DISCONNECTING_FROM_CONSOLE).
pub fn disconnecting() -> String {
    "Disconnecting from console.".to_string()
}

/// Old MainWindow.cs:1336 (SUCCESS_DISCONNECTED).
pub fn disconnected() -> String {
    "Successfully disconnected from console.".to_string()
}

/// Old MainWindow.cs:759. The bar text has no error detail; the error only
/// goes to a message box.
pub fn log_file_open_failed() -> String {
    "Failed to open Log file...".to_string()
}

/// Old MainWindow.cs:10572: "Unable to load application settings data. " +
/// ERROR ("Error") + ": " + message.
pub fn settings_load_failed(message: Option<&str>) -> String {
    format!(
        "Unable to load application settings data. Error: {}",
        message.unwrap_or_default()
    )
}

/// Busy text for a webMAN command kind, or `None` when the kind is not one of
/// the known kinds.
pub fn webman_busy(kind: Option<&str>) -> Option<String> {
    webman_text(kind, true)
}

/// Done text for a webMAN command kind, or `None` when the kind is not one of
/// the known kinds.
pub fn webman_done(kind: Option<&str>) -> Option<String> {
    webman_text(kind, false)
}

/// Old MainWindow.cs:1015.
pub fn notify_busy() -> String {
    "webMAN Commands - Notifying Message...".to_string()
}

/// Old MainWindow.cs:1017.
pub fn notify_done(message: Option<&str>) -> String {
    format!(
        "webMAN Commands - Message Notified: {}",
        message.unwrap_or_default()
    )
}

/// The webMAN command kinds of the old MainWindow (source lines in comments).
fn webman_text(kind: Option<&str>, busy: bool) -> Option<String> {
    let text = match kind? {
        // Old MainWindow.cs:857 and :859.
        "Shutdown" => {
            if busy {
                "webMAN Commands - Shutting Down Console..."
            } else {
                "webMAN Commands - Successfully Shutdown Console."
            }
        }
        // Old MainWindow.cs:865 and :867.
        "Restart" => {
            if busy {
                "webMAN Commands - Restarting Console..."
            } else {
                "webMAN Commands - Successfully Restarted Console."
            }
        }
        // Old MainWindow.cs:873 and :875.
        "SoftReboot" => {
            if busy {
                "webMAN Commands - Soft Rebooting Console..."
            } else {
                "webMAN Commands - Successfully Soft Rebooted Console."
            }
        }
        // Old MainWindow.cs:881 and :883.
        "HardReboot" => {
            if busy {
                "webMAN Commands - Hard Rebooting Console..."
            } else {
                "webMAN Commands - Successfully Hard Rebooted Console."
            }
        }
        // Old MainWindow.cs:889 and :891.
        "QuickReboot" => {
            if busy {
                "webMAN Commands - Quick Rebooting Console..."
            } else {
                "webMAN Commands - Successfully Quick Rebooted Console."
            }
        }
        // Old MainWindow.cs:897 and :901.
        "OpenGameLauncher" => {
            if busy {
                "webMAN Commands - Opening Game Launcher..."
            } else {
                "webMAN Commands - Successfully Opened Game Launcher."
            }
        }
        // Old MainWindow.cs:993 and :995. The old done text has no final period.
        "Unmount" => {
            if busy {
                "webMAN Commands - Unmounting Game..."
            } else {
                "webMAN Commands - Successfully Unmounted Game"
            }
        }
        // Old MainWindow.cs:1000 and :1002.
        "Launch" => {
            if busy {
                "webMAN Commands - Launching Game..."
            } else {
                "webMAN Commands - Successfully Launched Game."
            }
        }
        _ => return None,
    };
    Some(text.to_string())
}

// ---------------------------------------------------------------------------
// LibraryStatus / LibraryStatusText / LibraryStatusFilter / LibraryFilterChoice
// (Forms/Pages/Library/LibrarySupport.cs)
// ---------------------------------------------------------------------------

/// The status texts of the Status column and the Status filter (old
/// LABEL_INSTALLED and so on).
pub mod library_status {
    pub const INSTALLED: &str = "Installed";
    pub const DOWNLOADED: &str = "Downloaded";
    pub const NOT_INSTALLED: &str = "Not installed";
    pub const DOWNLOADING: &str = "Downloading...";
    pub const INSTALLING: &str = "Installing...";
    pub const UNINSTALLING: &str = "Uninstalling...";
}

/// The text shown for a status. The row and the Status filter keep the English
/// constants (filtering matches them), and only the display uses the old
/// localized labels: LABEL_INSTALLED, LABEL_DOWNLOADED and LABEL_NOT_INSTALLED
/// (en_US.resx: "Installed", "Downloaded", "Not Installed"), and the transfer
/// texts DOWNLOADING, INSTALLING and UNINSTALLING. Other texts are shown as
/// they are. Pure: the translator is passed in.
///
/// The C# `Func<string, string, string>` translator becomes a callback that
/// receives the resource key and the English fallback; a `None` translator
/// returns the raw status.
/// The C# `Func<string, string, string>` translator becomes a callback that
/// receives the resource key and the English fallback; a `None` translator
/// returns the raw status.
type Translator<'a> = &'a mut dyn FnMut(&str, &str) -> String;

pub fn display(status: Option<&str>, translate: Option<Translator<'_>>) -> String {
    let status = match status {
        None => return String::new(),
        Some("") => return String::new(),
        Some(s) => s,
    };
    let translate = match translate {
        None => return status.to_string(),
        Some(t) => t,
    };

    match status {
        library_status::INSTALLED => translate("LABEL_INSTALLED", "Installed"),
        library_status::DOWNLOADED => translate("LABEL_DOWNLOADED", "Downloaded"),
        library_status::NOT_INSTALLED => translate("LABEL_NOT_INSTALLED", "Not Installed"),
        // Transfer texts: the old row writer used DOWNLOADING, INSTALLING and
        // UNINSTALLING (MainWindow.cs:10166). en_US.resx has INSTALLING
        // "Installing" and UNINSTALLING "Uninstalling"; it has no DOWNLOADING
        // key, so "Downloading" (LABEL_DOWNLOADING) is the English fallback.
        // The old text has no "..." suffix.
        library_status::DOWNLOADING => translate("DOWNLOADING", "Downloading"),
        library_status::INSTALLING => translate("INSTALLING", "Installing"),
        library_status::UNINSTALLING => translate("UNINSTALLING", "Uninstalling"),
        _ => status.to_string(),
    }
}

/// The Status drop-down rule, as the old filters applied it
/// (MainWindow.cs:6170-6200): "Downloaded" selects every downloaded item
/// (installed or not); "Installed" selects installed items; "Not installed"
/// selects every item that is not installed (downloaded or not). A `None` or
/// empty choice selects everything. Pure.
pub fn filter_matches(status: Option<&str>, downloaded: bool, choice: Option<&str>) -> bool {
    let choice = match choice {
        None => return true,
        Some("") => return true,
        Some(c) => c,
    };

    // C# string.Equals(status, Installed, Ordinal): a null status is not equal.
    let installed = status == Some(library_status::INSTALLED);
    match choice {
        library_status::DOWNLOADED => downloaded,
        library_status::INSTALLED => installed,
        library_status::NOT_INSTALLED => !installed,
        // C# string.Equals(status, choice, OrdinalIgnoreCase): a null status
        // never equals any choice text.
        _ => match status {
            Some(s) => s.eq_ignore_ascii_case(choice),
            None => false,
        },
    }
}

/// A filter drop-down item whose shown text differs from the value the filter
/// matches (used for the Status filter). In C# the drop-down held plain
/// `object`s: either a `LibraryFilterChoice` or a plain string item; Rust
/// models that as this enum.
pub enum FilterItem<'a> {
    /// A `LibraryFilterChoice` item.
    Choice(&'a LibraryFilterChoice),
    /// A plain string item.
    Text(&'a str),
}

/// C# `LibraryFilterChoice`: a drop-down item with a `Value` (what the filter
/// matches) and a `Text` (what the drop-down shows, via `ToString`).
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct LibraryFilterChoice {
    value: String,
    text: String,
}

impl LibraryFilterChoice {
    pub fn new(value: impl Into<String>, text: impl Into<String>) -> Self {
        Self {
            value: value.into(),
            text: text.into(),
        }
    }

    pub fn value(&self) -> &str {
        &self.value
    }

    pub fn text(&self) -> &str {
        &self.text
    }
}

impl std::fmt::Display for LibraryFilterChoice {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        // C# override ToString(): the drop-down shows the text.
        f.write_str(&self.text)
    }
}

/// C# `LibraryFilterChoice.ValueOf(object item)`: the value of a choice item,
/// the item itself for a plain string item, `None` for no item.
pub fn value_of(item: Option<FilterItem<'_>>) -> Option<String> {
    match item {
        Some(FilterItem::Choice(choice)) => Some(choice.value.clone()),
        Some(FilterItem::Text(text)) => Some(text.to_string()),
        None => None,
    }
}
