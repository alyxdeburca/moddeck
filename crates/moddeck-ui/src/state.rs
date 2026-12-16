//! Application state, catalogue caches, live console session management,
//! async transfer tracking, and dialog routing (PLAN.md §10.2).

use std::collections::HashMap;
use std::path::PathBuf;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};

use moddeck_consoles::discord::{DEFAULT_DISCORD_APP_ID, DiscordRpcClient, PresenceActivity};
use moddeck_consoles::discovery::DiscoveredConsole;
use moddeck_consoles::ps3::webman::{Ps3CheatEntry, Ps3Process};
use moddeck_consoles::ps3::{ConsoleFtpSession, FtpConfig, WebManClient};
use moddeck_consoles::xbox360::{
    JrpcClient, LaunchIni, StfsFileEntry, StfsMetadata, XNotifyType, XbdmClient, XbdmConfig,
    XboxModuleEntry,
};
use moddeck_core::console_service::{
    BuzzerMode, ConsoleFileService, ConsoleGameEntry, ConsoleInfo, LedColor, LedMode, RemoteEntry,
    TransferStage,
};
use moddeck_core::database::{DatabaseClient, ModDeckGitHubRelease, PackagesKind};
use moddeck_core::enums::{Platform, PlatformType, SettingsCategoryType};
use moddeck_core::io::UserFolders;
use moddeck_core::l10n;
use moddeck_core::models::{
    AppItemData, CategoryItem, DownloadFiles, FavoriteGame, FavoriteMod, GameItemDataPs3,
    GameSaveItemData, ModItemData, PackageItemData, StatsData, TrainerGameItem,
};
use moddeck_core::runtime_rules::updater::ModDeckReleaseInfo;
use moddeck_core::settings::{
    ConsoleProfile, CustomItemData, FavoriteItem, LoadOutcome, SettingsData, load_settings,
    save_settings,
};
use moddeck_core::window_policy::page_keys;

use crate::assets::ImageCache;

/// Shown instead of blocking whenever a transfer or probe holds the console
/// session lock (U1): every UI-thread lock site uses `try_lock` and surfaces
/// this through its dialog feedback/status mechanism.
pub const CONSOLE_BUSY: &str = "Console is busy — a transfer or probe is in progress.";

/// Active top command bar tab (`Home | Tools`).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum CommandTab {
    Home,
    Tools,
}

/// Active sort column for library tables.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum SortOrder {
    NameAsc,
    NameDesc,
    CategoryAsc,
    AuthorAsc,
}

/// Connection lifecycle status for the status bar & header pill.
#[derive(Debug, Clone, PartialEq, Eq)]
#[allow(dead_code)]
pub enum ConnectionStatus {
    Disconnected,
    Connecting(String),
    Connected {
        profile_name: String,
        endpoint: String,
        platform: Platform,
    },
    Error(String),
}

impl ConnectionStatus {
    pub fn is_connected(&self) -> bool {
        matches!(self, Self::Connected { .. })
    }

    pub fn label(&self) -> String {
        match self {
            Self::Disconnected => "Not connected".into(),
            Self::Connecting(msg) => format!("Connecting: {msg}"),
            Self::Connected {
                profile_name,
                endpoint,
                ..
            } => format!("Connected · {profile_name} ({endpoint})"),
            Self::Error(err) => format!("Connection error: {err}"),
        }
    }
}

/// Unified row projection displayed by the generic `LibraryPage` across all 9 leaves.
#[derive(Debug, Clone)]
#[allow(dead_code)]
pub struct LibraryRow {
    pub id: String,
    pub mod_id: Option<i64>,
    pub category_id: String,
    pub name: String,
    pub category: String,
    pub region: String,
    pub version: String,
    pub author: String,
    pub mod_type: String,
    pub status_tag: String,
    pub is_favorite: bool,
    pub detail: DetailPayload,
}

