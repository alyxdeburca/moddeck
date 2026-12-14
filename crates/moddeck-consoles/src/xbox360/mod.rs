//! Xbox 360 native transports: XBDM (TCP 730), JRPC2, STFS package resigner,
//! and Dashlaunch `launch.ini` editor (PLAN.md §9.2 — unlocks TODO.MD §1–§2).

pub mod dashlaunch;
pub mod jrpc;
pub mod stfs;
pub mod xbdm;

pub use dashlaunch::{DEFAULT_LAUNCH_INI_PATH, LaunchIni};
pub use jrpc::{JrpcClient, XNotifyType};
pub use stfs::{
    StfsFileEntry, StfsMagic, StfsMetadata, StfsResignIds, extract_stfs_file, list_stfs_files,
    parse_stfs_metadata, rehash_stfs_l0_table, resign_stfs_in_place,
};
pub use xbdm::{DEFAULT_XBDM_PORT, XbdmClient, XbdmConfig, XboxModuleEntry};
