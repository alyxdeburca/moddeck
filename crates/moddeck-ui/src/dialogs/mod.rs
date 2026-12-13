//! Modal dialog framework (`ModalFrame` parity with `DetailLayout.cs`) and
//! `--form <Name>` capture registry (PLAN.md §6.3, §10.3, §13).

pub mod details;
pub mod tools;
pub mod workflow;

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::{AnyElement, Context, FontWeight, SharedString, div, prelude::*, px};
use moddeck_consoles::xbox360::XNotifyType;
use moddeck_core::console_service::{BuzzerMode, LedColor, LedMode, TransferStage};
use moddeck_core::enums::Platform;
use moddeck_core::models::{
    AppItemData, CategoryItem, GameItemDataPs3, GameSaveItemData, PackageItemData, TrainerGameItem,
};
use moddeck_core::settings::CustomItemData;

use crate::pages::pill_button;
use crate::shell::ModDeckShell;
use crate::state::{ActiveDialog, DetailModalKind, DetailPayload, sample_mod_item};
use crate::theme::{self, FONT_MONO, layout, type_scale};

/// Shared ModDeck modal chassis: 3px Signal Vermilion top rail, 1px `#363a42`
/// outline, structured header/body/footer bars over a dimmed backdrop.
pub fn modal_frame(
    title: impl Into<SharedString>,
    subtitle: Option<SharedString>,
    width_px: f32,
    body: AnyElement,
    footer_actions: Vec<AnyElement>,
    cx: &mut Context<ModDeckShell>,
) -> gpui_kit::Div {
    let mut title_col = v_flex().gap_0p5().child(
        div()
            .text_size(px(15.0))
            .font_weight(FontWeight::BOLD)
            .text_color(theme::text_primary())
            .child(title.into()),
    );
    if let Some(sub) = subtitle {
        title_col = title_col.child(
            div()
                .font_family(FONT_MONO)
                .text_size(px(type_scale::MICRO))
                .text_color(theme::text_muted())
                .child(sub),
        );
    }

    div()
        .absolute()
        .inset_0()
        .bg(gpui_kit::rgba(0x0000_00aa))
        .flex()
        .items_center()
        .justify_center()
        .child(
            v_flex()
                .w(px(width_px))
                .max_h(px(640.0))
                .bg(theme::surface())
                .border_1()
                .border_color(theme::border_emph())
                .rounded_md()
                .overflow_hidden()
                // 3px Signal Vermilion top rail
                .child(
                    div()
                        .h(px(layout::TOP_RAIL_PX))
                        .w_full()
                        .bg(theme::accent()),
                )
                // Header
                .child(
                    h_flex()
                        .w_full()
                        .px_5()
                        .py_3()
                        .bg(theme::chrome())
                        .border_b_1()
                        .border_color(theme::border())
                        .items_center()
                        .justify_between()
                        .child(title_col)
                        .child(
                            pill_button("modal-close-x", "✕", false).on_click(cx.listener(
                                |this, _, _, cx| {
                                    this.state.active_dialog = None;
                                    cx.notify();
                                },
                            )),
                        ),
                )
                // Scrollable body
                .child(
                    v_flex()
                        .id("modal-body-scroll")
                        .flex_1()
                        .min_h_0()
                        .overflow_y_scroll()
                        .p_5()
                        .gap_3()
                        .child(body),
                )
                // Footer bar
                .child(
                    h_flex()
                        .w_full()
                        .px_5()
                        .py_3()
                        .bg(theme::chrome())
                        .border_t_1()
                        .border_color(theme::border())
                        .justify_end()
                        .gap_2()
                        .children(footer_actions),
                ),
        )
}