/// Rich item payload backing all 12 detail modals (Phase 4).
#[derive(Debug, Clone)]
#[allow(dead_code)]
pub enum DetailPayload {
    ModItem {
        item: ModItemData,
        kind: DetailModalKind,
    },
    Package(PackageItemData),
    GameSave(GameSaveItemData),
    Ps3Cheat(GameItemDataPs3),
    Trainer(TrainerGameItem),
    Ps4App(AppItemData),
    CustomMod(CustomItemData),
    GameCategory(CategoryItem),
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
#[allow(dead_code)]
pub enum DetailModalKind {
    GameMod,
    Homebrew,
    Resource,
    Package,
    GameSave,
    GameCheats,
    GamePatches,
    Trainer,
    Ps4App,
    CustomMod,
    GameUpdates,
    GameRegions,
}

/// Active modal dialog shown over the shell (all ~30 `--form` dialogs).
#[derive(Debug, Clone)]
#[allow(dead_code)]
pub enum ActiveDialog {
    Detail {
        payload: DetailPayload,
        active_tab: usize, // 0 = Description, 1 = Downloads / Cheats
        selected_file_idx: usize,
        cheats: Vec<Ps3CheatEntry>,
        processes: Vec<Ps3Process>,
        selected_pid: Option<u32>,
        status_note: Option<String>,
    },
    Transfer {
        title: String,
        stage: TransferStage,
        message: String,
        files_done: usize,
        files_total: usize,
        bytes_done: u64,
        bytes_total: Option<u64>,
        log_lines: Vec<String>,
    },
    SetupWizard {
        step: usize, // 0 = Welcome, 1 = Console Profiles, 2 = Finish
        scanning: bool,
        discovered: Vec<DiscoveredConsole>,
        scan_status: String,
    },
    Connections {
        scanning: bool,
        discovered: Vec<DiscoveredConsole>,
        scan_status: String,
    },
    NewProfile {
        edit_idx: Option<usize>,
        name: String,
        host: String,
        port: String,
        username: String,
        password: String,
        use_default_login: bool,
        goldhen: bool,
        platform: Platform,
    },
    EditLogin {
        username: String,
        password: String,
        use_default: bool,
    },
    Update {
        checking: bool,
        release: Option<ModDeckReleaseInfo>,
        staged_script: Option<PathBuf>,
        status: String,
    },
    SortOptions,
    DataView {
        title: String,
        entries: Vec<(String, String)>,
    },
    ListView {
        title: String,
        items: Vec<String>,
    },
    BackupFile,
    ReportIssue,
    RequestMods,
    PackagesFaq,
    EasterEgg,
    CrashReport {
        log_excerpt: String,
    },
    // PS3 Tools (Phase 6 + Milestone 2 editable forms)
    Ps3ConsoleManager {
        info: Option<ConsoleInfo>,
        idps_input: String,
        psid_input: String,
        notify_input: String,
        buzzer_mode: BuzzerMode,
        led_color: LedColor,
        led_mode: LedMode,
        feedback: String,
    },
    Ps3GameLauncher {
        games: Vec<ConsoleGameEntry>,
        feedback: String,
    },
    Ps3BootPlugins {
        lines: Vec<String>,
        feedback: String,
    },
    Ps3BackupFiles {
        files: Vec<PathBuf>,
        feedback: String,
    },
    Ps3PackageFiles {
        packages: Vec<RemoteEntry>,
        feedback: String,
    },
    Ps3TakeScreenshot {
        endpoint: String,
        last_saved: Option<String>,
        feedback: String,
    },
    // Xbox 360 Tools (Phase 6 + Phase 7 + Milestone 2 editable forms)
    XboxConsoleManager {
        info: Option<ConsoleInfo>,
        notify_input: String,
        notify_icon: XNotifyType,
        feedback: String,
    },
    XboxDashlaunch {
        default_path: String,
        ini_text: String,
        plugins: Vec<(String, String)>,
        noupdater: bool,
        liveblock: bool,
        feedback: String,
    },
    XboxGameLauncher {
        xex_path: String,
        directory: String,
        feedback: String,
    },
    XboxSaveResigner {
        file_path: String,
        profile_id: String,
        console_id: String,
        device_id: String,
        parsed: Option<StfsMetadata>,
        embedded_files: Vec<StfsFileEntry>,
        console_profiles: Vec<String>,
        feedback: String,
    },
    XboxModuleLoader {
        module_path: String,
        loaded_modules: Vec<XboxModuleEntry>,
        feedback: String,
    },
    XboxNeighborhood {
        console_name: String,
        feedback: String,
    },
    XboxTakeScreenshot {
        last_saved: Option<String>,
        feedback: String,
    },
    XboxXuidSpoofer {
        address_hex: String,
        xuid_hex: String,
        feedback: String,
    },
    XboxHdKey {
        key_input: String,
        feedback: String,
    },
    NewCustomMod {
        name: String,
        category: String,
        version: String,
        description: String,
        file_path: String,
    },
    GameUpdatesFinder {
        title_id: String,
        results: Vec<(String, String, String)>,
        feedback: String,
    },
    GameRegionsEditor,
}

/// Cached catalogue & dashboard payloads fetched asynchronously from `db.modco.ie` and GitHub.
#[derive(Default)]
pub struct CatalogueCache {
    pub categories: Vec<CategoryItem>,
    pub category_titles: HashMap<String, String>,
    pub favorite_games: Vec<FavoriteGame>,
    pub favorite_mods: Vec<FavoriteMod>,
    pub stats: Option<StatsData>,
    pub releases: Vec<ModDeckGitHubRelease>,
    pub ps3_game_mods: Vec<ModItemData>,
    pub ps3_homebrew: Vec<ModItemData>,
    pub ps3_resources: Vec<ModItemData>,
    pub ps3_cheats: Vec<GameItemDataPs3>,
    pub ps3_packages: HashMap<&'static str, Vec<PackageItemData>>,
    pub ps4_homebrew: Vec<AppItemData>,
    pub x360_game_mods: Vec<ModItemData>,
    pub x360_homebrew: Vec<ModItemData>,
    pub x360_trainers: Vec<TrainerGameItem>,
    pub game_saves: Vec<GameSaveItemData>,
}

/// Live connected console session handle (held behind a mutex for background tasks).
pub enum LiveConsoleSession {
    Ps3 {
        ftp: ConsoleFtpSession,
        webman: WebManClient,
    },
    Ps4 {
        ftp: ConsoleFtpSession,
    },
    Xbox360 {
        xbdm: XbdmClient,
    },
}

/// Central ModDeck application state held by `ModDeckShell`.
pub struct AppState {
    pub smoke_mode: bool,
    pub settings_path: PathBuf,
    pub settings: SettingsData,
    pub active_platform: Platform,
    pub active_profile_idx: Option<usize>,
    pub active_tab: CommandTab,
    pub active_page: String,
    pub active_pkg_kind: &'static str,
    pub search_query: String,
    pub filter_region: String,
    pub favorites_only: bool,
    pub sort_order: SortOrder,
    pub selected_row_idx: Option<usize>,
    pub settings_tab: usize,
    pub connection: ConnectionStatus,
    pub current_game_label: Option<String>,
    pub session: Arc<Mutex<Option<LiveConsoleSession>>>,
    pub remote_cwd: String,
    pub remote_entries: Vec<RemoteEntry>,
    pub remote_status: String,
    pub screenshot_upload_endpoint: String,
    pub loading_message: Option<String>,
    pub status_banner: String,
    pub available_update: Option<ModDeckReleaseInfo>,
    pub active_dialog: Option<ActiveDialog>,
    pub transfer_cancel: Arc<AtomicBool>,
    pub cache: CatalogueCache,
    pub image_cache: ImageCache,
    pub discord_connected: bool,
}

impl AppState {
    /// Loads real user settings from `~/.config/ModDeck/SettingsData.json` and
    /// initializes embedded localization.
    pub fn load_live() -> Self {
        let folders = UserFolders::current();
        let settings_path = PathBuf::from(&folders.app_data).join("SettingsData.json");
        let (mut settings, outcome) = load_settings(&settings_path);
        if settings.console_profiles.is_empty() {
            settings.console_profiles.push(default_ps3_profile());
            settings.console_profiles.push(default_xbox_profile());
        }
        let status_banner = match outcome {
            LoadOutcome::Loaded => "Ready".into(),
            LoadOutcome::Defaults => "Ready (default configuration)".into(),
            LoadOutcome::CorruptCopy(copy) => {
                format!("Recovered corrupt settings (backup at {copy})")
            }
        };

        let _ = l10n::install_embedded_language(Some(&settings.language));

        let active_profile_idx = settings
            .console_profiles
            .iter()
            .position(|p| p.is_default)
            .or(if settings.console_profiles.is_empty() {
                None
            } else {
                Some(0)
            });
        let active_platform = active_profile_idx
            .and_then(|i| settings.console_profiles.get(i))
            .map(|p| p.platform)
            .unwrap_or(Platform::Ps3);

        let cache_dir = PathBuf::from(&folders.app_data).join("Cache/images");
        let mut state = Self {
            smoke_mode: false,
            settings_path,
            settings,
            active_platform,
            active_profile_idx,
            active_tab: CommandTab::Home,
            active_page: page_keys::DASHBOARD.to_string(),
            active_pkg_kind: "Games",
            search_query: String::new(),
            filter_region: "All".to_string(),
            favorites_only: false,
            sort_order: SortOrder::NameAsc,
            selected_row_idx: None,
            settings_tab: 0,
            connection: ConnectionStatus::Disconnected,
            current_game_label: None,
            session: Arc::new(Mutex::new(None)),
            remote_cwd: default_remote_root(active_platform).to_string(),
            remote_entries: Vec::new(),
            remote_status: "Connect to a console to browse files.".into(),
            screenshot_upload_endpoint: String::new(),
            loading_message: None,
            status_banner,
            available_update: None,
            active_dialog: None,
            transfer_cancel: Arc::new(AtomicBool::new(false)),
            cache: CatalogueCache::default(),
            image_cache: ImageCache::new(cache_dir, 96),
            discord_connected: false,
        };

        if state.settings.always_show_presence {
            state.sync_discord_presence();
        }
        state
    }

