//! Runtime/startup rules (Rust port of the runtime modules the SelfCheck
//! families `UpdateNotifierChecks`, `StartupGateChecks`, `LogRetentionChecks`,
//! `RefreshStatusRuleChecks`, `ModDeckUpdaterChecks` and the offline slice of
//! `IntegrationChecks` exercise):
//!
//! - `Runtime/Startup/UpdateFeed.cs` (UpdateVersion, UpdateFeed) and the pure
//!   parts of `Runtime/Startup/UpdateNotifier.cs`
//! - `Runtime/Startup/{MaintenanceGate,WhatsNewPolicy,StartupStatusCheck,
//!   IdleStatusTimer,CurrentGamePoller}.cs` — the pure logic only; the network
//!   request, the WinForms timer and the mutex stay with the host
//! - `Runtime/LogRetentionPlanner.cs` and `Runtime/FileErrorLog.cs`
//! - `Database/Client/RefreshStatusRule.cs`
//! - the pure parts of `Runtime/Startup/ModDeckUpdater.cs` (tag normalisation,
//!   host allowlist, release JSON, sha256sum parsing, SHA-256, safe zip
//!   staging, swap-and-relaunch script)
//! - the offline path helpers `IntegrationChecks` needs:
//!   `Extensions/IoExtensions.cs` (GetFullPath, GetNextFileName,
//!   DeleteDirectory) and the download-path helpers on `TrainerGameItem` /
//!   `GameSaveItemData`
//!
//! Network is never used: every function here is a pure decision or touches
//! only the local file system.

use anyhow::Result;
use jiff::ZonedDateTime;
use quick_xml::events::Event;
use std::collections::HashSet;
use std::io::Read as _;
use std::io::Write as _;
use std::path::Path;

// ====================================================================================================
// UpdateVersion + UpdateFeed (Runtime/Startup/UpdateFeed.cs)
// ====================================================================================================

pub mod update_feed {
    use super::*;

    /// Result of comparing two version texts. [`VersionRelation::Invalid`]
    /// covers an empty text, a non-numeric or extra part, or a number too
    /// large for the limit. Only [`VersionRelation::Newer`] means the update
    /// notice should show.
    #[derive(Debug, Clone, Copy, PartialEq, Eq)]
    pub enum VersionRelation {
        Invalid = 0,
        Older = 1,
        Same = 2,
        Newer = 3,
    }

    /// Longest version text accepted, in characters (`UpdateVersion.MaxVersionLength`).
    pub const MAX_VERSION_LENGTH: usize = 40;

    /// Largest feed body accepted, in bytes (`UpdateFeed.MaxFeedBytes`).
    pub const MAX_FEED_BYTES: usize = 65536;

    /// Largest feed text accepted, in characters (`UpdateFeed.MaxFeedCharacters`).
    pub const MAX_FEED_CHARACTERS: usize = 65536;

    /// Port of `UpdateVersion.TryParse`: parses 2 to 4 dot-separated numbers,
    /// each 1 to 9 ASCII digits, into four parts (missing parts are zero).
    /// Rejects spaces, signs, letters, suffixes such as `-beta`, empty parts
    /// and more than four parts. `None` is the null text.
    pub fn try_parse(text: Option<&str>) -> Option<[u64; 4]> {
        let text = text?;
        if text.is_empty() || text.chars().count() > MAX_VERSION_LENGTH {
            return None;
        }

        let pieces: Vec<&str> = text.split('.').collect();
        if pieces.len() < 2 || pieces.len() > 4 {
            return None;
        }

        let mut result = [0u64; 4];
        for (i, piece) in pieces.iter().enumerate() {
            let piece = *piece;
            let length = piece.chars().count();
            if length == 0 || length > 9 {
                return None;
            }

            let mut value: u64 = 0;
            for c in piece.chars() {
                if !c.is_ascii_digit() {
                    return None;
                }
                value = (value * 10) + u64::from(c as u8 - b'0');
            }
            result[i] = value;
        }

        Some(result)
    }

    /// Port of `UpdateVersion.Compare(running, latest)`: returns
    /// [`VersionRelation::Newer`] only when the feed version (`latest`) is
    /// larger than the running version. Parts compare as numbers, so 1.2.10 is
    /// newer than 1.2.3; missing parts count as zero.
    pub fn compare(running: Option<&str>, latest: Option<&str>) -> VersionRelation {
        let (Some(running_parts), Some(latest_parts)) = (try_parse(running), try_parse(latest))
        else {
            return VersionRelation::Invalid;
        };

        for i in 0..4 {
            if running_parts[i] != latest_parts[i] {
                return if running_parts[i] < latest_parts[i] {
                    VersionRelation::Newer
                } else {
                    VersionRelation::Older
                };
            }
        }

        VersionRelation::Same
    }

    /// Port of `UpdateFeedResult` — the outcome of reading the update feed
    /// (update.xml). When [`UpdateFeedResult::accepted`] is false,
    /// [`UpdateFeedResult::error`] says why. [`UpdateFeedResult::download_url`]
    /// is informational: the notifier never starts it.
    #[derive(Debug, Clone, Default, PartialEq, Eq)]
    pub struct UpdateFeedResult {
        pub accepted: bool,
        /// Some refusal reason when not accepted (None when accepted).
        pub error: Option<String>,
        /// The feed version text, trimmed and already checked by [`try_parse`].
        pub version: Option<String>,
        /// The feed url when it is an absolute https address; otherwise None.
        pub download_url: Option<String>,
        /// True when the feed says so. Read but not acted on.
        pub mandatory: bool,
    }

    fn refuse(message: impl Into<String>) -> UpdateFeedResult {
        UpdateFeedResult {
            accepted: false,
            error: Some(message.into()),
            version: None,
            download_url: None,
            mandatory: false,
        }
    }

    /// Port of `UpdateFeed.ParseText(xml)` — the default character limit.
    pub fn parse_text(xml: Option<&str>) -> UpdateFeedResult {
        parse_text_with_limit(xml, MAX_FEED_CHARACTERS)
    }

    /// Port of `UpdateFeed.ParseText(xml, maxCharacters)`: text longer than
    /// `max_characters` is refused before the parser starts.
    pub fn parse_text_with_limit(xml: Option<&str>, max_characters: usize) -> UpdateFeedResult {
        let Some(xml) = xml else {
            return refuse("The update feed is empty.");
        };
        if xml.is_empty() {
            return refuse("The update feed is empty.");
        }
        if xml.chars().count() > max_characters {
            return refuse("The update feed is larger than the limit.");
        }
        read_item(xml)
    }

    /// Port of `UpdateFeed.ParseBytes(data)`: a body larger than
    /// [`MAX_FEED_BYTES`] is refused before the parser starts. The C# reader
    /// reads the declared encoding; here a non-UTF-8 body is refused like any
    /// parse error.
    pub fn parse_bytes(data: Option<&[u8]>) -> UpdateFeedResult {
        let Some(data) = data else {
            return refuse("The update feed is empty.");
        };
        if data.is_empty() {
            return refuse("The update feed is empty.");
        }
        if data.len() > MAX_FEED_BYTES {
            return refuse("The update feed is larger than the limit.");
        }
        match std::str::from_utf8(data) {
            Ok(text) => read_item(text),
            Err(error) => refuse(format!("The update feed was refused: {error}")),
        }
    }

    fn read_item(xml: &str) -> UpdateFeedResult {
        // The C# settings: DtdProcessing.Prohibit, no resolver. Any DOCTYPE is
        // refused, so no entity can be declared, expanded or fetched. quick-xml
        // hands entity references over as `Event::GeneralRef`; predefined ones
        // (and character references) are expanded here like XmlReader did, and
        // every declared-entity reference is refused.
        let mut reader = quick_xml::Reader::from_str(xml);
        let mut buf = Vec::new();

        let mut root: Option<String> = None;
        // (name, accumulated text) for open elements; only depth-2 (direct
        // children of the root) texts are kept, as XElement.Value would give.
        let mut stack: Vec<(String, String)> = Vec::new();
        let mut children: Vec<(String, String)> = Vec::new();

        loop {
            let event = match reader.read_event_into(&mut buf) {
                Ok(event) => event,
                Err(error) => return refuse(format!("The update feed was refused: {error}")),
            };
            match event {
                Event::Eof => break,
                Event::DocType(_) => {
                    return refuse("The update feed was refused: a DOCTYPE is not allowed.");
                }
                Event::Start(e) => {
                    let name = String::from_utf8_lossy(e.name().as_ref()).to_string();
                    stack.push((name, String::new()));
                }
                Event::Empty(e) => {
                    let name = String::from_utf8_lossy(e.name().as_ref()).to_string();
                    if stack.is_empty() {
                        root = Some(name);
                    } else {
                        children.push((name, String::new()));
                    }
                }
                Event::End(_) => match stack.pop() {
                    Some((name, text)) => {
                        if stack.is_empty() {
                            root = Some(name);
                        } else {
                            children.push((name, text));
                        }
                    }
                    None => {
                        return refuse(
                            "The update feed was refused: mismatched closing tag.".to_string(),
                        );
                    }
                },
                Event::Text(t) => {
                    if let Some(top) = stack.last_mut() {
                        let decoded = t.xml_content().unwrap_or_default();
                        top.1.push_str(&decoded);
                    }
                }
                Event::CData(t) => {
                    if let Some(top) = stack.last_mut() {
                        let decoded = t.xml_content().unwrap_or_default().to_string();
                        top.1.push_str(&decoded);
                    }
                }
                Event::GeneralRef(r) => {
                    // Character references and the five predefined entities are
                    // expanded inline; anything else means a declared entity,
                    // which DtdProcessing.Prohibit refuses.
                    let name = String::from_utf8_lossy(r.as_ref()).to_string();
                    let resolved = if let Ok(Some(c)) = r.resolve_char_ref() {
                        Some(c.to_string())
                    } else {
                        quick_xml::escape::resolve_predefined_entity(&name).map(str::to_string)
                    };
                    match resolved {
                        Some(text) => {
                            if let Some(top) = stack.last_mut() {
                                top.1.push_str(&text);
                            }
                        }
                        None => {
                            return refuse(format!(
                                "The update feed was refused: entity reference '&{name};' is not allowed."
                            ));
                        }
                    }
                }
                // IgnoreComments and IgnoreProcessingInstructions in the C#.
                Event::Comment(_) | Event::PI(_) => {}
                Event::Decl(_) => {}
            }
            buf.clear();
        }

        let root = match root {
            Some(root) if root == "item" => root,
            _ => return refuse("The root element of the update feed is not item."),
        };
        let _ = root;

        let version = child_text(&children, "version");
        if try_parse(version.as_deref()).is_none() {
            return refuse("The version in the update feed is missing or not numeric.");
        }

        let url = child_text(&children, "url");
        let download_url = url.filter(|u| u.starts_with("https://") || u.starts_with("HTTPS://"));
        let mandatory = child_text(&children, "mandatory")
            .is_some_and(|text| text.eq_ignore_ascii_case("true"));

        UpdateFeedResult {
            accepted: true,
            error: None,
            version,
            download_url,
            mandatory,
        }
    }

