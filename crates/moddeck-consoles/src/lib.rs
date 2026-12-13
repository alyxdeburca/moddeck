//! ModDeck console transports (PLAN.md §9).
//!
//! - [`ps3`]: PlayStation 3 FTP (`ConsoleFtpSession`), webMAN MOD + PS3MAPI
//!   (`WebManClient`, incl. IDPS/PSID set and process memory read/write),
//!   binary `PARAM.SFO` reader (`ParamSfo`), and HTTP screenshot uploader.
//! - [`ps4`]: PlayStation 4 FTP (`Ps4FtpSession`) and safe USB copy (`copy_to_usb`).
//! - [`xbox360`]: Native Xbox 360 XBDM (`XbdmClient` implementing `ConsoleFileService`),
//!   JRPC2 (`JrpcClient`), STFS package reader/resigner (`stfs`), and Dashlaunch
//!   `launch.ini` round-trip editor (`LaunchIni`).
//! - [`discord`]: Native Linux Unix-socket Discord Rich Presence IPC client.
//! - [`transfers`]: Transport-agnostic transfer & uninstall state machine.

pub mod discord;
pub mod discovery;
pub mod ps3;
pub mod ps4;
pub mod transfers;
pub mod xbox360;