    /// Deterministic offline state for `--smoke` and `--form` captures (PLAN.md §13).
    pub fn new_smoke() -> Self {
        let tmp = std::env::temp_dir().join(format!("moddeck-smoke-{}", std::process::id()));
        let settings_path = tmp.join("SettingsData.json");
        let settings = SettingsData {
            first_time_use: false,
            console_profiles: vec![default_ps3_profile(), default_xbox_profile()],
            ..Default::default()
        };
        let _ = l10n::install_embedded_language(Some("English"));

        let cache = CatalogueCache {
            stats: Some(StatsData {
                total_downloads: 1_842_310,
                total_mods: 4_291,
            }),
            releases: vec![ModDeckGitHubRelease {
                tag_name: format!("v{}", env!("CARGO_PKG_VERSION")),
                name: Some(format!("ModDeck v{}", env!("CARGO_PKG_VERSION"))),
                body: Some("- Native Rust + GPUI desktop port\n- PS3 FTP, webMAN & PS3MAPI\n- Xbox 360 XBDM, JRPC2, STFS Resigner & Dashlaunch".into()),
                html_url: moddeck_core::urls::MODDECK_RELEASES_PAGE.into(),
                published_at: Some("2026-12-13".into()),
                draft: false,
                prerelease: true,
            }],
            ps3_game_mods: vec![sample_mod_item()],
            ..Default::default()
        };

        Self {
            smoke_mode: true,
            settings_path,
            settings,
            active_platform: Platform::Ps3,
            active_profile_idx: Some(0),
            active_tab: CommandTab::Home,
            active_page: page_keys::DASHBOARD.to_string(),
            active_pkg_kind: "Games",
            search_query: String::new(),
            filter_region: "All".to_string(),
            favorites_only: false,
            sort_order: SortOrder::NameAsc,
            selected_row_idx: Some(0),
            settings_tab: 0,
            connection: ConnectionStatus::Disconnected,
            current_game_label: None,
            session: Arc::new(Mutex::new(None)),
            remote_cwd: "/dev_hdd0/".to_string(),
            remote_entries: Vec::new(),
            remote_status: "Offline smoke mode".into(),
            screenshot_upload_endpoint: String::new(),
            loading_message: None,
            status_banner: "Smoke mode (offline)".into(),
            available_update: None,
            active_dialog: None,
            transfer_cancel: Arc::new(AtomicBool::new(false)),
            cache,
            image_cache: ImageCache::new(tmp.join("images"), 32),
            discord_connected: false,
        }
    }

    pub fn persist_settings(&mut self) {
        if self.smoke_mode {
            return;
        }
        if let Err(err) = save_settings(&self.settings_path, &self.settings) {
            self.status_banner = format!("Failed to save settings: {err}");
        }
    }

    pub fn active_profile(&self) -> Option<&ConsoleProfile> {
        self.active_profile_idx
            .and_then(|i| self.settings.console_profiles.get(i))
    }

    pub fn active_profile_label(&self) -> String {
        match self.active_profile() {
            Some(p) => {
                let name = p.name.as_deref().unwrap_or("Default Profile");
                let plat = platform_short_name(p.platform);
                format!("{name} · {plat}")
            }
            None => format!("No Profile · {}", platform_short_name(self.active_platform)),
        }
    }

    pub fn select_profile(&mut self, index: usize) {
        if let Some(profile) = self.settings.console_profiles.get(index) {
            self.active_profile_idx = Some(index);
            self.active_platform = profile.platform;
            self.remote_cwd = default_remote_root(profile.platform).to_string();
            for (i, p) in self.settings.console_profiles.iter_mut().enumerate() {
                p.is_default = i == index;
            }
            self.persist_settings();
            self.sync_discord_presence();
        }
    }

    pub fn switch_language(&mut self, display_name: &str) {
        self.settings.language = display_name.to_string();
        let res = l10n::install_embedded_language(Some(display_name));
        self.status_banner = format!(
            "Language: {} ({}, {} strings)",
            display_name, res.requested, res.entry_count
        );
        self.persist_settings();
    }

    pub fn sync_discord_presence(&mut self) {
        if self.smoke_mode || !self.settings.always_show_presence {
            self.discord_connected = false;
            return;
        }
        let page_title = if let Some(game) = self.current_game_label.as_deref() {
            format!("Playing {game}")
        } else {
            page_display_title(&self.active_page).to_string()
        };
        let plat = platform_full_name(self.active_platform);
        let activity = PresenceActivity::browsing(&page_title, plat);
        if let Ok(mut client) = DiscordRpcClient::connect(DEFAULT_DISCORD_APP_ID) {
            let _ = client.set_activity(&activity);
            self.discord_connected = true;
        } else {
            self.discord_connected = false;
        }
    }