    fn child_text(children: &[(String, String)], name: &str) -> Option<String> {
        children
            .iter()
            .find(|(child, _)| child == name)
            .map(|(_, text)| text.trim().to_string())
    }

    /// Port of `UpdateNotifier`'s pure surface: the page opened when the user
    /// chooses to view the latest ModDeck release, and the request strings.
    pub const RELEASES_PAGE: &str = "https://github.com/alyxdeburca/moddeck/releases/latest";
    pub const REQUEST_TIMEOUT_MS: i64 = 10000;
}

// ====================================================================================================
// WhatsNewPolicy (Runtime/Startup/WhatsNewPolicy.cs)
// ====================================================================================================

pub mod whats_new {

    /// Title shown in the window caption (same text as the old app).
    pub const TITLE: &str = "Change Log - What's New";

    /// Port of `WhatsNewPolicy.ShouldShow`: the step runs only inside the
    /// internet branch, and only when the flag is set.
    pub fn should_show(internet_branch_entered: bool, first_time_open_after_update: bool) -> bool {
        internet_branch_entered && first_time_open_after_update
    }

    /// Port of `WhatsNewPolicy.ShouldShowForVersion`: true when the What's New
    /// dialog has not been shown for this version (Q-033, Q-034, Q-086). The
    /// version last shown is kept in `SettingsData.LastSeenVersion`.
    pub fn should_show_for_version(
        last_seen_version: Option<&str>,
        current_version: Option<&str>,
    ) -> bool {
        match current_version {
            Some(current) if !current.is_empty() => last_seen_version != Some(current),
            _ => false,
        }
    }

    /// Port of `WhatsNewPolicy.FlagAfterShow`: the flag value to store after
    /// the What's New step has run. The old code cleared it before showing the
    /// dialog, so it is false even if the dialog fails.
    pub fn flag_after_show() -> bool {
        false
    }

    /// Port of `WhatsNewPolicy.FormatBody`: release body with each "- "
    /// replaced by "• ", as the old app did. None when the body is None; the
    /// caller must not show the dialog then.
    pub fn format_body(body: Option<&str>) -> Option<String> {
        body.map(|b| b.replace("- ", "• "))
    }
}

// ====================================================================================================
// MaintenanceGate (Runtime/Startup/MaintenanceGate.cs)
// ====================================================================================================

pub mod maintenance_gate {

    /// Port of `MaintenanceDecision` — the startup server-maintenance decision.
    /// Both fields are true or both false; [`request_exit`] only asks the
    /// caller to exit, it does not stop startup.
    #[derive(Debug, Clone, Copy, PartialEq, Eq)]
    pub struct MaintenanceDecision {
        pub show_maintenance_message: bool,
        pub request_exit: bool,
    }

    /// Port of `MaintenanceGate.Decide(internetAvailable, statusOk)`:
    /// maintenance only when there is internet and the status is not OK.
    /// Old rule: the check only runs when an internet connection is detected,
    /// and maintenance applies when the status check did not return OK.
    pub fn decide(internet_available: bool, status_ok: bool) -> MaintenanceDecision {
        let maintenance = internet_available && !status_ok;
        MaintenanceDecision {
            show_maintenance_message: maintenance,
            request_exit: maintenance,
        }
    }
}

// ====================================================================================================
// StartupStatusCheck (Runtime/Startup/StartupStatusCheck.cs) — pure parts
// ====================================================================================================

pub mod startup_status {
    /// Port of `ServerStatus`. Only [`ServerStatus::Maintenance`] is an
    /// explicit maintenance signal (a readable status body that is not "OK").
    /// [`ServerStatus::Unreachable`] (network failure, timeout, HTTP error)
    /// means offline (D-62): the caller keeps the app open and never treats it
    /// as maintenance.
    #[derive(Debug, Clone, Copy, PartialEq, Eq)]
    pub enum ServerStatus {
        Up,
        Maintenance,
        Unreachable,
    }

    /// User-Agent sent with the status request (same string as the old app).
    pub const USER_AGENT: &str = "ModDeck-CheckDatabaseStatus";

    /// Default request timeout (Q-011): 15 s, so an unreachable server does
    /// not stall Linux startup for the 100 s the old default allowed.
    pub const DEFAULT_TIMEOUT_MS: i64 = 15000;

    /// The pure body rule (MainWindow.cs:353-357): the body "OK" (ignoring
    /// case, no trimming) means up, any other readable body of a successful
    /// response means maintenance. The network caller maps failures to
    /// [`ServerStatus::Unreachable`].
    pub fn status_from_body(body: Option<&str>) -> ServerStatus {
        match body {
            Some(body) if body.eq_ignore_ascii_case("OK") => ServerStatus::Up,
            _ => ServerStatus::Maintenance,
        }
    }
}

// ====================================================================================================
// IdleStatusTimer (Runtime/Startup/IdleStatusTimer.cs) — pure parts
// ====================================================================================================

pub mod idle_timer {

    /// Interval of the old timer (StatusIdleTimer.Interval = 15000).
    pub const DEFAULT_INTERVAL_MS: i64 = 15000;

    fn system_clock() -> i64 {
        std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .map(|d| d.as_millis() as i64)
            .unwrap_or(0)
    }

    /// Port of `IdleStatusTimer`, the pure (poll-driven) part only. The C#
    /// type also creates a `System.Threading.Timer` when
    /// `useBackgroundTimer` is true; the background timer belongs to the host
    /// process, so this port drives the timer with [`IdleStatusTimer::poll`],
    /// exactly as the C# tests did (`useBackgroundTimer: false`). No lock is
    /// needed here: the C# `_gate` protected a shared event field, and this
    /// port raises no events.
    ///
    /// Construction opens nothing and reads no clock: the clock is read only
    /// in [`IdleStatusTimer::start`] and [`IdleStatusTimer::poll`].
    pub struct IdleStatusTimer {
        interval: i64,
        clock: Box<dyn Fn() -> i64>,
        running: bool,
        disposed: bool,
        generation: u32,
        next_due: i64,
    }

    impl IdleStatusTimer {
        /// Creates a stopped timer. `interval` None uses
        /// [`DEFAULT_INTERVAL_MS`] and must be greater than zero (the C#
        /// threw `ArgumentOutOfRangeException`). `clock` None uses the system
        /// clock in milliseconds.
        pub fn new(interval: Option<i64>, clock: Option<Box<dyn Fn() -> i64>>) -> Self {
            let interval = interval.unwrap_or(DEFAULT_INTERVAL_MS);
            assert!(interval > 0, "The interval must be greater than zero.");
            IdleStatusTimer {
                interval,
                clock: clock.unwrap_or_else(|| Box::new(system_clock)),
                running: false,
                disposed: false,
                generation: 0,
                next_due: 0,
            }
        }

        /// True between [`IdleStatusTimer::start`] and
        /// [`IdleStatusTimer::stop`].
        pub fn is_running(&self) -> bool {
            self.running
        }

        /// Starts the timer. Does nothing when it is already running (setting
        /// Timer.Enabled = true twice did nothing either). The first tick
        /// comes one interval after the call, as with the old timer.
        pub fn start(&mut self) {
            if self.disposed {
                panic!("IdleStatusTimer disposed");
            }
            if self.running {
                return;
            }
            self.running = true;
            self.generation += 1;
            self.next_due = (self.clock)() + self.interval;
        }

        /// Stops the timer. A tick already in flight is dropped (no background
        /// timer here). Safe to call when stopped.
        pub fn stop(&mut self) {
            self.running = false;
            self.generation += 1;
        }

        /// Stop followed by start, so the next tick is one full interval away
        /// (the old Stop(); Start(); pair).
        pub fn restart(&mut self) {
            self.stop();
            self.start();
        }