/// Renders whichever [`ActiveDialog`] is currently open, or nothing.
pub fn render_active_dialog(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> Option<AnyElement> {
    let dialog = shell.state.active_dialog.as_ref()?;
    let el = match dialog {
        ActiveDialog::Detail { .. } => details::render_detail_dialog(shell, cx).into_any_element(),
        ActiveDialog::GameUpdatesFinder { .. } => {
            details::render_game_updates_dialog(shell, cx).into_any_element()
        }
        ActiveDialog::GameRegionsEditor => {
            details::render_game_regions_dialog(shell, cx).into_any_element()
        }
        ActiveDialog::Ps3ConsoleManager { .. }
        | ActiveDialog::Ps3GameLauncher { .. }
        | ActiveDialog::Ps3BootPlugins { .. }
        | ActiveDialog::Ps3BackupFiles { .. }
        | ActiveDialog::Ps3PackageFiles { .. }
        | ActiveDialog::Ps3TakeScreenshot { .. }
        | ActiveDialog::XboxConsoleManager { .. }
        | ActiveDialog::XboxDashlaunch { .. }
        | ActiveDialog::XboxGameLauncher { .. }
        | ActiveDialog::XboxSaveResigner { .. }
        | ActiveDialog::XboxModuleLoader { .. }
        | ActiveDialog::XboxNeighborhood { .. }
        | ActiveDialog::XboxTakeScreenshot { .. }
        | ActiveDialog::XboxXuidSpoofer { .. }
        | ActiveDialog::XboxHdKey { .. } => tools::render_tool_dialog(shell, cx).into_any_element(),
        _ => workflow::render_workflow_dialog(shell, cx).into_any_element(),
    };
    Some(el)
}

/// All `--form <Name>` capture factory names (parity with `Program.FormFactories`).
pub const FORM_FACTORY_NAMES: &[&str] = &[
    "GameModDialog",
    "HomebrewDialog",
    "ResourceDialog",
    "PackageDialog",
    "GameSaveDialog",
    "GameCheatsDialog",
    "GamePatchesDialog",
    "TrainerDialog",
    "Ps4AppDialog",
    "CustomModDialog",
    "GameUpdatesFinder",
    "GameRegions",
    "TransferDialog",
    "SetupWizardDialog",
    "ConnectionsDialog",
    "NewProfileDialog",
    "EditLoginDialog",
    "UpdateDialog",
    "SortOptionsDialog",
    "DataViewDialog",
    "ListViewDialog",
    "BackupFileDialog",
    "ReportIssueDialog",
    "RequestModsDialog",
    "PackagesFaqDialog",
    "EasterEgg",
    "CrashReportDialog",
    "Ps3ConsoleManager",
    "Ps3GameLauncher",
    "Ps3BootPluginsEditor",
    "Ps3BackupFilesManager",
    "Ps3PackageFilesManager",
    "Ps3TakeScreenshot",
    "XboxConsoleManager",
    "XboxDashlaunchEditor",
    "XboxGameLauncher",
    "XboxGameSaveResigner",
    "XboxModuleLoader",
    "XboxNeighborhoodEditor",
    "XboxTakeScreenshot",
    "XboxXuidSpoofer",
    "XboxHDKey",
];

/// Builds a deterministic sample [`ActiveDialog`] for `--form <Name>` captures and tests.
pub fn dialog_from_form_name(name: &str) -> Option<ActiveDialog> {
    let sample = sample_mod_item();
    let detail_of = |payload: DetailPayload| ActiveDialog::Detail {
        payload,
        active_tab: 0,
        selected_file_idx: 0,
        cheats: vec![],
        processes: vec![],
        selected_pid: None,
        status_note: None,
    };

    Some(match name {
        "GameModDialog" => detail_of(DetailPayload::ModItem {
            item: sample,
            kind: DetailModalKind::GameMod,
        }),
        "HomebrewDialog" => detail_of(DetailPayload::ModItem {
            item: sample,
            kind: DetailModalKind::Homebrew,
        }),
        "ResourceDialog" => detail_of(DetailPayload::ModItem {
            item: sample,
            kind: DetailModalKind::Resource,
        }),
        "PackageDialog" => detail_of(DetailPayload::Package(PackageItemData {
            id: 1,
            category: Some("Games".into()),
            title_id: Some("NPUB30001".into()),
            region: Some("USA".into()),
            name: Some("Sample PS3 Package".into()),
            url: Some("https://example.invalid/sample.pkg".into()),
            rap: None,
            content_id: Some("UP0001-NPUB30001_00-SAMPLEPKG0000000".into()),
            modified_date: Some("2026-12-01".into()),
            download_rap: None,
            size: Some("412 MB".into()),
            sha256: None,
        })),
        "GameSaveDialog" => detail_of(DetailPayload::GameSave(GameSaveItemData {
            platform: Some("PS3".into()),
            id: 42,
            category_id: "cod-mw2".into(),
            name: "100% Campaign Save".into(),
            region: Some("BLUS30377".into()),
            last_updated: Some("2026-11-15".into()),
            created_by: Some("Community".into()),
            submitted_by: None,
            version: Some("1.0".into()),
            game_mode: Some("Campaign".into()),
            description: Some("All campaign missions unlocked.".into()),
            download_files: sample.download_files,
        })),
        "GameCheatsDialog" | "GamePatchesDialog" => detail_of(DetailPayload::Ps3Cheat(
            GameItemDataPs3 {
                game: "Call of Duty: Modern Warfare 2".into(),
                region: "BLUS30377".into(),
                version: "01.14".into(),
                file: "BLUS30377.json".into(),
            },
        )),
        "TrainerDialog" => detail_of(DetailPayload::Trainer(TrainerGameItem {
            title_id: "41560817".into(),
            description: Some("Modern Warfare 2 Aurora/XBDM Trainer".into()),
            trainers: vec![],
        })),
        "Ps4AppDialog" => detail_of(DetailPayload::Ps4App(AppItemData {
            platform: Some("PS4".into()),
            id: 99,
            category_id: "homebrew".into(),
            name: "Homebrew Store".into(),
            created_by: "Community".into(),
            title_id: Some("NPXS39041".into()),
            version: Some("2.0".into()),
            description: Some("PS4 Homebrew Store package.".into()),
            ..Default::default()
        })),
        "CustomModDialog" => detail_of(DetailPayload::CustomMod(CustomItemData {
            id: 1,
            platform: Platform::Ps3,
            name: Some("My Custom SPRX".into()),
            category: Some("Custom".into()),
            version: Some("1.0".into()),
            description: Some("User-added custom mod entry.".into()),
            ..Default::default()
        })),
        "GameUpdatesFinder" => ActiveDialog::GameUpdatesFinder {
            title_id: "BLUS30377".into(),
            results: vec![(
                "01.14".into(),
                "15.4 MB".into(),
                "https://example.invalid/BLUS30377-01.14.pkg".into(),
            )],
            feedback: "Enter a PS3 Title ID (e.g. BLUS30377) and click Query Sony CDN.".into(),
        },
        "GameRegions" => ActiveDialog::GameRegionsEditor,
        "TransferDialog" => ActiveDialog::Transfer {
            title: "Sample Mod Transfer".into(),
            stage: TransferStage::Installing,
            message: "Uploading /dev_hdd0/tmp/SampleMenu.sprx (1/2)...".into(),
            files_done: 1,
            files_total: 2,
            bytes_done: 512_000,
            bytes_total: Some(1_024_000),
            log_lines: vec![
                "Verified zip archive (no traversal)".into(),
                "Backed up original EBOOT.BIN".into(),
                "Uploading SampleMenu.sprx...".into(),
            ],
        },
        "SetupWizardDialog" => ActiveDialog::SetupWizard {
            step: 0,
            scanning: false,
            discovered: vec![],
            scan_status: "Click Scan LAN to detect PS3, PS4, or Xbox 360 consoles automatically."
                .into(),
        },
        "ConnectionsDialog" => ActiveDialog::Connections {
            scanning: false,
            discovered: vec![],
            scan_status: String::new(),
        },
        "NewProfileDialog" => ActiveDialog::NewProfile {
            edit_idx: None,
            name: "Living Room PS3".into(),
            host: "192.168.1.50".into(),
            port: "21".into(),
            username: "anonymous".into(),
            password: String::new(),
            use_default_login: true,
            goldhen: false,
            platform: Platform::Ps3,
        },
        "EditLoginDialog" => ActiveDialog::EditLogin {
            username: "anonymous".into(),
            password: String::new(),
            use_default: true,
        },
        "UpdateDialog" => ActiveDialog::Update {
            checking: false,
            release: None,
            staged_script: None,
            status: format!("Running ModDeck v{}", env!("CARGO_PKG_VERSION")),
        },
        "SortOptionsDialog" => ActiveDialog::SortOptions,
        "DataViewDialog" => ActiveDialog::DataView {
            title: "Console Properties".into(),
            entries: vec![
                ("Application".into(), "ModDeck (Rust + GPUI)".into()),
                ("Version".into(), env!("CARGO_PKG_VERSION").into()),
            ],
        },
        "ListViewDialog" => ActiveDialog::ListView {
            title: "Select Item".into(),
            items: vec!["BLUS30377".into(), "BLES00683".into()],
        },
        "BackupFileDialog" => ActiveDialog::BackupFile,
        "ReportIssueDialog" => ActiveDialog::ReportIssue,
        "RequestModsDialog" => ActiveDialog::RequestMods,
        "PackagesFaqDialog" => ActiveDialog::PackagesFaq,
        "EasterEgg" => ActiveDialog::EasterEgg,
        "CrashReportDialog" => ActiveDialog::CrashReport {
            log_excerpt: "No recent crashes recorded.".into(),
        },
        "Ps3ConsoleManager" => ActiveDialog::Ps3ConsoleManager {
            info: None,
            idps_input: String::new(),
            psid_input: String::new(),
            notify_input: "Hello from ModDeck!".into(),
            buzzer_mode: BuzzerMode::Double,
            led_color: LedColor::Green,
            led_mode: LedMode::BlinkFast,
            feedback: "Connect to a PS3 running webMAN MOD to query or control it.".into(),
        },
        "Ps3GameLauncher" => ActiveDialog::Ps3GameLauncher {
            games: vec![],
            feedback: "Click Load webMAN Games to query /games.ps3.".into(),
        },
        "Ps3BootPluginsEditor" => ActiveDialog::Ps3BootPlugins {
            lines: vec!["/dev_hdd0/plugins/webftp_server.sprx".into()],
            feedback: "Load, edit, and save /dev_hdd0/boot_plugins.txt over FTP.".into(),
        },
        "Ps3BackupFilesManager" => ActiveDialog::Ps3BackupFiles {
            files: vec![],
            feedback: "Local backups stored under ~/.config/ModDeck/Backup Files/.".into(),
        },
        "Ps3PackageFilesManager" => ActiveDialog::Ps3PackageFiles {
            packages: vec![],
            feedback: "Lists /dev_hdd0/packages on the connected PS3.".into(),
        },
        "Ps3TakeScreenshot" => ActiveDialog::Ps3TakeScreenshot {
            endpoint: String::new(),
            last_saved: None,
            feedback: "Capture via webMAN /screenshot.ps3 and optionally upload to HTTPS endpoint."
                .into(),
        },
        "XboxConsoleManager" => ActiveDialog::XboxConsoleManager {
            info: None,
            notify_input: "Hello from ModDeck!".into(),
            notify_icon: XNotifyType::XboxLogo,
            feedback: "Connect to an RGH/JTAG Xbox 360 running XBDM + JRPC2.".into(),
        },
        "XboxDashlaunchEditor" => ActiveDialog::XboxDashlaunch {
            default_path: r"Hdd1:\Aurora\Aurora.xex".into(),
            ini_text: "[Plugins]\r\nplugin1 = Hdd1:\\xbdm.xex\r\nplugin2 = Hdd1:\\JRPC2.xex\r\n"
                .into(),
            plugins: vec![
                ("plugin1".into(), r"Hdd1:\xbdm.xex".into()),
                ("plugin2".into(), r"Hdd1:\JRPC2.xex".into()),
                ("plugin3".into(), String::new()),
                ("plugin4".into(), String::new()),
                ("plugin5".into(), String::new()),
            ],
            noupdater: true,
            liveblock: true,
            feedback: "Edit plugins/paths and sync launch.ini directly over XBDM.".into(),
        },
        "XboxGameLauncher" => ActiveDialog::XboxGameLauncher {
            xex_path: r"Hdd1:\Games\MW2\default_mp.xex".into(),
            directory: r"Hdd1:\Games\MW2".into(),
            feedback: "Launch any .xex title via XBDM magicboot.".into(),
        },
        "XboxGameSaveResigner" => ActiveDialog::XboxSaveResigner {
            file_path: String::new(),
            profile_id: "E0000123456789AB".into(),
            console_id: String::new(),
            device_id: String::new(),
            parsed: None,
            embedded_files: vec![],
            console_profiles: vec![],
            feedback: "Native Rust STFS (CON) parser & resigner — inspect files, pull profiles from Xbox, or resign."
                .into(),
        },
        "XboxModuleLoader" => ActiveDialog::XboxModuleLoader {
            module_path: r"Hdd1:\ModMenu.xex".into(),
            loaded_modules: vec![],
            feedback: "List loaded modules via XBDM or load a .xex module via JRPC2.".into(),
        },
        "XboxNeighborhoodEditor" => ActiveDialog::XboxNeighborhood {
            console_name: "ModDeck-360".into(),
            feedback: "Read or update the Xbox 360 Neighborhood console name via XBDM dbgname."
                .into(),
        },
        "XboxTakeScreenshot" => ActiveDialog::XboxTakeScreenshot {
            last_saved: None,
            feedback: "Capture raw framebuffer screenshot over XBDM.".into(),
        },
        "XboxXuidSpoofer" => ActiveDialog::XboxXuidSpoofer {
            address_hex: "838BA820".into(),
            xuid_hex: "0009000012345678".into(),
            feedback: "Read or write a 16-hex XUID directly in Xbox 360 memory via JRPC2/XBDM."
                .into(),
        },
        "XboxHDKey" => ActiveDialog::XboxHdKey {
            key_input: String::new(),
            feedback: "Validate and store Xbox 360 HD key / profile metadata.".into(),
        },
        _ => {
            let _ = CategoryItem {
                id: String::new(),
                title: String::new(),
                kind: String::new(),
                regions: vec![],
            };
            return None;
        }
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn all_form_factories_resolve() {
        for &name in FORM_FACTORY_NAMES {
            assert!(
                dialog_from_form_name(name).is_some(),
                "form factory {name} returned None"
            );
        }
    }
}