    /// Connects to the active console profile using its native Rust transport
    /// (PS3 FTP + webMAN, PS4 FTP, or Xbox 360 XBDM).
    pub fn connect_active_profile(&mut self) -> Result<String, String> {
        let Some(profile) = self.active_profile().cloned() else {
            return Err("No console profile selected. Add one in Profiles first.".into());
        };
        let host = profile.address.unwrap_or_default();
        if host.trim().is_empty() {
            return Err("Console IP address is empty. Configure it in Profiles.".into());
        }
        let profile_name = profile.name.unwrap_or_else(|| "Console".into());
        // Honor the "Anonymous Login" toggle: when it is on, the stored
        // credentials are ignored and anonymous is used, matching what the
        // profile editor promises. Previously the toggle was display-only.
        let (user, pass) = if profile.use_default_login {
            ("anonymous".to_string(), "anonymous".to_string())
        } else {
            (
                profile
                    .username
                    .clone()
                    .unwrap_or_else(|| "anonymous".into()),
                profile
                    .password
                    .clone()
                    .unwrap_or_else(|| "anonymous".into()),
            )
        };

        match profile.platform {
            Platform::Ps3 => {
                let port = u16::try_from(profile.port).unwrap_or(21);
                let mut ftp = ConsoleFtpSession::connect(FtpConfig::ps3(&host, port, &user, &pass))
                    .map_err(|e| format!("{e:#}"))?;
                let endpoint = ftp.endpoint_label();
                let entries = ftp.list_dir(&self.remote_cwd).unwrap_or_default();
                let webman = WebManClient::new(&host, 80).map_err(|e| format!("{e:#}"))?;
                // Instant store under the lock (connect flows are out of U1 scope; no
                // network I/O happens while the guard is held).
                *self.session.lock().unwrap() = Some(LiveConsoleSession::Ps3 { ftp, webman });
                self.remote_entries = entries;
                self.remote_status = format!("Connected to {endpoint}");
                self.connection = ConnectionStatus::Connected {
                    profile_name: profile_name.clone(),
                    endpoint: endpoint.clone(),
                    platform: Platform::Ps3,
                };
                Ok(endpoint)
            }
            Platform::Ps4 => {
                let port = u16::try_from(profile.port).unwrap_or(2121);
                let mut ftp = ConsoleFtpSession::connect(FtpConfig::ps4(&host, port, &user, &pass))
                    .map_err(|e| format!("{e:#}"))?;
                let endpoint = ftp.endpoint_label();
                let entries = ftp.list_dir(&self.remote_cwd).unwrap_or_default();
                // Instant store under the lock (see the PS3 branch above).
                *self.session.lock().unwrap() = Some(LiveConsoleSession::Ps4 { ftp });
                self.remote_entries = entries;
                self.remote_status = format!("Connected to {endpoint}");
                self.connection = ConnectionStatus::Connected {
                    profile_name: profile_name.clone(),
                    endpoint: endpoint.clone(),
                    platform: Platform::Ps4,
                };
                Ok(endpoint)
            }
            Platform::Xbox360 => {
                let port = u16::try_from(profile.port).unwrap_or(730);
                let mut xbdm = XbdmClient::connect(XbdmConfig::new(&host, port))
                    .map_err(|e| format!("{e:#}"))?;
                let endpoint = xbdm.endpoint_label();
                let entries = xbdm.list_dir(&self.remote_cwd).unwrap_or_default();
                // Instant store under the lock (see the PS3 branch above).
                *self.session.lock().unwrap() = Some(LiveConsoleSession::Xbox360 { xbdm });
                self.remote_entries = entries;
                self.remote_status = format!("Connected to {endpoint}");
                self.connection = ConnectionStatus::Connected {
                    profile_name: profile_name.clone(),
                    endpoint: endpoint.clone(),
                    platform: Platform::Xbox360,
                };
                Ok(endpoint)
            }
        }
    }

    /// Cancels any in-progress transfer job.
    pub fn cancel_active_transfer(&self) {
        self.transfer_cancel.store(true, Ordering::Relaxed);
    }

