//! Read-only webMAN presence rules (Rust port of
//! `src/ModDeck Mono/Services/Adapters/Ps3WebManPresence.cs`).
//!
//! Only the pure parts are ported here: the popup gate and the same-console
//! comparison. The probe itself (`ProbeAsync`) makes an HTTP GET to the
//! console and is deferred to the console layer (it needs sockets).
//!
//! The old check, `WebManExtensions.IsWebManInstalled`, wrote the console
//! LED; its helper swallowed every error, so the call returned true whenever
//! the write did not throw, which is always. This port does not use it
//! (deviation, see the C# report).

use crate::enums::Platform;
use crate::settings::ConsoleProfile;

/// webMAN's game-info path, the one the probe reads: `/cpursx.ps3?/sman.ps3`.
/// A read only; kept here so the request shape stays next to the gate rules.
pub const PROBE_PATH: &str = "/cpursx.ps3?/sman.ps3";

/// The popup gate the PS3 transfer operations use: true only when the profile
/// is a PS3 and is the connected console, and the connection recorded that
/// webMAN answered. It reads cached values and does no I/O, so it is safe on
/// any thread. Any other profile, or no profile, gets false.
///
/// `connected` is the connected profile (or `None` when not connected) and
/// `web_man_installed` is the flag the connection recorded at connect; they
/// are the C# delegate arguments.
pub fn popup_gate(
    profile: Option<&ConsoleProfile>,
    connected: Option<&ConsoleProfile>,
    web_man_installed: bool,
) -> bool {
    let Some(profile) = profile else {
        return false;
    };

    if profile.platform != Platform::Ps3 {
        return false;
    }

    if !same_console(Some(profile), connected) {
        return false;
    }

    web_man_installed
}

/// True when both profiles name the same console address (trimmed,
/// case-insensitive). A null profile or an empty address is never the same
/// console.
pub fn same_console(a: Option<&ConsoleProfile>, b: Option<&ConsoleProfile>) -> bool {
    let (Some(a), Some(b)) = (a, b) else {
        return false;
    };

    if std::ptr::eq(a, b) {
        return true;
    }

    let x = a.address.as_deref().map(str::trim).unwrap_or_default();
    let y = b.address.as_deref().map(str::trim).unwrap_or_default();

    !x.is_empty() && x.eq_ignore_ascii_case(y)
}