        /// Port of `IdleStatusTimer.Poll`: returns true when the timer is
        /// running and a full interval has passed since the last tick (or the
        /// start). Missed ticks are not replayed: at most one tick is raised
        /// per call, and the next one is one interval after now (a WinForms
        /// timer coalesced ticks as well).
        pub fn poll(&mut self) -> bool {
            if self.disposed || !self.running {
                return false;
            }

            let now = (self.clock)();

            // Clock moved backwards: do not wait longer than one interval.
            if self.next_due - now > self.interval {
                self.next_due = now + self.interval;
            }

            if now < self.next_due {
                return false;
            }

            self.next_due = now + self.interval;
            true
        }

        /// Time left until the next tick in ms, or None when stopped. Never
        /// negative.
        pub fn time_until_next_tick(&self) -> Option<i64> {
            if !self.running {
                return None;
            }
            Some((self.next_due - (self.clock)()).max(0))
        }

        /// Port of `IdleStatusTimer.Dispose` for the pure timer: stops and
        /// marks the instance unusable. (The background timer is released by
        /// the host; in Rust dropping the value does the same.)
        pub fn dispose(&mut self) {
            if self.disposed {
                return;
            }
            self.stop();
            self.disposed = true;
        }
    }

    /// Port of `IdleStatusTimer.ShouldRestart` — the old restart rule
    /// (MainWindow.SetStatus, lines 10475-10478): the timer is restarted only
    /// when an exception accompanies the status and the status is not the
    /// idling text. A plain status change without an exception does NOT reset
    /// the timer, which matches the old app (quirk recorded, not fixed).
    /// `exception` is the "is there an exception" half of the null test.
    pub fn should_restart(
        status: Option<&str>,
        idling_text: Option<&str>,
        exception: bool,
    ) -> bool {
        exception && status != idling_text
    }
}

// ====================================================================================================
// CurrentGamePoller (Runtime/Startup/CurrentGamePoller.cs) — pure parts
// ====================================================================================================

pub mod current_game {
    /// Interval of the old timer (TimerCurrentGame.Interval = 1500).
    pub const DEFAULT_INTERVAL_MS: i64 = 1500;

    /// Caption when webMAN is installed but returns no game (old literal).
    pub const XMB_MENU_CAPTION: &str = "XMB Menu";

    /// Caption when webMAN is not installed (old literal).
    pub const WEBMAN_REQUIRED_CAPTION: &str = "webMAN Required";

    /// Port of `CurrentGamePoller.ShouldRun` — the old enable rule
    /// (MainWindow.cs:5242-5248 and 10402-10415): the poll runs only when a
    /// console is connected and Settings.AlwaysShowCurrentGamePlaying is on.
    pub fn should_run(is_console_connected: bool, always_show_current_game_playing: bool) -> bool {
        is_console_connected && always_show_current_game_playing
    }

    /// Port of `CurrentGamePoller.ResolveCaption` — the old PS3 branch
    /// (MainWindow.cs:10425-10437): installed and blank gives "XMB Menu",
    /// installed with a title gives the title, not installed gives
    /// "webMAN Required".
    pub fn resolve_caption(game: Option<&str>, web_man_installed: bool) -> String {
        if !web_man_installed {
            return WEBMAN_REQUIRED_CAPTION.to_string();
        }
        match game {
            Some(game) if !game.trim().is_empty() => game.to_string(),
            _ => XMB_MENU_CAPTION.to_string(),
        }
    }
}

// ====================================================================================================
// LogRetentionPlanner + FileErrorLog (Runtime/LogRetentionPlanner.cs, Runtime/FileErrorLog.cs)
// ====================================================================================================

pub mod log_retention {
    use super::*;
    use jiff::ToSpan;

    /// How many archives are kept after pruning. Old app: MaxArchiveFiles = 7
    /// (Program.cs:73).
    pub const MAX_ARCHIVES: usize = 7;

    /// The file the app writes to. Never an archive.
    pub const CURRENT_LOG_NAME: &str = "latest.log";

    /// At start-up a latest.log larger than this is moved to a dated archive
    /// (not discarded), so latest.log stays small (`FileErrorLog.MaxBytesBeforeRestart`).
    pub const MAX_BYTES_BEFORE_RESTART: i64 = 1024 * 1024;

    const PREFIX: &str = "moddeck-";
    const SUFFIX: &str = ".log";
    const STAMP_LENGTH: usize = 15;

    /// Archive file name for a local time, for example
    /// `moddeck-20261122-173005.log` (`yyyyMMdd-HHmmss`).
    pub fn archive_name_for(local_time: jiff::civil::DateTime) -> String {
        format!(
            "{PREFIX}{:04}{:02}{:02}-{:02}{:02}{:02}{SUFFIX}",
            local_time.year(),
            local_time.month(),
            local_time.day(),
            local_time.hour(),
            local_time.minute(),
            local_time.second()
        )
    }

    /// Reads the timestamp from a dated log archive name. Returns `None` for
    /// any name that is not exactly the archive pattern with a real date and
    /// time (so `"moddeck-2026-11-22.log"`, `"latest.log"`, and
    /// `"moddeck-20261322-000000.log"` are `None`).
    pub fn try_parse_archive_name(file_name: Option<&str>) -> Option<jiff::civil::DateTime> {
        let name = file_name?;
        if name.is_empty() {
            return None;
        }
        if name.len() != PREFIX.len() + STAMP_LENGTH + SUFFIX.len() {
            return None;
        }
        if !name.starts_with(PREFIX) || !name.ends_with(SUFFIX) {
            return None;
        }

        let stamp = &name[PREFIX.len()..PREFIX.len() + STAMP_LENGTH];
        let bytes = stamp.as_bytes();
        if bytes.len() != STAMP_LENGTH || bytes[8] != b'-' {
            return None;
        }
        for (i, byte) in bytes.iter().enumerate() {
            if i == 8 {
                continue;
            }
            if !byte.is_ascii_digit() {
                return None;
            }
        }

        let year: i16 = stamp[0..4].parse().ok()?;
        let month: i8 = stamp[4..6].parse().ok()?;
        let day: i8 = stamp[6..8].parse().ok()?;
        let hour: i8 = stamp[9..11].parse().ok()?;
        let minute: i8 = stamp[11..13].parse().ok()?;
        let second: i8 = stamp[13..15].parse().ok()?;
        // TryParseExact semantics: out-of-range hour/minute/second means the
        // name is not a stamp (no panic, no wrap).
        if !(0..=23).contains(&hour) || !(0..=59).contains(&minute) || !(0..=59).contains(&second) {
            return None;
        }

        let date = jiff::civil::Date::new(year, month, day).ok()?;
        Some(date.at(hour, minute, second, 0))
    }

    /// Port of `LogRetentionPlanner.ArchivesToPrune(fileNames, keep)`: the
    /// archive names to delete so that at most `keep` archives remain. The
    /// newest archives by stamp are kept. Names that are not archives are
    /// ignored (never returned). A repeated name counts once. Returns the
    /// names oldest first; an empty list when nothing needs pruning.
    ///
    /// `file_names` holds file names only (no folder), as
    /// `Directory.GetFiles` plus `Path.GetFileName` gave the C#; a `None`
    /// entry is the null name the C# list could hold.
    pub fn archives_to_prune(file_names: &[Option<String>], keep: usize) -> Vec<String> {
        let mut seen: HashSet<&str> = HashSet::new();
        let mut archives: Vec<(jiff::civil::DateTime, String)> = Vec::new();
        for name in file_names {
            let Some(name) = name else { continue };
            if let Some(stamp) = try_parse_archive_name(Some(name))
                && seen.insert(name.as_str())
            {
                archives.push((stamp, name.clone()));
            }
        }

        // Newest first; equal stamps (only possible with different names)
        // ordered by name so the result is stable.
        archives.sort_by(|a, b| b.0.cmp(&a.0).then_with(|| b.1.cmp(&a.1)));

        if keep >= archives.len() {
            return Vec::new();
        }
        archives[keep..]
            .iter()
            .rev()
            .map(|(_, name)| name.clone())
            .collect()
    }

    /// Port of `LogRetentionPlanner.NextFreeArchiveName`: an archive name for
    /// `local_time` that `exists` reports as free. When the name is taken (two
    /// archives in the same second), the time moves forward one second at a
    /// time, so the name keeps the pattern. Gives up after 1000 tries and
    /// returns the last name tried; the caller's move then fails and is
    /// caught.
    pub fn next_free_archive_name(
        local_time: jiff::civil::DateTime,
        exists: impl Fn(&str) -> bool,
    ) -> String {
        let mut stamp = local_time;
        let mut name = archive_name_for(stamp);
        let mut tries = 0;
        while tries < 1000 && exists(&name) {
            stamp = stamp
                .checked_add(1.second())
                .expect("one second never overflows a real date");
            name = archive_name_for(stamp);
            tries += 1;
        }
        name
    }

    /// The local time now, as `DateTime.Now` gave the C# (the planner itself
    /// never reads a clock; only `FileErrorLog` and the caller do).
    pub fn now_local() -> jiff::civil::DateTime {
        ZonedDateTime::now().datetime()
    }

    fn local_stamp_text() -> String {
        let now = ZonedDateTime::now();
        format!(
            "{:04}-{:02}-{:02} {:02}:{:02}:{:02}.{:03}",
            now.year(),
            now.month(),
            now.day(),
            now.hour(),
            now.minute(),
            now.second(),
            now.millisecond()
        )
    }

    /// Port of `FileErrorLog` — plain file error log. One line per error,
    /// timestamped, appended to one file (the caller chooses it;
    /// AppBootstrapper picks Logs/latest.log). Every IO problem is swallowed,
    /// because a logger that throws from inside a catch block hides the
    /// original error. No network. The C# lock protected shared writes across
    /// threads; the host serialises calls here.
    pub struct FileErrorLog {
        path: String,
        disabled: bool,
    }