    /// Builds filtered + sorted rows for the currently active library page.
    pub fn current_library_rows(&self) -> Vec<LibraryRow> {
        let mut rows = match self.active_page.as_str() {
            page_keys::GAMES => self
                .cache
                .categories
                .iter()
                .filter(|c| c.kind.eq_ignore_ascii_case("game"))
                .map(|c| LibraryRow {
                    id: c.id.clone(),
                    mod_id: None,
                    category_id: c.id.clone(),
                    name: c.title.clone(),
                    category: c.id.clone(),
                    region: if c.regions.is_empty() {
                        "All".into()
                    } else {
                        c.regions.join(", ")
                    },
                    version: "—".into(),
                    author: "Database".into(),
                    mod_type: "Game".into(),
                    status_tag: format!("{} regions", c.regions.len()),
                    is_favorite: false,
                    detail: DetailPayload::GameCategory(c.clone()),
                })
                .collect(),
            page_keys::GAME_MODS => {
                let src = match self.active_platform {
                    Platform::Xbox360 => &self.cache.x360_game_mods,
                    _ => &self.cache.ps3_game_mods,
                };
                src.iter()
                    .map(|m| self.mod_to_row(m, DetailModalKind::GameMod))
                    .collect()
            }
            page_keys::HOMEBREW => match self.active_platform {
                Platform::Ps4 => self
                    .cache
                    .ps4_homebrew
                    .iter()
                    .map(|a| LibraryRow {
                        id: a.id.to_string(),
                        mod_id: Some(a.id),
                        category_id: a.category_id.clone(),
                        name: a.name.clone(),
                        category: a.category_id.clone(),
                        region: a.title_id.clone().unwrap_or_else(|| "PS4".into()),
                        version: a.version.clone().unwrap_or_else(|| "1.0".into()),
                        author: a.created_by.clone(),
                        mod_type: "Homebrew".into(),
                        status_tag: format!("{} pkg", a.download_files.len()),
                        is_favorite: self.is_favorite(a.id),
                        detail: DetailPayload::Ps4App(a.clone()),
                    })
                    .collect(),
                Platform::Xbox360 => self
                    .cache
                    .x360_homebrew
                    .iter()
                    .map(|m| self.mod_to_row(m, DetailModalKind::Homebrew))
                    .collect(),
                Platform::Ps3 => self
                    .cache
                    .ps3_homebrew
                    .iter()
                    .map(|m| self.mod_to_row(m, DetailModalKind::Homebrew))
                    .collect(),
            },
            page_keys::RESOURCES => self
                .cache
                .ps3_resources
                .iter()
                .map(|m| self.mod_to_row(m, DetailModalKind::Resource))
                .collect(),
            page_keys::PKG_STORE => self
                .cache
                .ps3_packages
                .get(self.active_pkg_kind)
                .map(|list| {
                    list.iter()
                        .filter(|p| !p.is_name_missing())
                        .map(|p| LibraryRow {
                            id: p.title_id.clone().unwrap_or_else(|| p.id.to_string()),
                            mod_id: Some(p.id),
                            category_id: self.active_pkg_kind.into(),
                            name: p.name.clone().unwrap_or_default(),
                            category: p
                                .category
                                .clone()
                                .unwrap_or_else(|| self.active_pkg_kind.into()),
                            region: p.region.clone().unwrap_or_else(|| "ALL".into()),
                            version: p.modified_date.clone().unwrap_or_else(|| "—".into()),
                            author: p.title_id.clone().unwrap_or_else(|| "—".into()),
                            mod_type: "PKG".into(),
                            status_tag: p.size.clone().unwrap_or_else(|| "PKG".into()),
                            is_favorite: self.is_favorite(p.id),
                            detail: DetailPayload::Package(p.clone()),
                        })
                        .collect()
                })
                .unwrap_or_default(),
            page_keys::GAME_CHEATS => self
                .cache
                .ps3_cheats
                .iter()
                .map(|g| LibraryRow {
                    id: g.file.clone(),
                    mod_id: None,
                    category_id: "cheats".into(),
                    name: g.game.clone(),
                    category: "Cheats".into(),
                    region: g.region.clone(),
                    version: g.version.clone(),
                    author: "Database".into(),
                    mod_type: "Cheat".into(),
                    status_tag: "PS3MAPI".into(),
                    is_favorite: false,
                    detail: DetailPayload::Ps3Cheat(g.clone()),
                })
                .collect(),
            page_keys::GAME_SAVES => self
                .cache
                .game_saves
                .iter()
                .map(|s| LibraryRow {
                    id: s.id.to_string(),
                    mod_id: Some(s.id),
                    category_id: s.category_id.clone(),
                    name: s.name.clone(),
                    category: self.category_title(&s.category_id),
                    region: s.region.clone().unwrap_or_else(|| "ALL".into()),
                    version: s.version.clone().unwrap_or_else(|| "—".into()),
                    author: s.created_by.clone().unwrap_or_else(|| "Unknown".into()),
                    mod_type: "Save".into(),
                    status_tag: format!("{} files", s.download_files.len()),
                    is_favorite: self.is_favorite(s.id),
                    detail: DetailPayload::GameSave(s.clone()),
                })
                .collect(),
            page_keys::TRAINERS => self
                .cache
                .x360_trainers
                .iter()
                .map(|t| LibraryRow {
                    id: t.title_id.clone(),
                    mod_id: None,
                    category_id: t.title_id.clone(),
                    name: t
                        .description
                        .clone()
                        .filter(|d| !d.trim().is_empty())
                        .unwrap_or_else(|| format!("Title {}", t.title_id)),
                    category: t.title_id.clone(),
                    region: "Xbox 360".into(),
                    version: format!("{} trainers", t.trainers.len()),
                    author: "Aurora / XBDM".into(),
                    mod_type: "Trainer".into(),
                    status_tag: "JRPC2".into(),
                    is_favorite: false,
                    detail: DetailPayload::Trainer(t.clone()),
                })
                .collect(),
            page_keys::CUSTOM_MODS => self
                .settings
                .custom_mods
                .iter()
                .filter(|c| c.platform == self.active_platform)
                .map(|c| LibraryRow {
                    id: c.id.to_string(),
                    mod_id: Some(c.id),
                    category_id: c.category.clone().unwrap_or_else(|| "Custom".into()),
                    name: c.name.clone().unwrap_or_else(|| "Custom Mod".into()),
                    category: c.category.clone().unwrap_or_else(|| "Custom".into()),
                    region: platform_short_name(c.platform).into(),
                    version: c.version.clone().unwrap_or_else(|| "1.0".into()),
                    author: "Local".into(),
                    mod_type: c.mod_type.clone().unwrap_or_else(|| "Custom".into()),
                    status_tag: format!("{} files", c.files.len()),
                    is_favorite: self.is_favorite(c.id),
                    detail: DetailPayload::CustomMod(c.clone()),
                })
                .collect(),
            _ => Vec::new(),
        };

        let q = self.search_query.trim().to_ascii_lowercase();
        if !q.is_empty() {
            rows.retain(|r| {
                r.name.to_ascii_lowercase().contains(&q)
                    || r.category.to_ascii_lowercase().contains(&q)
                    || r.author.to_ascii_lowercase().contains(&q)
                    || r.region.to_ascii_lowercase().contains(&q)
                    || r.id.to_ascii_lowercase().contains(&q)
            });
        }
        if self.filter_region != "All" {
            let reg = self.filter_region.to_ascii_lowercase();
            rows.retain(|r| r.region.to_ascii_lowercase().contains(&reg));
        }
        if self.favorites_only {
            rows.retain(|r| r.is_favorite);
        }

        match self.sort_order {
            SortOrder::NameAsc => rows.sort_by(|a, b| {
                a.name
                    .to_ascii_lowercase()
                    .cmp(&b.name.to_ascii_lowercase())
            }),
            SortOrder::NameDesc => rows.sort_by(|a, b| {
                b.name
                    .to_ascii_lowercase()
                    .cmp(&a.name.to_ascii_lowercase())
            }),
            SortOrder::CategoryAsc => rows.sort_by(|a, b| {
                a.category
                    .to_ascii_lowercase()
                    .cmp(&b.category.to_ascii_lowercase())
            }),
            SortOrder::AuthorAsc => rows.sort_by(|a, b| {
                a.author
                    .to_ascii_lowercase()
                    .cmp(&b.author.to_ascii_lowercase())
            }),
        }

        rows
    }

    fn category_title(&self, id: &str) -> String {
        self.cache
            .category_titles
            .get(id)
            .cloned()
            .unwrap_or_else(|| id.to_string())
    }

    fn mod_to_row(&self, m: &ModItemData, kind: DetailModalKind) -> LibraryRow {
        LibraryRow {
            id: m.id.to_string(),
            mod_id: Some(m.id),
            category_id: m.category_id.clone(),
            name: m.name.clone(),
            category: self.category_title(&m.category_id),
            region: m.region.clone(),
            version: m.version.clone().unwrap_or_else(|| "—".into()),
            author: m.created_by.clone(),
            mod_type: m.mod_type.clone().unwrap_or_else(|| "Mod".into()),
            status_tag: m.firmware_type.clone(),
            is_favorite: self.is_favorite(m.id),
            detail: DetailPayload::ModItem {
                item: m.clone(),
                kind,
            },
        }
    }

    pub fn is_favorite(&self, mod_id: i64) -> bool {
        self.settings
            .favorite_mods
            .iter()
            .any(|f| f.mod_id == mod_id && f.platform == self.active_platform)
    }

    pub fn toggle_favorite(&mut self, mod_id: i64, category_id: &str) {
        if let Some(pos) = self
            .settings
            .favorite_mods
            .iter()
            .position(|f| f.mod_id == mod_id && f.platform == self.active_platform)
        {
            self.settings.favorite_mods.remove(pos);
        } else {
            self.settings.favorite_mods.push(FavoriteItem {
                category_type: SettingsCategoryType::Game,
                platform: self.active_platform,
                mod_id,
                category_id: Some(category_id.to_string()),
            });
        }
        self.persist_settings();
    }

