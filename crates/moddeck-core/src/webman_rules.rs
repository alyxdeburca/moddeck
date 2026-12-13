//! webMAN, platform and parsing rules (Rust ports of the C# sources behind
//! the SelfCheck families `WebManGamesPageChecks`, `Ps3MountCommandChecks`,
//! `Ps3FollowupChecks`, `HardenedXmlChecks`, `TlsStrictChecks`,
//! `TransferHookChecks`, `Warnings4bChecks` and `ConsoleFileWriteChecks`).
//!
//! Sources ported here:
//! - `Services/Adapters/WebManGamesPage.cs` → [`games_page`]
//! - `Services/WebManMountUrls.cs` → [`mount_urls`]
//! - `Services/Adapters/Ps3WebManPresence.cs` (popup gate, same-console) → [`presence`]
//! - `Runtime/FullShellIntegration.cs` probe/upload path guards → [`transfer_hooks`]
//! - `Services/HardenedXmlSettings.cs`, `Services/GameUpdateParser.TryParse`
//!   (hardened wrapper; the shared `TitlePatch` parse lives in
//!   `crate::game_updates`, which is owned by another slice and was not
//!   edited) and `Services/Adapters/NewsFeedLoader` (hardened-parse slice)
//!   → [`hardened_xml`]
//! - `Extensions/HttpExtensions.cs` TLS policy predicates → [`tls_strict`]
//! - `Services/Adapters/ConsoleFileServices.cs` pure path-write rules and
//!   `Services/Extra/RemoteEntryGuard.cs` → [`console_file_write`]
//! - `Runtime/Startup/MaintenanceGate.cs`, `Runtime/Startup/StartupStatusCheck`
//!   (pure constants) and `Forms/Tools/PS3/New/ToolFormSupport.ShowWarning`
//!   (notice text) → [`warnings4b`]
//! - `Runtime/WebManConsoleConnection.ReleaseFtpDownloadHook` owner rule → [`ftp_hook`]
//!
//! Deferred (needs sockets, TLS fixtures or the .NET runtime; not portable
//! as pure rules, to be checked at the console/IO layer):
//! - `Ps3MountCommandChecks` part (2): the request-target checks against the
//!   loopback `FakeConsoleServer` (connected mount, not-connected, non-PS3,
//!   refused path send nothing). The pure builder part (1) is here.
//! - `Ps3FollowupChecks` probe cases 7–8 (`ProbeAsync` against a loopback
//!   port / the fake console).
//! - `TlsStrictChecks` socket/fixture cases: the loopback TLS listener, the
//!   PEM-bundle and native-BTLS fixture checks, the HttpClient handler state
//!   and the `ServicePointManager` global-policy case. Only the pure
//!   predicates are here.
//! - `Warnings4bChecks` loopback cases (HTTP 500 / timeout / Up and
//!   Maintenance bodies over a raw TCP listener).
//!
//! Pure rules only: no FTP, no sockets, no dialogs. Where the C# had no
//! `regex` dependency to mirror (the port's dependency list has none), the
//! HTML parsing is hand-rolled to match the C# regexes' behavior on the
//! checked shapes.

pub mod console_file_write;
pub mod ftp_hook;
pub mod games_page;
pub mod hardened_xml;
pub mod mount_urls;
pub mod presence;
pub mod tls_strict;
pub mod transfer_hooks;
pub mod warnings4b;
