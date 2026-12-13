//! Transport-agnostic console service contracts (PLAN.md §8 item 6).
//!
//! Port of `Services/Adapters/ConsoleFileServices.cs`, `Forms/Dialogs/Transfer/TransferContracts.cs`,
//! and `Forms/Tools/{PS3,XBOX}/New/*Contracts.cs`.
//!
//! `moddeck-consoles` provides the concrete PS3 (FTP + webMAN + PS3MAPI),
//! PS4 (FTP + USB), and Xbox 360 (XBDM + JRPC + STFS) implementations, while
//! `moddeck-ui` binds exclusively to these traits and DTOs.

use std::path::Path;
use std::sync::atomic::AtomicBool;

use anyhow::Result;
use serde::{Deserialize, Serialize};

use crate::enums::Platform;

/// One file or folder listed on a remote console filesystem (FTP or XBDM).
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
pub struct RemoteEntry {
    pub name: String,
    pub full_path: String,
    pub is_dir: bool,
    pub size: u64,
    pub modified: Option<String>,
}

/// Hardware temperatures reported by a console (webMAN PS3MAPI or JRPC/XBDM).
#[derive(Debug, Clone, Default, PartialEq, Eq, Serialize, Deserialize)]
pub struct ConsoleTemps {
    pub cpu_c: Option<u32>,
    pub gpu_c: Option<u32>,
    pub fan_percent: Option<u32>,
    pub raw_summary: String,
}

/// High-level console identification snapshot.
#[derive(Debug, Clone, Default, PartialEq, Eq, Serialize, Deserialize)]
pub struct ConsoleInfo {
    pub platform: Option<Platform>,
    pub name: String,
    pub firmware: String,
    pub title_id: Option<String>,
    pub current_game: Option<String>,
    pub idps: Option<String>,
    pub psid: Option<String>,
    pub cpu_key: Option<String>,
    pub temps: ConsoleTemps,
}

/// A mountable game entry discovered via webMAN `/games.ps3` or Xbox launcher.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
pub struct ConsoleGameEntry {
    pub title: String,
    pub title_id: String,
    pub path: String,
    pub mount_url: Option<String>,
    pub cover_url: Option<String>,
}

/// Power/reboot action across PS3 webMAN and Xbox 360 XBDM.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ConsolePowerAction {
    SoftReboot,
    HardReboot,
    Shutdown,
}

/// Buzzer beep pattern for PS3 webMAN.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum BuzzerMode {
    Single = 1,
    Double = 2,
    Triple = 3,
}

/// LED color + state for PS3 webMAN.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum LedColor {
    Red = 0,
    Green = 1,
    Yellow = 2,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum LedMode {
    Off = 0,
    On = 1,
    BlinkFast = 2,
    BlinkSlow = 3,
}

/// Transfer progress callback payload streamed from `moddeck-consoles` to the UI.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct ByteProgress {
    pub bytes_done: u64,
    pub bytes_total: Option<u64>,
    pub label: String,
}

/// Stage of a `TransferPipeline` run (mirrors `TransferDialog` status rules).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum TransferStage {
    Pending,
    Downloading,
    Extracting,
    BackingUp,
    Installing,
    Uninstalling,
    Completed,
    Cancelled,
    Failed,
}

/// Snapshot event emitted by the transfer pipeline.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct TransferEvent {
    pub stage: TransferStage,
    pub message: String,
    pub current_file: Option<String>,
    pub files_done: usize,
    pub files_total: usize,
    pub bytes_done: u64,
    pub bytes_total: Option<u64>,
}

/// Transport-agnostic console file service (`IConsoleFileService` parity).
///
/// Implemented by:
/// - `moddeck_consoles::ps3::Ps3FtpSession`
/// - `moddeck_consoles::ps4::Ps4FtpSession`
/// - `moddeck_consoles::xbox360::XbdmClient`
pub trait ConsoleFileService: Send + Sync {
    /// Human-readable backend description (e.g., `"PS3 FTP 192.168.1.50:21"`).
    fn endpoint_label(&self) -> String;

    /// Tests connectivity and returns `Ok(())` when the session is reachable.
    fn ping(&mut self) -> Result<()>;

    /// Lists entries inside `remote_dir` (e.g., `/dev_hdd0/game` or `Hdd1:\`).
    fn list_dir(&mut self, remote_dir: &str) -> Result<Vec<RemoteEntry>>;

    /// Checks whether a remote file exists.
    fn file_exists(&mut self, remote_path: &str) -> Result<bool>;

    /// Ensures `remote_dir` (and parents) exist on the console.
    fn create_dir_all(&mut self, remote_dir: &str) -> Result<()>;

    /// Uploads `local_path` to `remote_path`, reporting progress and honoring `cancel`.
    fn upload_file(
        &mut self,
        local_path: &Path,
        remote_path: &str,
        cancel: &AtomicBool,
        on_progress: &mut dyn FnMut(ByteProgress),
    ) -> Result<u64>;

    /// Downloads `remote_path` to `local_path`, reporting progress and honoring `cancel`.
    fn download_file(
        &mut self,
        remote_path: &str,
        local_path: &Path,
        cancel: &AtomicBool,
        on_progress: &mut dyn FnMut(ByteProgress),
    ) -> Result<u64>;

    /// Deletes a single remote file.
    fn delete_file(&mut self, remote_path: &str) -> Result<()>;

    /// Deletes an empty remote directory.
    fn delete_dir(&mut self, remote_dir: &str) -> Result<()>;

    /// Renames or moves a remote file or directory.
    fn rename(&mut self, from_path: &str, to_path: &str) -> Result<()>;
}