    /// Adds a LAN-discovered console as a profile (or selects an existing matching one).
    pub fn add_discovered_console(&mut self, console: &DiscoveredConsole) -> usize {
        if let Some(idx) = self.settings.console_profiles.iter().position(|p| {
            p.platform == console.platform && p.address.as_deref() == Some(console.host.as_str())
        }) {
            self.select_profile(idx);
            return idx;
        }
        // Use max(existing ids) + 1 so deleted profiles never cause duplicate
        // stable ids (`len() + 1` collides after any deletion).
        let next_id = self
            .settings
            .console_profiles
            .iter()
            .filter_map(|p| p.id)
            .max()
            .unwrap_or(0)
            + 1;
        let pt = match console.platform {
            Platform::Ps3 => PlatformType::PlayStation3Slim,
            Platform::Ps4 => PlatformType::PlayStation4,
            Platform::Xbox360 => PlatformType::Xbox360Slim,
        };
        self.settings.console_profiles.push(ConsoleProfile {
            id: Some(next_id),
            name: Some(console.name.clone()),
            platform: console.platform,
            platform_type: pt,
            address: Some(console.host.clone()),
            port: i32::from(console.port),
            goldhen: console.goldhen,
            ..Default::default()
        });
        let idx = self.settings.console_profiles.len() - 1;
        self.select_profile(idx);
        idx
    }

    /// Lists local backup files stored under `~/.config/ModDeck/Backup Files/`.
    pub fn list_local_backup_files(&self) -> Vec<PathBuf> {
        let root = PathBuf::from(&self.settings.path_app_data).join("Backup Files");
        let mut out = Vec::new();
        collect_files_recursive(&root, &mut out);
        out.sort();
        out
    }

    /// Loads `launch.ini` over XBDM or returns a default editable template.
    pub fn load_dashlaunch_ini(
        &self,
    ) -> (String, String, Vec<(String, String)>, bool, bool, String) {
        let path = &self.settings.launch_ini_file_path;
        match self.session.try_lock() {
            // The session lock is held for up to 300 s during transfers and while a
            // stalled probe runs: never block the UI thread on it (U1).
            Err(_) => Self::offline_launch_ini("Console is busy — editing offline template."),
            Ok(mut guard) => {
                if let Some(LiveConsoleSession::Xbox360 { xbdm }) = guard.as_mut()
                    && let Ok(ini) = LaunchIni::read_from_console(xbdm, path)
                {
                    return (
                        ini.get("Paths", "Default")
                            .unwrap_or(r"Hdd1:\Aurora\Aurora.xex")
                            .to_string(),
                        ini.serialize(),
                        ini.plugins(),
                        ini.get("Settings", "noupdater")
                            .map(|v| v.eq_ignore_ascii_case("true"))
                            .unwrap_or(true),
                        ini.get("Settings", "liveblock")
                            .map(|v| v.eq_ignore_ascii_case("true"))
                            .unwrap_or(true),
                        format!("Loaded {path} from console"),
                    );
                }
                Self::offline_launch_ini(
                    "Not connected — editing offline template (connect Xbox 360 to sync)",
                )
            }
        }
    }

    /// Queries PS3/Xbox console info using the active transport for Tools dialogs.
    pub fn fetch_active_console_info(&self) -> Result<ConsoleInfo, String> {
        let mut guard = match self.session.try_lock() {
            // The session lock is held for up to 300 s during transfers and while a
            // stalled probe runs: never block the UI thread on it (U1).
            Err(_) => return Err(CONSOLE_BUSY.into()),
            Ok(guard) => guard,
        };
        match guard.as_mut() {
            Some(LiveConsoleSession::Ps3 { webman, .. }) => {
                webman.fetch_console_info().map_err(|e| format!("{e:#}"))
            }
            Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                let name = xbdm
                    .get_console_name()
                    .unwrap_or_else(|_| "Xbox 360".into());
                let mut info = ConsoleInfo {
                    platform: Some(Platform::Xbox360),
                    name,
                    firmware: "Xbox 360 RGH/JTAG (XBDM + JRPC2)".into(),
                    ..Default::default()
                };
                // Try JRPC2 queries using a temporary wrapper over the active host.
                if let Some(p) = self.active_profile()
                    && let Some(host) = p.address.as_deref()
                    && let Ok(mut jrpc) =
                        JrpcClient::connect(host, u16::try_from(p.port).unwrap_or(730))
                {
                    info.cpu_key = jrpc.get_cpu_key().ok();
                    info.title_id = jrpc.get_current_title_id().ok();
                    if let Ok(temps) = jrpc.get_temps() {
                        info.temps = temps;
                    }
                }
                Ok(info)
            }
            _ => Err("Connect to a console first.".into()),
        }
    }

    /// The default editable DashLaunch template used when the console copy cannot
    /// be read (not connected, or the session lock is busy: U1).
    fn offline_launch_ini(
        status: &str,
    ) -> (String, String, Vec<(String, String)>, bool, bool, String) {
        let sample = "[Paths]\r\nDefault = Hdd1:\\Aurora\\Aurora.xex\r\n\r\n[Plugins]\r\nplugin1 = Hdd1:\\xbdm.xex\r\nplugin2 = Hdd1:\\JRPC2.xex\r\nplugin3 = \r\nplugin4 = \r\nplugin5 = \r\n\r\n[Settings]\r\nnoupdater = true\r\nliveblock = true\r\n";
        let ini = LaunchIni::parse(sample);
        (
            r"Hdd1:\Aurora\Aurora.xex".to_string(),
            ini.serialize(),
            ini.plugins(),
            true,
            true,
            status.to_string(),
        )
    }
}

fn collect_files_recursive(dir: &std::path::Path, out: &mut Vec<PathBuf>) {
    let Ok(entries) = std::fs::read_dir(dir) else {
        return;
    };
    for entry in entries.flatten() {
        let p = entry.path();
        if p.is_dir() {
            collect_files_recursive(&p, out);
        } else if p.is_file() {
            out.push(p);
        }
    }
}

/// Live localized string lookup via embedded 6-language `.resx` catalogs
/// (`English`, `Español`, `Português (Brasil)`, `Română`, `Svenska`, `Türkçe`).
pub fn tr(key: &str, english_fallback: &str) -> String {
    let val = l10n::aliased_get(key, Some(english_fallback));
    let clean = val.trim();
    if clean.is_empty() {
        english_fallback.to_string()
    } else {
        clean.to_string()
    }
}