    impl FileErrorLog {
        /// Port of the `FileErrorLog` constructor: prepares the folder, moves
        /// an over-limit latest.log to a dated archive, prunes the archives to
        /// [`MAX_ARCHIVES`], and appends the session-start line. Returns an
        /// instance even when the folder cannot be created; writes are then
        /// silently dropped. Never throws (panics).
        pub fn open(path: &str) -> Self {
            let log = FileErrorLog {
                path: path.to_string(),
                disabled: false,
            };
            let disabled = log.initialize().is_err();
            FileErrorLog {
                path: path.to_string(),
                disabled,
            }
        }

        fn initialize(&self) -> Result<()> {
            let directory = std::path::Path::new(&self.path)
                .parent()
                .and_then(|p| p.to_str())
                .unwrap_or("");
            if !directory.is_empty() && !Path::new(directory).exists() {
                std::fs::create_dir_all(directory)?;
            }

            let folder = if directory.is_empty() { "." } else { directory };
            if Path::new(&self.path).is_file()
                && std::fs::metadata(&self.path).map(|m| m.len() as i64)? > MAX_BYTES_BEFORE_RESTART
            {
                // A failed move is swallowed and the file is appended to as
                // before, so a locked file never stops logging.
                let archive = next_free_archive_name(now_local(), |name| {
                    Path::new(&format!("{folder}/{name}")).exists()
                });
                let _ = std::fs::rename(&self.path, format!("{folder}/{archive}"));
            }

            self.prune_archives(folder);

            let mut file = std::fs::OpenOptions::new()
                .create(true)
                .append(true)
                .open(&self.path)?;
            writeln!(
                file,
                "{} [INFO] ---- session start ----",
                local_stamp_text()
            )?;
            Ok(())
        }

        /// Deletes only the archives the planner names: all but the newest
        /// [`MAX_ARCHIVES`]. latest.log and other names are never deleted.
        /// Best effort, like the C# `PruneArchives` catching its own
        /// exceptions: an unreadable log folder only skips the prune and
        /// never disables the log itself.
        fn prune_archives(&self, folder: &str) {
            let mut names = Vec::new();
            if let Ok(entries) = std::fs::read_dir(folder) {
                for entry in entries.flatten() {
                    if entry.file_type().is_ok_and(|t| t.is_file())
                        && let Some(name) = entry.file_name().to_str()
                    {
                        names.push(Some(name.to_string()));
                    }
                }
            }
            for name in archives_to_prune(&names, MAX_ARCHIVES) {
                let _ = std::fs::remove_file(format!("{folder}/{name}"));
            }
        }

        /// The file this log writes to (`FileErrorLog.FilePath`).
        pub fn file_path(&self) -> &str {
            &self.path
        }

        /// Whether IO problems disabled this log.
        pub fn is_disabled(&self) -> bool {
            self.disabled
        }

        /// Port of `FileErrorLog.Write`: appends one timestamped line. Never
        /// throws; on failure the line is dropped and the folder is ensured
        /// for the next one.
        pub fn write(&self, exception: Option<&str>, message: Option<&str>) {
            if self.disabled {
                return;
            }

            let mut line = format!("{} [ERROR] {}", local_stamp_text(), message.unwrap_or(""));
            if let Some(exception) = exception {
                // The C# appended exception.ToString(), which carries the
                // type, the message, the stack and the inner exceptions.
                line.push('\n');
                line.push_str(exception);
            }

            if let Err(_) = self.append(&line)
                && let Some(directory) = Path::new(&self.path).parent()
            {
                let _ = std::fs::create_dir_all(directory);
            }
        }

        fn append(&self, line: &str) -> Result<()> {
            let mut file = std::fs::OpenOptions::new()
                .create(true)
                .append(true)
                .open(&self.path)?;
            writeln!(file, "{line}")?;
            Ok(())
        }
    }
}

// ====================================================================================================
// RefreshStatusRule (Database/Client/RefreshStatusRule.cs)
// ====================================================================================================

pub mod refresh_status {
    /// Port of `RefreshStep`: what DatabaseClient does with the answer to the
    /// conditional GET made for a cached file.
    #[derive(Debug, Clone, Copy, PartialEq, Eq)]
    pub enum RefreshStep {
        /// Keep the cached data: 304 Not Modified, another non-success status,
        /// or no response.
        ReturnCached,
        /// A 200 response with a parser: its body is the new data.
        UseResponseBody,
        /// Fetch the file again with the caller's fetch step: another 2xx
        /// status (for example 203 or 204), or a 200 response when the caller
        /// has no parser.
        FetchAgain,
    }

    /// Port of `RefreshStatusRule.Decide(response, hasParser)`: the pure
    /// decision from the status of the conditional GET to the refresh step.
    /// The C# took an `HttpResponseMessage` and read only its status code, so
    /// the port takes that status code (`None` is the null response).
    pub fn decide(response_status: Option<u16>, has_parser: bool) -> RefreshStep {
        match response_status {
            None => RefreshStep::ReturnCached,
            Some(200) => {
                if has_parser {
                    RefreshStep::UseResponseBody
                } else {
                    RefreshStep::FetchAgain
                }
            }
            Some(status) if (200..300).contains(&status) => RefreshStep::FetchAgain,
            // Includes 304 Not Modified, which is not a success status.
            _ => RefreshStep::ReturnCached,
        }
    }
}

// ====================================================================================================
// ModDeckUpdater (Runtime/Startup/ModDeckUpdater.cs) — pure parts
// ====================================================================================================

pub mod updater {
    use super::*;

    pub const USER_AGENT: &str = "ModDeck-Updater";
    pub const MAX_API_BYTES: usize = 256 * 1024;
    pub const MAX_CHECKSUMS_BYTES: usize = 64 * 1024;
    pub const MAX_ARCHIVE_BYTES: i64 = 128 * 1024 * 1024;
    pub const MAX_EXTRACTED_BYTES: i64 = 256 * 1024 * 1024;
    pub const MAX_ARCHIVE_ENTRIES: usize = 500;
    pub const MAX_REDIRECTS: u32 = 5;
    pub const CHECK_TIMEOUT_MS: i64 = 10000;
    pub const DOWNLOAD_TIMEOUT_MS: i64 = 5 * 60 * 1000;

    /// Port of `ModDeckReleaseInfo` — parsed ModDeck release metadata from
    /// GitHub Releases API.
    #[derive(Debug, Clone, Default, PartialEq)]
    pub struct ModDeckReleaseInfo {
        pub tag_name: String,
        pub version: String,
        pub name: String,
        pub body: String,
        pub html_url: String,
        pub published_at: Option<jiff::Timestamp>,
        pub asset_name: Option<String>,
        pub asset_download_url: Option<String>,
        pub asset_size: i64,
        pub asset_sha256: Option<String>,
        pub checksums_asset_url: Option<String>,
    }

    /// Port of `ModDeckUpdateCheckResult` — result of checking GitHub Releases
    /// for a newer ModDeck version (the network part stays with the host; this
    /// port carries the decision fields).
    #[derive(Debug, Clone, Default, PartialEq)]
    pub struct ModDeckUpdateCheckResult {
        pub update_available: bool,
        pub running_version: Option<String>,
        pub release: Option<ModDeckReleaseInfo>,
        pub error: Option<String>,
    }

    /// The default HTML url when the release JSON has none (`Urls.ModDeckReleasesPage`).
    pub const RELEASES_PAGE: &str = "https://github.com/alyxdeburca/moddeck/releases/latest";
    /// The `/releases/latest` API endpoint (`Urls.ModDeckLatestReleaseApi`).
    pub const LATEST_RELEASE_API: &str =
        "https://api.github.com/repos/alyxdeburca/moddeck/releases/latest";

    /// Port of `ModDeckUpdater.NormalizeVersionTag`: strips a leading 'v'/'V'
    /// and whitespace from a release tag (e.g. "v0.2.0" -> "0.2.0"). Pure.
    /// `None` for null, blank, and tags that are only the prefix.
    pub fn normalize_version_tag(tag: Option<&str>) -> Option<String> {
        let trimmed = tag?.trim();
        if trimmed.is_empty() {
            return None;
        }
        let trimmed = trimmed
            .strip_prefix('v')
            .or_else(|| trimmed.strip_prefix('V'))
            .unwrap_or(trimmed)
            .trim();
        if trimmed.is_empty() {
            None
        } else {
            Some(trimmed.to_string())
        }
    }

    pub(crate) fn host_of(uri: &str) -> Option<String> {
        // Minimal authority parse of an absolute https URI (the C# took a
        // `Uri` and read Host, which is already lower-cased). The parse must
        // agree with the `url` crate the downloader uses: for special schemes
        // a `\` also ends the authority (so `https://evil.example\@github.com`
        // resolves `evil.example`), and tab/newline are stripped from a URL
        // while any other control character or space makes the host invalid.
        // The scheme is matched without case (`Uri.Scheme` is case-blind).
        const PREFIX: &[u8; 8] = b"https://";
        let bytes = uri.as_bytes();
        if bytes.len() < PREFIX.len() || !bytes[..PREFIX.len()].eq_ignore_ascii_case(PREFIX) {
            return None;
        }
        let rest = &uri[PREFIX.len()..];
        if rest
            .chars()
            .any(|c| c.is_whitespace() || c.is_ascii_control())
        {
            return None;
        }
        let authority = rest.split(['/', '\\', '?', '#']).next()?;
        let authority = authority.rsplit('@').next()?; // drop user info
        let host = authority.split(':').next()?; // drop port
        if host.is_empty() {
            None
        } else {
            Some(host.to_ascii_lowercase())
        }
    }

