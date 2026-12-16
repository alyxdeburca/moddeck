//! Console file write path rules (Rust port of the pure rules in
//! `src/ModDeck Mono/Services/Adapters/ConsoleFileServices.cs`
//! (`Ps3ConsoleFileService`, `XboxConsoleFileServiceUnavailable`) and
//! `src/ModDeck Mono/Services/Extra/RemoteEntryGuard.cs`).
//!
//! The FTP calls themselves live in the console layer; here only the rules
//! that run before any network call are ported: the "no connection" fault,
//! the rename name check, the drive list, and the opt-in remote entry guard
//! (D-102/D-103/D-107: on by construction in `WebManConsoleConnection`, and
//! a deviation from the old app, which deleted or renamed any listed console
//! item with no depth check).

use crate::console_paths;

/// The FTP client of a console file service. A marker: the real client is
/// owned by the host, and a missing client is what every write must fail on
/// before any network call.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct FtpClient;

/// Why a write did not happen.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum WriteFault {
    /// `InvalidOperationException` in the C#: the FTP client is missing, so
    /// the write stopped before any network call.
    NoFtpConnection,
    /// `ArgumentException` in the C#: a path or name was refused.
    Refused,
    /// `NotSupportedException` in the C#: the platform has no file service in
    /// this build (Xbox 360).
    NotSupported,
}

pub type WriteResult = Result<(), WriteFault>;

/// The pure rules of `Ps3ConsoleFileService`. `client` is `None` when the
/// host has no FTP connection (the C# client provider returns null); every
/// method must then fail with [`WriteFault::NoFtpConnection`] before any
/// network call.
#[derive(Debug, Default)]
pub struct Ps3ConsoleFileServiceRules;

impl Ps3ConsoleFileServiceRules {
    /// `DeleteAsync`.
    pub fn delete(&self, client: Option<FtpClient>) -> WriteResult {
        let _ = need_client(client)?;
        Ok(())
    }

    /// `RenameAsync`. The name is checked first (the C# throws
    /// `ArgumentException` synchronously, before the client getter runs).
    pub fn rename(&self, client: Option<FtpClient>, new_name: Option<&str>) -> WriteResult {
        rename_name_problem(new_name)?;
        let _ = need_client(client)?;
        Ok(())
    }

    /// `CreateFolderAsync`.
    pub fn create_folder(&self, client: Option<FtpClient>) -> WriteResult {
        let _ = need_client(client)?;
        Ok(())
    }

    /// `UploadAsync`.
    pub fn upload(&self, client: Option<FtpClient>) -> WriteResult {
        let _ = need_client(client)?;
        Ok(())
    }
}

fn need_client(client: Option<FtpClient>) -> Result<FtpClient, WriteFault> {
    client.ok_or(WriteFault::NoFtpConnection)
}

/// The `RenameAsync` name check: the new name must be a name, not a path
/// (empty, whitespace-only, or containing a slash or control character is
/// refused). The name becomes an FTP `RNTO` target, so CR/LF or any other
/// control character would inject commands into the FTP control stream —
/// the same hygiene `console_paths::problem_with` applies to remote paths.
pub fn rename_name_problem(new_name: Option<&str>) -> Result<(), WriteFault> {
    let refused = new_name.is_none_or(|n| {
        n.trim().is_empty() || n.contains('/') || n.chars().any(|c| c < ' ' || c == '\u{7f}')
    });
    if refused {
        return Err(WriteFault::Refused);
    }
    Ok(())
}

/// `NameOf`: the entry name of a console path, with trailing slashes
/// trimmed. "/dev_hdd0/game/BLUS30001/" gives "BLUS30001".
pub fn name_of(console_path: &str) -> String {
    let trimmed = console_path.trim_end_matches('/');
    match trimmed.rfind('/') {
        Some(last) => trimmed[last + 1..].to_string(),
        None => trimmed.to_string(),
    }
}

/// The PS3 drives a file manager is useful on (`GetDrives`): dev_hdd0,
/// dev_hdd1, dev_flash, dev_flash2, dev_flash3, dev_bdvd and the four USB
/// ports. A mount that is not there fails on listing with the FTP error.
pub fn ps3_drives() -> Vec<String> {
    let mut drives: Vec<String> = [
        "/dev_hdd0/",
        "/dev_hdd1/",
        "/dev_flash/",
        "/dev_flash2/",
        "/dev_flash3/",
        "/dev_bdvd/",
    ]
    .iter()
    .map(|d| d.to_string())
    .collect();

    for port in console_paths::USB_PORTS {
        drives.push(format!("/{port}/"));
    }

    drives
}

/// `XboxConsoleFileServiceUnavailable.Message`: Xbox file access needs
/// XDevkit (the M7 boundary, not decided yet), so this reports "not
/// connected" and every call fails with one clear message.
pub const XBOX_UNAVAILABLE_MESSAGE: &str = "Xbox 360 file access is not available in this build. It needs the Xbox development kit library (XDevkit), which is not part of this port yet.";

/// `RemoteEntryGuard`: opt-in wrapper that runs the console path guard on the
/// console path of a Delete, Rename or Download before it reaches the inner
/// service. It guards only paths built from a listed console entry (remote
/// data), never the path the user typed into the console path box. The guard
/// is a constructor argument: the default is off, and
/// `WebManConsoleConnection` turns it ON, per the settled rulings
/// D-102/D-103/D-107. A refused call is `Err` before the inner service is
/// called. No network call is made here.
#[derive(Debug, Clone, Copy)]
pub struct RemoteEntryGuard {
    /// When true, Delete, Rename and Download refuse any path the guard
    /// rejects.
    pub enabled: bool,
}

impl RemoteEntryGuard {
    pub fn new(enabled: bool) -> Self {
        Self { enabled }
    }

    /// The guarded `DeleteAsync`: `Ok` only when the path passes (or the
    /// guard is off) and the write can reach the client check.
    pub fn delete(
        &self,
        inner: &Ps3ConsoleFileServiceRules,
        client: Option<FtpClient>,
        console_path: Option<&str>,
        is_directory: bool,
    ) -> WriteResult {
        self.check(console_path, is_directory)?;
        inner.delete(client)
    }
}

impl RemoteEntryGuard {
    fn check(&self, console_path: Option<&str>, is_directory: bool) -> Result<(), WriteFault> {
        if !self.enabled {
            return Ok(());
        }

        if console_paths::problem_with(console_path, is_directory).is_some() {
            return Err(WriteFault::Refused);
        }

        Ok(())
    }
}

/// `WebManConsoleConnection`, as far as the write-path checks read it: a new
/// connection is not connected and has no file service.
#[derive(Debug, Default)]
pub struct Connection {
    connected: bool,
}

impl Connection {
    pub fn new() -> Self {
        Self::default()
    }

    pub fn is_connected(&self) -> bool {
        self.connected
    }

    /// `FileService` is only set once a connection is established.
    pub fn file_service(&self) -> Option<Ps3ConsoleFileServiceRules> {
        None
    }
}
