//! The FTP download hook owner rule (Rust port of the pure rule in
//! `Runtime/WebManConsoleConnection.ReleaseFtpDownloadHook`, exercised by
//! `Ps3FollowupChecks.FtpHookReleasesOnlyItsOwner`).
//!
//! In the C# the hook is the `AppHost.FtpDownloadFile` static: the service
//! that registers itself is its owner, releasing another owner leaves the
//! hook, and releasing the owner clears it. The static stays in the shell
//! layer; here the owner rule is modelled per registry, with the same
//! semantics.

/// The owner rule of the static download hook. `owner` is the identity of
/// the registering service (the C# compares references).
#[derive(Debug, Default)]
pub struct FtpDownloadHook {
    owner: Option<usize>,
}

impl FtpDownloadHook {
    pub fn new() -> Self {
        Self::default()
    }

    /// Whether the hook is set (`AppHost.FtpDownloadFile != null`).
    pub fn is_set(&self) -> bool {
        self.owner.is_some()
    }

    /// `RegisterWithAppHost`: the service sets the hook and becomes its
    /// owner.
    pub fn register(&mut self, owner: usize) {
        self.owner = Some(owner);
    }

    /// `ReleaseFtpDownloadHook(service)`: clears the hook only when the
    /// released service owns it. Returns whether it was cleared.
    pub fn release(&mut self, owner: usize) -> bool {
        if self.owner == Some(owner) {
            self.owner = None;
            true
        } else {
            false
        }
    }
}