    /// Port of `ModDeckUpdater.IsAllowedDownloadUri`: the allowlist of HTTPS
    /// hosts permitted for GitHub Releases API and asset downloads (including
    /// redirects). Pure. The C# took a `Uri`; here the URI text, `None` for
    /// the null URI.
    pub fn is_allowed_download_uri(uri: Option<&str>) -> bool {
        let Some(uri) = uri else { return false };
        if !uri
            .char_indices()
            .zip("https://".chars())
            .all(|((_, a), b)| a.eq_ignore_ascii_case(&b))
            || uri.len() < "https://".len()
        {
            return false;
        }
        let Some(host) = host_of(uri) else {
            return false;
        };

        host == "api.github.com"
            || host == "github.com"
            || host == "objects.githubusercontent.com"
            || host == "release-assets.githubusercontent.com"
            || host == "codeload.github.com"
            || host.ends_with(".githubusercontent.com")
    }

    /// Port of `ModDeckUpdater.ParseLatestReleaseJson`: parses a GitHub
    /// `/releases/latest` JSON object into [`ModDeckReleaseInfo`]. Pure.
    /// `None` for blank text, bad JSON, a draft release, or a missing/bad tag.
    /// Port of `ModDeckUpdater.ParseLatestReleaseJson`: parses the GitHub
    /// `/releases/latest` payload, selecting the legacy `linux-mono` `.zip`
    /// asset when present (or the first `.zip` otherwise).
    pub fn parse_latest_release_json(json: Option<&str>) -> Option<ModDeckReleaseInfo> {
        parse_latest_release_json_for_target(json, "linux", "mono")
    }

    /// Parses a GitHub/Gitea `/releases/latest` JSON payload and selects the
    /// `.zip` archive best matching `(target_os, target_arch)` (e.g.
    /// `("linux", "x86_64")`, `("macos", "aarch64")`, `("windows", "x86_64")`).
    pub fn parse_latest_release_json_for_target(
        json: Option<&str>,
        target_os: &str,
        target_arch: &str,
    ) -> Option<ModDeckReleaseInfo> {
        let json = json?;
        if json.trim().is_empty() {
            return None;
        }
        let root: serde_json::Value = serde_json::from_str(json).ok()?;

        if root.get("draft").and_then(|v| v.as_bool()) == Some(true) {
            return None;
        }

        let tag_name = root.get("tag_name").and_then(|v| v.as_str())?;
        let version = normalize_version_tag(Some(tag_name))?;
        let core_ver = version.split(['-', '+']).next().unwrap_or(&version);
        if super::update_feed::compare(Some("0.0.0"), Some(core_ver))
            == super::update_feed::VersionRelation::Invalid
        {
            return None;
        }

        let name = root
            .get("name")
            .and_then(|v| v.as_str())
            .unwrap_or(tag_name)
            .to_string();
        let body = root
            .get("body")
            .and_then(|v| v.as_str())
            .unwrap_or("")
            .to_string();
        let html_url = root
            .get("html_url")
            .and_then(|v| v.as_str())
            .unwrap_or(RELEASES_PAGE)
            .to_string();

        let published_at = root
            .get("published_at")
            .and_then(|v| v.as_str())
            .filter(|raw| !raw.is_empty())
            .and_then(|raw| raw.parse::<jiff::Timestamp>().ok());

        let mut info = ModDeckReleaseInfo {
            tag_name: tag_name.to_string(),
            version,
            name,
            body,
            html_url,
            published_at,
            ..ModDeckReleaseInfo::default()
        };

        if let Some(assets) = root.get("assets").and_then(|v| v.as_array()) {
            let os_lc = target_os.to_ascii_lowercase();
            let arch_lc = target_arch.to_ascii_lowercase();
            let exact_token = format!("{os_lc}-{arch_lc}");
            let mut best_zip: Option<(&serde_json::Value, u8)> = None;

            for token in assets {
                let asset = match token.as_object() {
                    Some(obj) => obj,
                    None => continue,
                };
                let name = asset.get("name").and_then(|v| v.as_str()).unwrap_or("");
                let url = asset
                    .get("browser_download_url")
                    .and_then(|v| v.as_str())
                    .unwrap_or("");
                if name.is_empty() || url.is_empty() {
                    continue;
                }

                if name.eq_ignore_ascii_case("SHA256SUMS.txt") {
                    info.checksums_asset_url = Some(url.to_string());
                    continue;
                }

                let name_lc = name.to_ascii_lowercase();
                let is_downloadable = name_lc.ends_with(".zip")
                    || name_lc.ends_with(".appimage")
                    || name_lc.ends_with(".dmg")
                    || name_lc.ends_with(".exe");
                if !is_downloadable {
                    continue;
                }
                let ext_bonus: u8 = match os_lc.as_str() {
                    "linux" if name_lc.ends_with(".appimage") => 2,
                    "macos" if name_lc.ends_with(".dmg") => 2,
                    "windows" if name_lc.ends_with(".exe") => 2,
                    _ if name_lc.ends_with(".zip") => 1,
                    _ => 0,
                };
                let match_score: u8 = if name_lc.contains(&exact_token) {
                    6
                } else if name_lc.contains(&os_lc) {
                    4
                } else if name_lc.contains("linux-mono") {
                    2
                } else {
                    0
                };
                // A zero match names no target OS/architecture: refuse it, so
                // a windows .exe/.dmg is never installed on another platform
                // and an incompatible release reports no asset at all. The
                // one exception is the documented legacy fallback of
                // ParseLatestReleaseJson (target "linux-mono"): any .zip
                // still wins there when the legacy asset is absent.
                if match_score == 0 && exact_token != "linux-mono" {
                    continue;
                }
                let score = match_score + ext_bonus;
                if best_zip.is_none_or(|(_, best_score)| score > best_score) {
                    best_zip = Some((token, score));
                }
            }

            if let Some((best, _)) = best_zip {
                info.asset_name = best
                    .get("name")
                    .and_then(|v| v.as_str())
                    .map(str::to_string);
                info.asset_download_url = best
                    .get("browser_download_url")
                    .and_then(|v| v.as_str())
                    .map(str::to_string);
                info.asset_size = best.get("size").and_then(|v| v.as_i64()).unwrap_or(0);

                if let Some(digest) = best.get("digest").and_then(|v| v.as_str())
                    && digest.to_ascii_lowercase().starts_with("sha256:")
                {
                    let hex = digest["sha256:".len()..].trim().to_ascii_lowercase();
                    if is_valid_sha256_hex(Some(&hex)) {
                        info.asset_sha256 = Some(hex);
                    }
                }
            }
        }

        Some(info)
    }

    /// Port of `ModDeckUpdater.ParseSha256Sums`: parses a standard `sha256sum`
    /// file and returns the lowercase 64-char SHA-256 hex for `asset_name`.
    /// Pure.
    pub fn parse_sha256_sums(text: Option<&str>, asset_name: Option<&str>) -> Option<String> {
        let text = text?;
        let asset_name = asset_name?;
        if text.trim().is_empty() || asset_name.trim().is_empty() {
            return None;
        }

        for raw_line in text.split(['\r', '\n']).filter(|line| !line.is_empty()) {
            let line = raw_line.trim();
            if line.len() < 66 || line.starts_with('#') {
                continue;
            }

            let space = line.find([' ', '\t']);
            let Some(64) = space else { continue };

            let hex = line[..64].to_ascii_lowercase();
            if !is_valid_sha256_hex(Some(&hex)) {
                continue;
            }

            let mut file = line[64..].trim().trim_start_matches('*').to_string();
            if let Some(stripped) = file.strip_prefix("./") {
                file = stripped.to_string();
            }

            if file.eq_ignore_ascii_case(asset_name) {
                return Some(hex);
            }
        }

        None
    }

    /// Port of `ModDeckUpdater.IsValidSha256Hex`: true when `hex` is a
    /// 64-character hexadecimal string. Pure.
    pub fn is_valid_sha256_hex(hex: Option<&str>) -> bool {
        let Some(hex) = hex else { return false };
        hex.len() == 64
            && hex
                .chars()
                .all(|c| c.is_ascii_digit() || ('a'..='f').contains(&c) || ('A'..='F').contains(&c))
    }

    /// Port of `ModDeckUpdater.ComputeSha256Hex`: the lowercase SHA-256 hex
    /// digest of a file on disk. The C# used System.Security.Cryptography;
    /// this port carries a minimal SHA-256 (no extra dependency).
    pub fn compute_sha256_hex(file_path: &str) -> Result<String> {
        let data = std::fs::read(file_path)?;
        Ok(sha256_hex(&data))
    }

    /// SHA-256 hex of bytes already in memory.
    pub fn sha256_hex(data: &[u8]) -> String {
        let digest = sha256::digest(data);
        let mut hex = String::with_capacity(64);
        for byte in digest {
            hex.push_str(&format!("{byte:02x}"));
        }
        hex
    }

    /// Port of `ModDeckUpdater.ShellQuote`: escapes a string for safe
    /// inclusion inside single quotes in POSIX sh. Pure.
    pub fn shell_quote(value: Option<&str>) -> String {
        format!("'{}'", value.unwrap_or("").replace('\'', "'\\''"))
    }

