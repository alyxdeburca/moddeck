//! Startup and tool-form warning rules (Rust port of the pure parts behind
//! `Tests/SelfCheck/Warnings4bChecks.cs`):
//! - `Runtime/Startup/MaintenanceGate.cs` (D-63) — the maintenance decision;
//! - `Runtime/Startup/StartupStatusCheck.cs` — the tri-state server status
//!   and the 15 s default timeout (Q-011);
//! - `Forms/Tools/PS3/New/ToolFormSupport.cs` `ShowWarning` (D-178) — the
//!   non-blocking notice line.
//!
//! The loopback cases of `Warnings4bChecks` (HTTP 500, timeout, Up and
//! Maintenance bodies over a raw TCP listener) are deferred to the console
//! layer: they need sockets.

/// The tri-state server status (`ServerStatus`). The three members are
/// distinct: only an explicit maintenance signal may request exit (D-63).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ServerStatus {
    /// The body was exactly "OK" (ignoring case, no trimming).
    Up,
    /// A successful response with any other body (the old "Database status
    /// not OK" rule, MainWindow.cs:353-357).
    Maintenance,
    /// A non-success HTTP status, a timeout, a cancelled token or any other
    /// exception.
    Unreachable,
}

/// The maintenance decision (`MaintenanceDecision`):
/// [`show_maintenance_message`](MaintenanceDecision::show_maintenance_message)
/// and [`request_exit`](MaintenanceDecision::request_exit) are both true or
/// both false. `request_exit` only asks the caller to exit; it does not stop
/// startup.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct MaintenanceDecision {
    pub show_maintenance_message: bool,
    pub request_exit: bool,
}

/// `MaintenanceGate.Decide`: maintenance applies when an internet connection
/// was detected and the status check did not return OK (the status is OK
/// unless the server gave an explicit maintenance signal). Ported from
/// MainWindow.Load (old source: Forms/Windows/MainWindow.cs:207-216). Pure:
/// no UI, no I/O, no settings.
pub fn maintenance_gate_decide(internet_available: bool, status_ok: bool) -> MaintenanceDecision {
    let maintenance = internet_available && !status_ok;
    MaintenanceDecision {
        show_maintenance_message: maintenance,
        request_exit: maintenance,
    }
}

/// Default request timeout (Q-011): 15 s, so an unreachable server does not
/// stall Linux startup for the 100 s the old default allowed.
pub const DEFAULT_TIMEOUT_SECONDS: u64 = 15;

/// User-Agent sent with the status request (same string as the old app).
pub const STATUS_USER_AGENT: &str = "ArisenStudio-CheckDatabaseStatus";

/// `ToolFormSupport.ShowWarning` in non-blocking mode
/// (`ToolFormSupport.NonBlockingErrors = true`): one "TOOL-NOTICE" line
/// instead of a dialog. The blocking path (a `MessageBox`) is UI and stays in
/// the shell layer.
pub fn non_blocking_warning_line(title: &str, message: &str) -> String {
    format!("TOOL-NOTICE: {title}: {message}")
}