/// Localized page display title using `.resx` navigation keys with English fallbacks.
pub fn localized_page_title(key: &str) -> String {
    match key {
        page_keys::DASHBOARD => tr("LABEL_DASHBOARD", "Dashboard"),
        page_keys::DOWNLOADS => tr("LABEL_DOWNLOADS", "Downloads"),
        page_keys::INSTALLED_FILES => tr("LABEL_INSTALLED_FILES", "Installed Files"),
        page_keys::FILE_MANAGER => tr("LABEL_FILE_MANAGER", "File Manager"),
        page_keys::SETTINGS => tr("LABEL_SETTINGS", "Settings"),
        page_keys::GAMES => tr("LABEL_GAMES", "Games"),
        page_keys::GAME_MODS => tr("LABEL_GAME_MODS", "Game Mods"),
        page_keys::GAME_CHEATS => tr("LABEL_GAME_CHEATS", "Game Cheats"),
        page_keys::GAME_SAVES => tr("LABEL_GAME_SAVES", "Game Saves"),
        page_keys::PKG_STORE => tr("LABEL_PACKAGES", "PKG Store"),
        page_keys::HOMEBREW => tr("LABEL_HOMEBREW", "Homebrew"),
        page_keys::RESOURCES => tr("LABEL_RESOURCES", "Resources"),
        page_keys::TRAINERS => tr("LABEL_TRAINERS", "Trainers"),
        page_keys::CUSTOM_MODS => tr("LABEL_CUSTOM_MODS", "Custom Mods"),
        page_keys::ABOUT => tr("LABEL_ABOUT", "About"),
        _ => "ModDeck".to_string(),
    }
}

/// Fetches the Dashboard payload (categories, favorites, stats, ModDeck GitHub releases).
pub fn fetch_dashboard_bundle() -> DashboardBundle {
    let db = DatabaseClient::new();
    let categories = db
        .fetch_categories()
        .map(|c| c.categories)
        .unwrap_or_default();
    let favorite_games = db
        .fetch_favorite_games()
        .map(|f| f.favorites)
        .unwrap_or_default();
    let favorite_mods = db
        .fetch_favorite_mods()
        .map(|f| f.favorites)
        .unwrap_or_default();
    let stats = db.fetch_stats().ok();
    let releases = db.fetch_moddeck_releases().unwrap_or_default();
    DashboardBundle {
        categories,
        favorite_games,
        favorite_mods,
        stats,
        releases,
    }
}

pub struct DashboardBundle {
    pub categories: Vec<CategoryItem>,
    pub favorite_games: Vec<FavoriteGame>,
    pub favorite_mods: Vec<FavoriteMod>,
    pub stats: Option<StatsData>,
    pub releases: Vec<ModDeckGitHubRelease>,
}

/// Fetches a single library page's catalogue data in a background thread.
pub fn fetch_page_catalogue(page_key: &str, platform: Platform, pkg_kind: &str) -> PageFetchResult {
    let db = DatabaseClient::new();
    match (page_key, platform) {
        (page_keys::GAMES, _) => match db.fetch_categories() {
            Ok(d) => PageFetchResult::Categories(d.categories),
            Err(e) => PageFetchResult::Error(format!("{e:#}")),
        },
        (page_keys::GAME_MODS, Platform::Xbox360) => match db.fetch_game_mods_x360() {
            Ok(d) => PageFetchResult::XboxGameMods(d.library),
            Err(e) => PageFetchResult::Error(format!("{e:#}")),
        },
        (page_keys::GAME_MODS, _) => match db.fetch_game_mods_ps3() {
            Ok(d) => PageFetchResult::Ps3GameMods(d.library),
            Err(e) => PageFetchResult::Error(format!("{e:#}")),
        },
        (page_keys::HOMEBREW, Platform::Ps4) => match db.fetch_homebrew_ps4() {
            Ok(d) => PageFetchResult::Ps4Homebrew(d.library),
            Err(e) => PageFetchResult::Error(format!("{e:#}")),
        },
        (page_keys::HOMEBREW, Platform::Xbox360) => match db.fetch_homebrew_x360() {
            Ok(d) => PageFetchResult::XboxHomebrew(d.library),
            Err(e) => PageFetchResult::Error(format!("{e:#}")),
        },
        (page_keys::HOMEBREW, _) => match db.fetch_homebrew_ps3() {
            Ok(d) => PageFetchResult::Ps3Homebrew(d.library),
            Err(e) => PageFetchResult::Error(format!("{e:#}")),
        },
        (page_keys::RESOURCES, _) => match db.fetch_resources_ps3() {
            Ok(d) => PageFetchResult::Ps3Resources(d.library),
            Err(e) => PageFetchResult::Error(format!("{e:#}")),
        },
        (page_keys::PKG_STORE, _) => {
            let kind = match pkg_kind {
                "Avatars" => PackagesKind::Avatars,
                "Demos" => PackagesKind::Demos,
                "DLCs" => PackagesKind::Dlcs,
                "Themes" => PackagesKind::Themes,
                _ => PackagesKind::Games,
            };
            let key: &'static str = match kind {
                PackagesKind::Avatars => "Avatars",
                PackagesKind::Demos => "Demos",
                PackagesKind::Dlcs => "DLCs",
                PackagesKind::Themes => "Themes",
                PackagesKind::Games => "Games",
            };
            match db.fetch_packages_ps3(kind) {
                Ok(d) => PageFetchResult::Ps3Packages(key, d.packages),
                Err(e) => PageFetchResult::Error(format!("{e:#}")),
            }
        }
        (page_keys::GAME_CHEATS, _) => match db.fetch_games_data_ps3() {
            Ok(d) => PageFetchResult::Ps3Cheats(d.games),
            Err(e) => PageFetchResult::Error(format!("{e:#}")),
        },
        (page_keys::GAME_SAVES, _) => match db.fetch_game_saves() {
            Ok(d) => PageFetchResult::GameSaves(d.game_saves),
            Err(e) => PageFetchResult::Error(format!("{e:#}")),
        },
        (page_keys::TRAINERS, _) => match db.fetch_trainers_x360() {
            Ok(d) => PageFetchResult::XboxTrainers(d.library),
            Err(e) => PageFetchResult::Error(format!("{e:#}")),
        },
        _ => PageFetchResult::NoOp,
    }
}