    /// Port of `ModDeckUpdater.BuildSwapAndRelaunchScript`: builds a POSIX sh
    /// helper script that waits for `parent_pid` to exit, copies staged files
    /// into `install_dir`, removes `staging_root`, and relaunches ModDeck.
    /// Pure.
    pub fn build_swap_and_relaunch_script(
        parent_pid: i32,
        staging_root: &str,
        payload_dir: &str,
        install_dir: &str,
    ) -> String {
        let mut sb = String::new();
        sb.push_str("#!/bin/sh\n");
        sb.push_str("set -eu\n");
        sb.push_str(&format!("OLD_PID={parent_pid}\n"));
        sb.push_str(&format!("STAGE_ROOT={}\n", shell_quote(Some(staging_root))));
        sb.push_str(&format!("PAYLOAD_DIR={}\n", shell_quote(Some(payload_dir))));
        sb.push_str(&format!("INSTALL_DIR={}\n", shell_quote(Some(install_dir))));
        sb.push_str("i=0\n");
        sb.push_str("while kill -0 \"$OLD_PID\" 2>/dev/null && [ \"$i\" -lt 150 ]; do\n");
        sb.push_str("  sleep 0.1\n");
        sb.push_str("  i=$((i + 1))\n");
        sb.push_str("done\n");
        sb.push_str("cp -a \"$PAYLOAD_DIR\"/. \"$INSTALL_DIR\"/\n");
        sb.push_str("if [ -f \"$INSTALL_DIR/moddeck\" ]; then\n");
        sb.push_str("  chmod +x \"$INSTALL_DIR/moddeck\"\n");
        sb.push_str("fi\n");
        sb.push_str("rm -rf \"$STAGE_ROOT\"\n");
        sb.push_str("if [ -x \"$INSTALL_DIR/moddeck\" ]; then\n");
        sb.push_str("  nohup \"$INSTALL_DIR/moddeck\" >/dev/null 2>&1 &\n");
        sb.push_str("fi\n");
        sb
    }

    /// Builds a Windows `.cmd` helper script that waits for `parent_pid` to
    /// exit, copies staged files into `install_dir`, cleans `staging_root`,
    /// and relaunches `moddeck.exe`. Pure.
    pub fn build_windows_swap_and_relaunch_script(
        parent_pid: i32,
        staging_root: &str,
        payload_dir: &str,
        install_dir: &str,
    ) -> String {
        let mut sb = String::new();
        sb.push_str("@echo off\r\n");
        sb.push_str("setlocal\r\n");
        sb.push_str(&format!("set \"OLD_PID={parent_pid}\"\r\n"));
        sb.push_str(&format!("set \"STAGE_ROOT={staging_root}\"\r\n"));
        sb.push_str(&format!("set \"PAYLOAD_DIR={payload_dir}\"\r\n"));
        sb.push_str(&format!("set \"INSTALL_DIR={install_dir}\"\r\n"));
        sb.push_str("set /a COUNT=0\r\n");
        sb.push_str(":wait_loop\r\n");
        sb.push_str("tasklist /FI \"PID eq %OLD_PID%\" /NH 2>nul | find \"%OLD_PID%\" >nul\r\n");
        sb.push_str("if %errorlevel%==0 (\r\n");
        sb.push_str("  set /a COUNT+=1\r\n");
        sb.push_str("  if %COUNT% LSS 30 (\r\n");
        sb.push_str("    timeout /t 1 /nobreak >nul\r\n");
        sb.push_str("    goto wait_loop\r\n");
        sb.push_str("  )\r\n");
        sb.push_str(")\r\n");
        sb.push_str("xcopy /E /Y /I \"%PAYLOAD_DIR%\\*\" \"%INSTALL_DIR%\\\" >nul\r\n");
        sb.push_str(
            "if exist \"%INSTALL_DIR%\\moddeck.exe\" start \"\" \"%INSTALL_DIR%\\moddeck.exe\"\r\n",
        );
        sb.push_str("rmdir /S /Q \"%STAGE_ROOT%\" 2>nul\r\n");
        sb
    }

    /// Lexical absolute path (what Path.GetFullPath does without touching the
    /// file system): `relative` resolved under `base` with `.`/`..` collapsed.
    fn lexical_full(base: &str, relative: &str) -> String {
        let mut parts: Vec<&str> = Vec::new();
        for component in relative.split('/') {
            match component {
                "" | "." => {}
                ".." => {
                    parts.pop();
                }
                component => parts.push(component),
            }
        }
        format!("{}/{}", base.trim_end_matches('/'), parts.join("/"))
    }

    fn unique_suffix() -> String {
        // The C# used Guid.NewGuid(); the port uses a nanosecond stamp, which
        // is enough for a staging folder that exists for seconds.
        let nanos = std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .map(|d| d.subsec_nanos() as u64 | (d.as_secs() << 20))
            .unwrap_or(0);
        format!("{nanos:x}-{}", std::process::id())
    }

    /// Safely extracts a ModDeck release zip into `payload_dir`, flattening a
    /// single top-level folder if present, enforcing zip-slip/size/count limits,
    /// verifying the `moddeck` executable, and ensuring any launcher script
    /// resolves symlinks via `readlink -f`.
    pub fn extract_and_stage_zip(zip_path: &str, payload_dir: &str) -> Result<()> {
        if zip_path.trim().is_empty() || !Path::new(zip_path).is_file() {
            anyhow::bail!("Update archive not found.");
        }

        let parent = Path::new(payload_dir)
            .parent()
            .and_then(|p| p.to_str())
            .unwrap_or("")
            .to_string();
        let raw_dir = format!(
            "{}/raw-{}",
            if parent.is_empty() {
                std::env::temp_dir().to_string_lossy().into_owned()
            } else {
                parent
            },
            unique_suffix()
        );
        std::fs::create_dir_all(&raw_dir)?;
        let full_raw_root = format!("{}/", raw_dir.trim_end_matches('/'));

        let result = extract_inner(zip_path, payload_dir, &raw_dir, &full_raw_root);
        if result.is_err() {
            // Best-effort cleanup.
            let _ = std::fs::remove_dir_all(&raw_dir);
        }
        result
    }

    fn extract_inner(
        zip_path: &str,
        payload_dir: &str,
        raw_dir: &str,
        full_raw_root: &str,
    ) -> Result<()> {
        let file = std::fs::File::open(zip_path)?;
        let mut archive = zip::ZipArchive::new(file)?;

        let count = archive.len();
        if count == 0 {
            anyhow::bail!("The update archive is empty.");
        }
        if count > MAX_ARCHIVE_ENTRIES {
            anyhow::bail!("The update archive contains too many entries.");
        }

        let mut total_extracted: i64 = 0;
        for index in 0..count {
            let mut entry = archive.by_index(index)?;
            let entry_name = entry.name().replace('\\', "/");
            if entry_name.is_empty() || entry_name.starts_with('/') {
                anyhow::bail!("Unsafe entry path in update archive: {entry_name}");
            }

            let dest_path = lexical_full(raw_dir, &entry_name);
            if !dest_path.starts_with(full_raw_root) {
                anyhow::bail!("Archive entry escapes staging directory: {entry_name}");
            }

            if entry_name.ends_with('/') {
                std::fs::create_dir_all(&dest_path)?;
                continue;
            }

            if let Some(parent) = Path::new(&dest_path).parent() {
                std::fs::create_dir_all(parent)?;
            }

            let mut output = std::fs::File::create(&dest_path)?;
            let mut buffer = [0u8; 16384];
            loop {
                let read = entry.read(&mut buffer)?;
                if read == 0 {
                    break;
                }
                total_extracted += read as i64;
                if total_extracted > MAX_EXTRACTED_BYTES {
                    anyhow::bail!("The extracted update exceeds the size limit.");
                }
                output.write_all(&buffer[..read])?;
            }
        }

        // Flatten single top-level directory (e.g. moddeck-0.2.0-linux-mono/).
        let mut top_files = 0;
        let mut top_dirs: Vec<String> = Vec::new();
        for entry in std::fs::read_dir(raw_dir)? {
            let entry = entry?;
            let file_type = entry.file_type()?;
            if file_type.is_dir() {
                top_dirs.push(entry.path().to_string_lossy().to_string());
            } else if file_type.is_file() {
                top_files += 1;
            }
        }
        let source_root = if top_files == 0 && top_dirs.len() == 1 {
            top_dirs.remove(0)
        } else {
            raw_dir.to_string()
        };

        let bin_unix = Path::new(&source_root).join("moddeck");
        let bin_win = Path::new(&source_root).join("moddeck.exe");
        if !bin_unix.is_file() && !bin_win.is_file() {
            anyhow::bail!("The update archive does not contain the moddeck binary.");
        }

        // Ensure the launcher script resolves symlinks so ~/.local/bin/moddeck
        // stays working.
        let launcher_candidate = Path::new(&source_root).join("moddeck");
        if launcher_candidate.is_file() {
            let script_text = std::fs::read_to_string(&launcher_candidate)?;
            const OLD_DIR_LINE: &str = "DIR=\"$(cd \"$(dirname \"${BASH_SOURCE[0]}\")\" && pwd)\"";
            const FIXED_DIR_LINE: &str =
                "DIR=\"$(cd \"$(dirname \"$(readlink -f \"${BASH_SOURCE[0]}\")\")\" && pwd)\"";
            if script_text.contains(OLD_DIR_LINE) {
                std::fs::write(
                    &launcher_candidate,
                    script_text.replace(OLD_DIR_LINE, FIXED_DIR_LINE),
                )?;
            }
        }

        if Path::new(payload_dir).exists() {
            std::fs::remove_dir_all(payload_dir)?;
        }

        if source_root == raw_dir {
            std::fs::rename(raw_dir, payload_dir)?;
        } else {
            std::fs::rename(&source_root, payload_dir)?;
            std::fs::remove_dir_all(raw_dir)?;
        }

        Ok(())
    }