pub enum PageFetchResult {
    Categories(Vec<CategoryItem>),
    Ps3GameMods(Vec<ModItemData>),
    Ps3Homebrew(Vec<ModItemData>),
    Ps3Resources(Vec<ModItemData>),
    Ps3Packages(&'static str, Vec<PackageItemData>),
    Ps3Cheats(Vec<GameItemDataPs3>),
    Ps4Homebrew(Vec<AppItemData>),
    XboxGameMods(Vec<ModItemData>),
    XboxHomebrew(Vec<ModItemData>),
    XboxTrainers(Vec<TrainerGameItem>),
    GameSaves(Vec<GameSaveItemData>),
    NoOp,
    Error(String),
}

pub fn default_remote_root(platform: Platform) -> &'static str {
    match platform {
        Platform::Ps3 | Platform::Ps4 => "/dev_hdd0/",
        Platform::Xbox360 => r"HDD:\",
    }
}

pub fn platform_short_name(platform: Platform) -> &'static str {
    match platform {
        Platform::Ps3 => "PS3",
        Platform::Ps4 => "PS4",
        Platform::Xbox360 => "Xbox 360",
    }
}

pub fn platform_full_name(platform: Platform) -> &'static str {
    match platform {
        Platform::Ps3 => "PlayStation 3",
        Platform::Ps4 => "PlayStation 4",
        Platform::Xbox360 => "Xbox 360",
    }
}

pub fn page_display_title(key: &str) -> &'static str {
    match key {
        page_keys::DASHBOARD => "Dashboard",
        page_keys::DOWNLOADS => "Downloads",
        page_keys::INSTALLED_FILES => "Installed Files",
        page_keys::FILE_MANAGER => "File Manager",
        page_keys::SETTINGS => "Settings",
        page_keys::GAMES => "Games",
        page_keys::GAME_MODS => "Game Mods",
        page_keys::GAME_CHEATS => "Game Cheats",
        page_keys::GAME_SAVES => "Game Saves",
        page_keys::PKG_STORE => "PKG Store",
        page_keys::HOMEBREW => "Homebrew",
        page_keys::RESOURCES => "Resources",
        page_keys::TRAINERS => "Trainers",
        page_keys::CUSTOM_MODS => "Custom Mods",
        page_keys::ABOUT => "About",
        _ => "ModDeck",
    }
}

pub fn default_ps3_profile() -> ConsoleProfile {
    ConsoleProfile {
        id: Some(1),
        name: Some("Default PS3".into()),
        platform: Platform::Ps3,
        platform_type: PlatformType::PlayStation3Slim,
        address: Some("192.168.1.50".into()),
        port: 21,
        username: Some("anonymous".into()),
        password: Some("anonymous".into()),
        passive_mode: true,
        use_default_login: true,
        is_default: true,
        goldhen: false,
        installed_mods: Vec::new(),
    }
}

pub fn default_xbox_profile() -> ConsoleProfile {
    ConsoleProfile {
        id: Some(2),
        name: Some("Default Xbox 360".into()),
        platform: Platform::Xbox360,
        platform_type: PlatformType::Xbox360Slim,
        address: Some("192.168.1.60".into()),
        port: 730,
        username: None,
        password: None,
        passive_mode: false,
        use_default_login: true,
        is_default: false,
        goldhen: false,
        installed_mods: Vec::new(),
    }
}

pub fn sample_mod_item() -> ModItemData {
    ModItemData {
        platform: Some("PS3".into()),
        id: 1001,
        category_id: "cod-mw2".into(),
        name: "ModDeck Sample Menu v2.4".into(),
        firmware_type: "CFW / HEN".into(),
        region: "BLUS30377".into(),
        created_by: "Community".into(),
        submitted_by: Some("ModDeck".into()),
        version: Some("2.4".into()),
        game_mode: Some("Multiplayer".into()),
        mod_type: Some("SPRX Menu".into()),
        description: Some(
            "Sample mod item used for offline --smoke and --form verification captures.".into(),
        ),
        download_files: vec![DownloadFiles {
            name: "SampleMenu-2.4.zip".into(),
            region: "BLUS30377".into(),
            version: Some("2.4".into()),
            last_updated: Some("2026-12-01".into()),
            url: "https://db.modco.ie/data/sample.zip".into(),
            install_paths: vec![
                "/dev_hdd0/tmp/SampleMenu.sprx".into(),
                "/dev_hdd0/game/{REGION}/USRDIR/EBOOT.BIN".into(),
            ],
        }],
    }
}

/// Formats integer numbers with thousands commas (e.g. `1,842,310`).
pub fn format_thousands(n: i64) -> String {
    let neg = n < 0;
    let digits = n.unsigned_abs().to_string();
    let mut out = String::with_capacity(digits.len() + digits.len() / 3 + 1);
    for (i, ch) in digits.chars().rev().enumerate() {
        if i > 0 && i % 3 == 0 {
            out.push(',');
        }
        out.push(ch);
    }
    let formatted: String = out.chars().rev().collect();
    if neg {
        format!("-{formatted}")
    } else {
        formatted
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use moddeck_consoles::discovery::DiscoveredConsole;

    #[test]
    fn favorites_toggle_and_filter_rows() {
        let mut st = AppState::new_smoke();
        st.active_page = page_keys::GAME_MODS.to_string();
        assert!(!st.is_favorite(1001));

        st.toggle_favorite(1001, "cod-mw2");
        assert!(st.is_favorite(1001));

        st.favorites_only = true;
        let fav_rows = st.current_library_rows();
        assert_eq!(fav_rows.len(), 1);
        assert!(fav_rows[0].is_favorite);

        st.toggle_favorite(1001, "cod-mw2");
        assert!(!st.is_favorite(1001));
        assert!(st.current_library_rows().is_empty());
    }

    #[test]
    fn add_discovered_console_deduplicates_and_sets_goldhen() {
        let mut st = AppState::new_smoke();
        let before = st.settings.console_profiles.len();
        let ps4 = DiscoveredConsole {
            name: "PS4 (192.168.1.99)".into(),
            host: "192.168.1.99".into(),
            port: 2121,
            platform: Platform::Ps4,
            service: "PS4 Remote Package Installer".into(),
            goldhen: true,
        };
        let idx1 = st.add_discovered_console(&ps4);
        let idx2 = st.add_discovered_console(&ps4);
        assert_eq!(idx1, idx2);
        assert_eq!(st.settings.console_profiles.len(), before + 1);
        assert!(st.settings.console_profiles[idx1].goldhen);
        assert_eq!(st.settings.console_profiles[idx1].port, 2121);
    }

    #[test]
    fn localized_titles_never_return_empty() {
        for &key in page_keys::ALL {
            let t = localized_page_title(key);
            assert!(!t.trim().is_empty(), "empty localized title for {key}");
        }
        assert_eq!(tr("NONEXISTENT_KEY_XYZ", "Fallback"), "Fallback");
    }
}