    /// Minimal SHA-256 (FIPS 180-4), used by [`compute_sha256_hex`] /
    /// [`sha256_hex`]. The workspace has no hash dependency, and the updater
    /// checks need the digest.
    mod sha256 {
        const K: [u32; 64] = [
            0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4,
            0xab1c5ed5, 0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe,
            0x9bdc06a7, 0xc19bf174, 0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f,
            0x4a7484aa, 0x5cb0a9dc, 0x76f988da, 0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7,
            0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967, 0x27b70a85, 0x2e1b2138, 0x4d2c6dfc,
            0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85, 0xa2bfe8a1, 0xa81a664b,
            0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070, 0x19a4c116,
            0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
            0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7,
            0xc67178f2,
        ];

        struct Sha256 {
            h: [u32; 8],
            buffer: [u8; 64],
            buffered: usize,
            total: u64,
        }

        impl Sha256 {
            fn new() -> Self {
                Sha256 {
                    h: [
                        0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c,
                        0x1f83d9ab, 0x5be0cd19,
                    ],
                    buffer: [0u8; 64],
                    buffered: 0,
                    total: 0,
                }
            }

            fn compress(&mut self, block: &[u8]) {
                let mut w = [0u32; 64];
                for (i, chunk) in block.as_chunks::<4>().0.iter().enumerate() {
                    w[i] = u32::from_be_bytes([chunk[0], chunk[1], chunk[2], chunk[3]]);
                }
                for i in 16..64 {
                    let s0 =
                        w[i - 15].rotate_right(7) ^ w[i - 15].rotate_right(18) ^ (w[i - 15] >> 3);
                    let s1 =
                        w[i - 2].rotate_right(17) ^ w[i - 2].rotate_right(19) ^ (w[i - 2] >> 10);
                    w[i] = w[i - 16]
                        .wrapping_add(s0)
                        .wrapping_add(w[i - 7])
                        .wrapping_add(s1);
                }

                let [mut a, mut b, mut c, mut d, mut e, mut f, mut g, mut h] = self.h;
                for i in 0..64 {
                    let s1 = e.rotate_right(6) ^ e.rotate_right(11) ^ e.rotate_right(25);
                    let ch = (e & f) ^ ((!e) & g);
                    let temp1 = h
                        .wrapping_add(s1)
                        .wrapping_add(ch)
                        .wrapping_add(K[i])
                        .wrapping_add(w[i]);
                    let s0 = a.rotate_right(2) ^ a.rotate_right(13) ^ a.rotate_right(22);
                    let maj = (a & b) ^ (a & c) ^ (b & c);
                    let temp2 = s0.wrapping_add(maj);

                    h = g;
                    g = f;
                    f = e;
                    e = d.wrapping_add(temp1);
                    d = c;
                    c = b;
                    b = a;
                    a = temp1.wrapping_add(temp2);
                }

                let values = [a, b, c, d, e, f, g, h];
                for (i, value) in values.iter().enumerate() {
                    self.h[i] = self.h[i].wrapping_add(*value);
                }
            }

            fn update(&mut self, mut data: &[u8]) {
                self.total = self.total.wrapping_add(data.len() as u64);
                if self.buffered > 0 {
                    let take = (64 - self.buffered).min(data.len());
                    self.buffer[self.buffered..self.buffered + take].copy_from_slice(&data[..take]);
                    self.buffered += take;
                    data = &data[take..];
                    if self.buffered == 64 {
                        let block = self.buffer;
                        self.compress(&block);
                        self.buffered = 0;
                    }
                }
                while data.len() >= 64 {
                    let (block, rest) = data.split_at(64);
                    let mut owned = [0u8; 64];
                    owned.copy_from_slice(block);
                    self.compress(&owned);
                    data = rest;
                }
                if !data.is_empty() {
                    self.buffer[..data.len()].copy_from_slice(data);
                    self.buffered = data.len();
                }
            }

            fn finish(mut self) -> [u8; 32] {
                let bit_len = self.total.wrapping_mul(8);
                self.update(&[0x80]);
                while self.buffered != 56 {
                    self.update(&[0]);
                }
                self.update(&bit_len.to_be_bytes());
                let mut out = [0u8; 32];
                for (i, word) in self.h.iter().enumerate() {
                    out[i * 4..i * 4 + 4].copy_from_slice(&word.to_be_bytes());
                }
                out
            }
        }

        /// SHA-256 of `data`.
        pub fn digest(data: &[u8]) -> [u8; 32] {
            let mut hasher = Sha256::new();
            hasher.update(data);
            hasher.finish()
        }
    }
}

// ====================================================================================================
// IoExtensions + download path helpers for the IntegrationChecks offline slice
// ====================================================================================================

pub mod io_extensions {
    use super::*;

    /// Port of `IoExtensions.GetFullPath(template, platform, category)`:
    /// replaces %APPDATA% with the given data root, %PLATFORM% and %CATEGORY%
    /// with the given texts, and backslashes with the OS separator. The C#
    /// read `UserFolders.AppData` itself; the port takes it, so a check can
    /// build the same value from [`crate::io::UserFolders`].
    pub fn get_full_path(template: &str, platform: &str, category: &str, app_data: &str) -> String {
        template
            .replace("%APPDATA%", app_data)
            .replace("%PLATFORM%", platform)
            .replace("%CATEGORY%", category)
            .replace('\\', std::path::MAIN_SEPARATOR_STR)
    }

    /// .NET `Path.GetFileNameWithoutExtension`: everything after the last
    /// separator, minus the extension (a leading dot is part of the name).
    fn file_name_without_extension(file_name: &str) -> String {
        let name = match file_name.rfind('/') {
            Some(last) => &file_name[last + 1..],
            None => file_name,
        };
        match name.rfind('.') {
            Some(0) | None => name.to_string(),
            Some(dot) => name[..dot].to_string(),
        }
    }

    /// Port of `IoExtensions.GetNextFileName`: when the file exists, hands
    /// back "name-1.ext", "name-2.ext", … The caller creates nothing here.
    pub fn get_next_file_name(file_name: &str) -> String {
        let directory = match file_name.rfind('/') {
            Some(last) => &file_name[..last],
            None => "",
        };
        let base = file_name_without_extension(file_name);
        let extension: &str = {
            let name = match file_name.rfind('/') {
                Some(last) => &file_name[last + 1..],
                None => file_name,
            };
            match name.rfind('.') {
                Some(0) | None => "",
                Some(dot) => &name[dot..],
            }
        };

        let mut candidate = file_name.to_string();
        let mut i = 0;
        // File.Exists is false for a folder: a directory named like the file
        // does not force a "-1" suffix (the C# parity).
        while Path::new(&candidate).is_file() {
            i += 1;
            let name = format!("{base}-{i}{extension}");
            candidate = if directory.is_empty() {
                name
            } else {
                format!("{directory}/{name}")
            };
        }
        candidate
    }

    /// Port of `IoExtensions.DeleteDirectory`: depth-first recursive delete;
    /// a missing folder returns without touching anything.
    pub fn delete_directory(path: &str) {
        if !Path::new(path).exists() {
            return;
        }
        let _ = std::fs::remove_dir_all(path);
    }
}

pub mod item_paths {
    use super::*;
    use crate::enums::Platform;
    use crate::safe_path;

    /// Human-readable `Platform` description texts for download folder paths.
    /// `crate::platform_text` owns the full parser in a later slice; these
    /// three descriptions are what the download path helpers need.
    pub fn platform_display_name(platform: Platform) -> &'static str {
        match platform {
            Platform::Ps3 => "PlayStation 3",
            Platform::Ps4 => "PlayStation 4",
            Platform::Xbox360 => "Xbox 360",
        }
    }

    /// The characters `string.RemoveInvalidChars` removed (the invalid file
    /// name characters, as `SafePath.CleanSegment` cleans them now).
    fn clean_name(name: Option<&str>) -> String {
        safe_path::clean_segment(name)
    }

    /// Port of `TrainerGameItem.DownloadDataDirectory(trainerData)` with the
    /// settings inputs passed in: `<downloads>/<platform>/Trainers/<titleId>/<trainerName>/`.
    /// Errors where the C# threw `ArgumentNullException` (blank name after
    /// cleaning).
    pub fn trainer_download_data_directory(
        downloads_expanded: &str,
        platform: Platform,
        title_id: Option<&str>,
        trainer_name: Option<&str>,
    ) -> Result<String> {
        let title_id = clean_name(title_id);
        if title_id.trim().is_empty() {
            anyhow::bail!(
                "Title ID is null, empty or whitespace after removing invalid characters."
            );
        }
        let trainer_name = clean_name(trainer_name);
        if trainer_name.trim().is_empty() {
            anyhow::bail!(
                "Trainer name is null, empty or whitespace after removing invalid characters."
            );
        }

        let folder = safe_path::child_path(
            downloads_expanded,
            &[
                platform_display_name(platform),
                "Trainers",
                &title_id,
                &trainer_name,
            ],
        )?;
        Ok(format!("{}/", folder.to_string_lossy()))
    }

    /// Port of `TrainerGameItem.ArchiveZipFile(trainerData)`:
    /// `<downloads>/<platform>/Trainers/<titleId>/<trainerName>.zip`.
    pub fn trainer_archive_zip_file(
        downloads_expanded: &str,
        platform: Platform,
        title_id: Option<&str>,
        trainer_name: Option<&str>,
    ) -> Result<String> {
        let title_id = clean_name(title_id);
        if title_id.trim().is_empty() {
            anyhow::bail!(
                "Title ID is null, empty or whitespace after removing invalid characters."
            );
        }
        let trainer_name = clean_name(trainer_name);
        if trainer_name.trim().is_empty() {
            anyhow::bail!(
                "Trainer name is null, empty or whitespace after removing invalid characters."
            );
        }

        let file = safe_path::child_path(
            downloads_expanded,
            &[
                platform_display_name(platform),
                "Trainers",
                &title_id,
                &format!("{trainer_name}.zip"),
            ],
        )?;
        Ok(file.to_string_lossy().to_string())
    }

    /// Port of `GameSaveItemData.DownloadDataDirectory(downloadFiles, category)`:
    /// `<downloads>/<platform>/Game Saves/<category>/<name>/<author>/<file>-<version>-<id>/`.
    #[allow(clippy::too_many_arguments)]
    pub fn game_save_download_data_directory(
        downloads_expanded: &str,
        platform: Platform,
        category_title: Option<&str>,
        name: Option<&str>,
        created_by: Option<&str>,
        file_name: Option<&str>,
        version: Option<&str>,
        id: i64,
    ) -> Result<String> {
        let last = format!("{}-{}-{id}", clean_name(file_name), version.unwrap_or(""));
        let folder = safe_path::child_path(
            downloads_expanded,
            &[
                platform_display_name(platform),
                "Game Saves",
                &clean_name(category_title),
                &clean_name(name),
                &clean_name(created_by),
                &last,
            ],
        )?;
        Ok(format!("{}/", folder.to_string_lossy()))
    }

    /// Port of `GameSaveItemData.ArchiveZipFile(downloadFiles, category)`:
    /// the same path, ending ".zip" instead of the trailing separator.
    #[allow(clippy::too_many_arguments)]
    pub fn game_save_archive_zip_file(
        downloads_expanded: &str,
        platform: Platform,
        category_title: Option<&str>,
        name: Option<&str>,
        created_by: Option<&str>,
        file_name: Option<&str>,
        version: Option<&str>,
        id: i64,
    ) -> Result<String> {
        let last = format!("{}-{}-{id}", clean_name(file_name), version.unwrap_or(""));
        let file = safe_path::child_path(
            downloads_expanded,
            &[
                platform_display_name(platform),
                "Game Saves",
                &clean_name(category_title),
                &clean_name(name),
                &clean_name(created_by),
                &last,
            ],
        )?;
        Ok(format!("{}.zip", file.to_string_lossy()))
    }
}

#[cfg(test)]
mod sha256_known_answers {
    use super::updater::sha256_hex;

    #[test]
    fn empty_string() {
        assert_eq!(
            sha256_hex(b""),
            "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"
        );
    }

    #[test]
    fn abc() {
        assert_eq!(
            sha256_hex(b"abc"),
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"
        );
    }

    #[test]
    fn two_blocks() {
        // "abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq"
        assert_eq!(
            sha256_hex(b"abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq"),
            "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1"
        );
    }

    #[test]
    fn selects_per_os_single_file_release_assets() {
        use super::updater::{
            build_windows_swap_and_relaunch_script, parse_latest_release_json_for_target,
        };

        let json = r#"{
            "tag_name": "v1.0.0-beta.1",
            "name": "ModDeck v1.0.0-beta.1",
            "assets": [
                {"name": "ModDeck-1.0.0-beta.1-linux-x86_64.AppImage", "browser_download_url": "https://github.com/alyxdeburca/moddeck/releases/download/v1.0.0-beta.1/ModDeck-1.0.0-beta.1-linux-x86_64.AppImage"},
                {"name": "ModDeck-1.0.0-beta.1-macos-aarch64.dmg", "browser_download_url": "https://github.com/alyxdeburca/moddeck/releases/download/v1.0.0-beta.1/ModDeck-1.0.0-beta.1-macos-aarch64.dmg"},
                {"name": "ModDeck-1.0.0-beta.1-windows-x86_64-setup.exe", "browser_download_url": "https://github.com/alyxdeburca/moddeck/releases/download/v1.0.0-beta.1/ModDeck-1.0.0-beta.1-windows-x86_64-setup.exe"},
                {"name": "SHA256SUMS.txt", "browser_download_url": "https://github.com/alyxdeburca/moddeck/releases/download/v1.0.0-beta.1/SHA256SUMS.txt"}
            ]
        }"#;

        let lin = parse_latest_release_json_for_target(Some(json), "linux", "x86_64").unwrap();
        assert_eq!(
            lin.asset_name.as_deref(),
            Some("ModDeck-1.0.0-beta.1-linux-x86_64.AppImage")
        );
        let mac = parse_latest_release_json_for_target(Some(json), "macos", "aarch64").unwrap();
        assert_eq!(
            mac.asset_name.as_deref(),
            Some("ModDeck-1.0.0-beta.1-macos-aarch64.dmg")
        );
        let win = parse_latest_release_json_for_target(Some(json), "windows", "x86_64").unwrap();
        assert_eq!(
            win.asset_name.as_deref(),
            Some("ModDeck-1.0.0-beta.1-windows-x86_64-setup.exe")
        );

        let cmd = build_windows_swap_and_relaunch_script(
            42,
            r"C:\Temp\stage",
            r"C:\Temp\stage\payload",
            r"C:\Program Files\ModDeck",
        );
        assert!(cmd.contains("set \"OLD_PID=42\""));
        assert!(cmd.contains("moddeck.exe"));
    }

    /// A release without an asset matching the target OS/arch reports no
    /// asset at all: a foreign-platform installer is never selected.
    #[test]
    fn foreign_platform_assets_are_never_selected() {
        use super::updater::parse_latest_release_json_for_target;

        let json = r#"{
            "tag_name": "v1.0.0",
            "assets": [
                {"name": "ModDeck-1.0.0-windows-x86_64-setup.exe", "browser_download_url": "https://github.com/a/m/releases/download/v1.0.0/setup.exe"},
                {"name": "ModDeck-1.0.0-macos-aarch64.dmg", "browser_download_url": "https://github.com/a/m/releases/download/v1.0.0/moddeck.dmg"}
            ]
        }"#;

        let lin = parse_latest_release_json_for_target(Some(json), "linux", "x86_64").unwrap();
        assert!(
            lin.asset_name.is_none() && lin.asset_download_url.is_none(),
            "a linux target selects nothing from a windows/macos-only release"
        );

        // The legacy linux-mono fallback keeps its documented behavior: any
        // .zip still wins when no linux-mono asset exists.
        let zips = r#"{
            "tag_name": "v1.0.0",
            "assets": [
                {"name": "ModDeck.zip", "browser_download_url": "https://github.com/a/m/releases/download/v1.0.0/ModDeck.zip"}
            ]
        }"#;
        let legacy = super::updater::parse_latest_release_json(Some(zips)).unwrap();
        assert_eq!(legacy.asset_name.as_deref(), Some("ModDeck.zip"));
    }
}

#[cfg(test)]
mod updater_uri_allowlist_tests {
    use super::updater::{host_of, is_allowed_download_uri};

    // The scheme is matched without case, as Uri.Scheme was.
    #[test]
    fn scheme_case_is_ignored() {
        assert!(is_allowed_download_uri(Some("HTTPS://github.com/a/b")));
        assert!(is_allowed_download_uri(Some("Https://api.github.com/")));
        assert!(!is_allowed_download_uri(Some("HTTP://github.com/a/b")));
    }

    // Audit R1: `\` ends the authority for special schemes, so the host the
    // downloader (url crate) resolves must be the host that is checked.
    #[test]
    fn backslash_authority_cannot_smuggle_a_host() {
        assert!(!is_allowed_download_uri(Some(
            "https://evil.example\\@github.com/file.zip"
        )));
        assert!(!is_allowed_download_uri(Some(
            "https://evil.example\\github.com/file.zip"
        )));
        assert_eq!(
            host_of("https://evil.example\\@github.com/x"),
            Some("evil.example".to_string()),
            "the parsed host is the one the downloader would connect to"
        );
    }

    // User info alone is fine: the real host after '@' decides.
    #[test]
    fn user_info_drops_out_of_the_host() {
        assert!(is_allowed_download_uri(Some("https://user@github.com/a/b")));
        assert!(!is_allowed_download_uri(Some(
            "https://user@evil.example/a/b"
        )));
        assert_eq!(
            host_of("https://user@GitHub.com:443/a/b").as_deref(),
            Some("github.com")
        );
    }

    #[test]
    fn control_characters_and_whitespace_are_refused() {
        // WHATWG strips tab/newline before parsing, so the checked text would
        // differ from the text the downloader parses.
        assert!(!is_allowed_download_uri(Some(
            "https://evil.example\t@github.com/x"
        )));
        assert!(!is_allowed_download_uri(Some("https://evil .example/x")));
        assert!(!is_allowed_download_uri(Some(
            "https://evil.example\u{0}/x"
        )));
    }

    #[test]
    fn allowed_and_disallowed_hosts() {
        assert!(is_allowed_download_uri(Some(
            "https://github.com/alyxdeburca/moddeck/releases/latest"
        )));
        assert!(is_allowed_download_uri(Some(
            "https://release-assets.githubusercontent.com/x"
        )));
        assert!(is_allowed_download_uri(Some(
            "https://objects.githubusercontent.com/x"
        )));
        assert!(!is_allowed_download_uri(Some("https://evil.example/x")));
        assert!(!is_allowed_download_uri(Some(
            "http://github.com/alyxdeburca/moddeck/releases/latest"
        )));
        assert!(!is_allowed_download_uri(None));
        assert!(!is_allowed_download_uri(Some("https://")));
        assert!(!is_allowed_download_uri(Some("notaurl")));
    }
}
