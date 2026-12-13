//! PS3 and Xbox 360 Tool Dialogs backed by REAL `moddeck-consoles` transports
//! (PLAN.md §10.3 Phase 6 + §9.2 Phase 7 unlocks).

use std::path::Path;

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::{Context, FontWeight, div, prelude::*, px};
use moddeck_consoles::ps3::screenshot_upload::upload_screenshot;
use moddeck_consoles::xbox360::{
    JrpcClient, LaunchIni, StfsResignIds, XNotifyType, resign_stfs_in_place, stfs::read_stfs_file,
};
use moddeck_core::console_service::{
    BuzzerMode, ConsoleFileService, ConsolePowerAction, LedColor, LedMode,
};

use crate::dialogs::modal_frame;
use crate::pages::{badge, pill_button, vermilion_button};
use crate::shell::ModDeckShell;
use crate::state::{ActiveDialog, LiveConsoleSession};
use crate::theme::{self, FONT_MONO, type_scale};

pub fn render_tool_dialog(shell: &ModDeckShell, cx: &mut Context<ModDeckShell>) -> gpui_kit::Div {
    let Some(dialog) = shell.state.active_dialog.clone() else {
        return div();
    };
    let close_btn = pill_button("tool-close", "Close", false)
        .on_click(cx.listener(|this, _, _, cx| {
            this.state.active_dialog = None;
            cx.notify();
        }))
        .into_any_element();

    match dialog {
        ActiveDialog::Ps3ConsoleManager {
            info,
            idps_input,
            psid_input,
            notify_input,
            feedback,
        } => {
            let summary = match &info {
                Some(i) => format!(
                    "Firmware: {} · CPU: {}°C · RSX: {}°C · Fan: {}%\nIDPS: {}\nPSID: {}",
                    i.firmware,
                    i.temps
                        .cpu_c
                        .map(|v| v.to_string())
                        .unwrap_or_else(|| "—".into()),
                    i.temps
                        .gpu_c
                        .map(|v| v.to_string())
                        .unwrap_or_else(|| "—".into()),
                    i.temps
                        .fan_percent
                        .map(|v| v.to_string())
                        .unwrap_or_else(|| "—".into()),
                    i.idps.as_deref().unwrap_or("—"),
                    i.psid.as_deref().unwrap_or("—"),
                ),
                None => "Not queried yet. Click Query Console Info.".into(),
            };
            let idps_to_set = idps_input.clone();
            let psid_to_set = psid_input.clone();
            let notify_msg = notify_input.clone();

            let body = v_flex()
                .gap_3()
                .child(info_box(&summary))
                .child(
                    h_flex()
                        .flex_wrap()
                        .gap_2()
                        .child(
                            vermilion_button("ps3-query", "Query Console Info").on_click(
                                cx.listener(|this, _, _, cx| {
                                    match this.state.fetch_active_console_info() {
                                        Ok(ci) => {
                                            if let Some(ActiveDialog::Ps3ConsoleManager {
                                                info,
                                                idps_input,
                                                psid_input,
                                                feedback,
                                                ..
                                            }) = this.state.active_dialog.as_mut()
                                            {
                                                if let Some(v) = &ci.idps {
                                                    *idps_input = v.clone();
                                                }
                                                if let Some(v) = &ci.psid {
                                                    *psid_input = v.clone();
                                                }
                                                *info = Some(ci);
                                                *feedback =
                                                    "Refreshed PS3 info via webMAN/PS3MAPI.".into();
                                            }
                                        }
                                        Err(e) => {
                                            if let Some(ActiveDialog::Ps3ConsoleManager {
                                                feedback,
                                                ..
                                            }) = this.state.active_dialog.as_mut()
                                            {
                                                *feedback = e;
                                            }
                                        }
                                    }
                                    cx.notify();
                                }),
                            ),
                        )
                        .child(pill_button("ps3-beep", "Ring Buzzer (2×)", false).on_click(
                            cx.listener(|this, _, _, cx| {
                                this.run_ps3_webman_action(
                                    |wm| wm.ring_buzzer(BuzzerMode::Double),
                                    "Triggered double buzzer.",
                                    cx,
                                );
                            }),
                        ))
                        .child(pill_button("ps3-led", "Green LED Blink", false).on_click(
                            cx.listener(|this, _, _, cx| {
                                this.run_ps3_webman_action(
                                    |wm| wm.set_led(LedColor::Green, LedMode::BlinkFast),
                                    "Set green LED blink.",
                                    cx,
                                );
                            }),
                        ))
                        .child(
                            pill_button("ps3-notify", "Send XMB Notify", false).on_click(
                                cx.listener(move |this, _, _, cx| {
                                    let m = notify_msg.clone();
                                    this.run_ps3_webman_action(
                                        move |wm| wm.notify(&m),
                                        "Sent XMB notification.",
                                        cx,
                                    );
                                }),
                            ),
                        )
                        .child(
                            pill_button("ps3-set-idps", "Set IDPS (PS3MAPI)", false).on_click(
                                cx.listener(move |this, _, _, cx| {
                                    let v = idps_to_set.clone();
                                    this.run_ps3_webman_action(
                                        move |wm| wm.set_idps(&v),
                                        "Updated IDPS via PS3MAPI.",
                                        cx,
                                    );
                                }),
                            ),
                        )
                        .child(
                            pill_button("ps3-set-psid", "Set PSID (PS3MAPI)", false).on_click(
                                cx.listener(move |this, _, _, cx| {
                                    let v = psid_to_set.clone();
                                    this.run_ps3_webman_action(
                                        move |wm| wm.set_psid(&v),
                                        "Updated PSID via PS3MAPI.",
                                        cx,
                                    );
                                }),
                            ),
                        )
                        .child(pill_button("ps3-reboot", "Soft Reboot", false).on_click(
                            cx.listener(|this, _, _, cx| {
                                this.run_ps3_webman_action(
                                    |wm| wm.power(ConsolePowerAction::SoftReboot),
                                    "Sent soft reboot.",
                                    cx,
                                );
                            }),
                        ))
                        .child(pill_button("ps3-shutdown", "Shutdown", false).on_click(
                            cx.listener(|this, _, _, cx| {
                                this.run_ps3_webman_action(
                                    |wm| wm.power(ConsolePowerAction::Shutdown),
                                    "Sent shutdown.",
                                    cx,
                                );
                            }),
                        )),
                )
                .child(feedback_bar(&feedback));

            modal_frame(
                "PS3 Console Manager",
                Some("webMAN MOD + PS3MAPI (get/set IDPS, PSID, LED, buzzer, power)".into()),
                660.0,
                body.into_any_element(),
                vec![close_btn],
                cx,
            )
        }

        ActiveDialog::Ps3GameLauncher { games, feedback } => {
            let body = v_flex()
                .gap_3()
                .child(
                    h_flex()
                        .gap_2()
                        .child(
                            vermilion_button("ps3-gl-refresh", "Load webMAN Games").on_click(
                                cx.listener(|this, _, _, cx| {
                                    let res = {
                                        let guard = this.state.session.lock().unwrap();
                                        match guard.as_ref() {
                                            Some(LiveConsoleSession::Ps3 { webman, .. }) => {
                                                webman.list_games().map_err(|e| format!("{e:#}"))
                                            }
                                            _ => Err("Connect to a PS3 console first.".into()),
                                        }
                                    };
                                    if let Some(ActiveDialog::Ps3GameLauncher { games, feedback }) =
                                        this.state.active_dialog.as_mut()
                                    {
                                        match res {
                                            Ok(list) => {
                                                *feedback = format!(
                                                    "Found {} mountable game(s).",
                                                    list.len()
                                                );
                                                *games = list;
                                            }
                                            Err(e) => *feedback = e,
                                        }
                                    }
                                    cx.notify();
                                }),
                            ),
                        )
                        .child(
                            pill_button("ps3-gl-unmount", "Unmount Disc", false).on_click(
                                cx.listener(|this, _, _, cx| {
                                    this.run_ps3_webman_action(
                                        |wm| wm.unmount_game(),
                                        "Unmounted active disc.",
                                        cx,
                                    );
                                }),
                            ),
                        ),
                )
                .children(games.iter().enumerate().map(|(i, g)| {
                    let mount_path = g.path.clone();
                    h_flex()
                        .p_2p5()
                        .rounded_md()
                        .bg(theme::raised())
                        .border_1()
                        .border_color(theme::border())
                        .justify_between()
                        .items_center()
                        .child(
                            v_flex().child(g.title.clone()).child(
                                div()
                                    .font_family(FONT_MONO)
                                    .text_size(px(type_scale::MICRO))
                                    .text_color(theme::text_muted())
                                    .child(g.path.clone()),
                            ),
                        )
                        .child(
                            pill_button(("ps3-mount", i), "Mount", false).on_click(cx.listener(
                                move |this, _, _, cx| {
                                    let p = mount_path.clone();
                                    this.run_ps3_webman_action(
                                        move |wm| wm.mount_game(&p),
                                        "Mounted game via webMAN.",
                                        cx,
                                    );
                                },
                            )),
                        )
                }))
                .child(feedback_bar(&feedback));

            modal_frame(
                "PS3 Game Launcher",
                Some("webMAN MOD /games.ps3 & /mount.ps3".into()),
                640.0,
                body.into_any_element(),
                vec![close_btn],
                cx,
            )
        }

        ActiveDialog::Ps3BootPlugins { lines, feedback } => {
            let body = v_flex()
                .gap_3()
                .child(info_box(&lines.join("\n")))
                .child(feedback_bar(&feedback));
            modal_frame(
                "PS3 Boot Plugins Editor",
                Some(shell.state.settings.boot_plugins_file_path.clone().into()),
                580.0,
                body.into_any_element(),
                vec![close_btn],
                cx,
            )
        }

        ActiveDialog::Ps3BackupFiles => {
            let body = info_box(
                "Game file backups created before installs are stored under ~/.config/ModDeck/Backup Files/ and can be restored via FTP.",
            );
            modal_frame(
                "PS3 Backup Files Manager",
                Some("~/.config/ModDeck/Backup Files".into()),
                560.0,
                body.into_any_element(),
                vec![close_btn],
                cx,
            )
        }

        ActiveDialog::Ps3PackageFiles { packages, feedback } => {
            let body = v_flex()
                .gap_3()
                .child(
                    vermilion_button("ps3-pkg-refresh", "List /dev_hdd0/packages").on_click(
                        cx.listener(|this, _, _, cx| {
                            let res = {
                                let mut guard = this.state.session.lock().unwrap();
                                match guard.as_mut() {
                                    Some(LiveConsoleSession::Ps3 { ftp, .. }) => ftp
                                        .list_dir("/dev_hdd0/packages")
                                        .map_err(|e| format!("{e:#}")),
                                    _ => Err("Connect to a PS3 console first.".into()),
                                }
                            };
                            if let Some(ActiveDialog::Ps3PackageFiles { packages, feedback }) =
                                this.state.active_dialog.as_mut()
                            {
                                match res {
                                    Ok(list) => {
                                        *feedback =
                                            format!("{} package file(s) found.", list.len());
                                        *packages = list;
                                    }
                                    Err(e) => *feedback = e,
                                }
                            }
                            cx.notify();
                        }),
                    ),
                )
                .children(packages.iter().map(|p| {
                    h_flex()
                        .p_2()
                        .rounded_md()
                        .bg(theme::raised())
                        .justify_between()
                        .child(p.name.clone())
                        .child(badge(format!("{} B", p.size), theme::text_muted()))
                }))
                .child(feedback_bar(&feedback));

            modal_frame(
                "PS3 Package Files Manager",
                Some("/dev_hdd0/packages".into()),
                600.0,
                body.into_any_element(),
                vec![close_btn],
                cx,
            )
        }

        ActiveDialog::Ps3TakeScreenshot {
            endpoint,
            last_saved,
            feedback,
        } => {
            let upload_ep = endpoint.clone();
            let body = v_flex()
                .gap_3()
                .child(h_flex().gap_2().child(
                    vermilion_button("ps3-cap-shot", "Capture Screenshot").on_click(cx.listener(
                        move |this, _, _, cx| {
                            let res = {
                                let guard = this.state.session.lock().unwrap();
                                match guard.as_ref() {
                                    Some(LiveConsoleSession::Ps3 { webman, .. }) => {
                                        webman.capture_screenshot().map_err(|e| format!("{e:#}"))
                                    }
                                    _ => Err("Connect to a PS3 console first.".into()),
                                }
                            };
                            match res {
                                Ok(bytes) => {
                                    let dest = std::env::temp_dir().join("moddeck-ps3-shot.png");
                                    let _ = std::fs::write(&dest, &bytes);
                                    let mut msg = format!(
                                        "Saved {} bytes to {}",
                                        bytes.len(),
                                        dest.display()
                                    );
                                    if !upload_ep.trim().is_empty() {
                                        match upload_screenshot(
                                            &upload_ep,
                                            "ps3-shot.png",
                                            "image/png",
                                            &bytes,
                                        ) {
                                            Ok(r) => msg.push_str(&format!(
                                                " · Uploaded: {}",
                                                r.response_url_or_body
                                            )),
                                            Err(e) => {
                                                msg.push_str(&format!(" · Upload failed: {e}"))
                                            }
                                        }
                                    }
                                    if let Some(ActiveDialog::Ps3TakeScreenshot {
                                        last_saved,
                                        feedback,
                                        ..
                                    }) = this.state.active_dialog.as_mut()
                                    {
                                        *last_saved = Some(dest.display().to_string());
                                        *feedback = msg;
                                    }
                                }
                                Err(e) => {
                                    if let Some(ActiveDialog::Ps3TakeScreenshot {
                                        feedback, ..
                                    }) = this.state.active_dialog.as_mut()
                                    {
                                        *feedback = e;
                                    }
                                }
                            }
                            cx.notify();
                        },
                    )),
                ))
                .when_some(last_saved, |el, p| {
                    el.child(info_box(&format!("Saved: {p}")))
                })
                .child(feedback_bar(&feedback));

            modal_frame(
                "PS3 Take Screenshot",
                Some("webMAN /screenshot.ps3 + configurable HTTP uploader".into()),
                560.0,
                body.into_any_element(),
                vec![close_btn],
                cx,
            )
        }

        ActiveDialog::XboxConsoleManager {
            info,
            notify_input,
            feedback,
        } => {
            let summary = match &info {
                Some(i) => format!(
                    "Console: {} · {}\nCPU Key: {}\nActive Title ID: {}\nTemps: {}",
                    i.name,
                    i.firmware,
                    i.cpu_key.as_deref().unwrap_or("—"),
                    i.title_id.as_deref().unwrap_or("—"),
                    i.temps.raw_summary,
                ),
                None => "Click Query Xbox 360 Info to fetch XBDM & JRPC2 telemetry.".into(),
            };
            let nmsg = notify_input.clone();

            let body = v_flex()
                .gap_3()
                .child(info_box(&summary))
                .child(
                    h_flex()
                        .flex_wrap()
                        .gap_2()
                        .child(
                            vermilion_button("xb-query", "Query Xbox 360 Info").on_click(
                                cx.listener(|this, _, _, cx| {
                                    match this.state.fetch_active_console_info() {
                                        Ok(ci) => {
                                            if let Some(ActiveDialog::XboxConsoleManager {
                                                info,
                                                feedback,
                                                ..
                                            }) = this.state.active_dialog.as_mut()
                                            {
                                                *info = Some(ci);
                                                *feedback =
                                                    "Queried Xbox 360 via XBDM + JRPC2.".into();
                                            }
                                        }
                                        Err(e) => {
                                            if let Some(ActiveDialog::XboxConsoleManager {
                                                feedback,
                                                ..
                                            }) = this.state.active_dialog.as_mut()
                                            {
                                                *feedback = e;
                                            }
                                        }
                                    }
                                    cx.notify();
                                }),
                            ),
                        )
                        .child(pill_button("xb-notify", "Send XNotify", false).on_click(
                            cx.listener(move |this, _, _, cx| {
                                let res = if let Some(p) = this.state.active_profile()
                                    && let Some(host) = p.address.as_deref()
                                {
                                    JrpcClient::connect(host, u16::try_from(p.port).unwrap_or(731))
                                        .and_then(|mut j| j.xnotify(&nmsg, XNotifyType::XboxLogo))
                                        .map_err(|e| format!("{e:#}"))
                                } else {
                                    Err("Select an Xbox 360 profile with an IP address.".into())
                                };
                                if let Some(ActiveDialog::XboxConsoleManager { feedback, .. }) =
                                    this.state.active_dialog.as_mut()
                                {
                                    *feedback = match res {
                                        Ok(()) => "Sent XNotify toast via JRPC2.".into(),
                                        Err(e) => e,
                                    };
                                }
                                cx.notify();
                            }),
                        ))
                        .child(pill_button("xb-reboot", "Cold Reboot", false).on_click(
                            cx.listener(|this, _, _, cx| {
                                let res = {
                                    let mut guard = this.state.session.lock().unwrap();
                                    match guard.as_mut() {
                                        Some(LiveConsoleSession::Xbox360 { xbdm }) => xbdm
                                            .power(ConsolePowerAction::HardReboot)
                                            .map_err(|e| format!("{e:#}")),
                                        _ => Err("Connect to an Xbox 360 via XBDM first.".into()),
                                    }
                                };
                                if let Some(ActiveDialog::XboxConsoleManager { feedback, .. }) =
                                    this.state.active_dialog.as_mut()
                                {
                                    *feedback = match res {
                                        Ok(()) => "Sent XBDM cold reboot.".into(),
                                        Err(e) => e,
                                    };
                                }
                                cx.notify();
                            }),
                        )),
                )
                .child(feedback_bar(&feedback));

            modal_frame(
                "Xbox 360 Console Manager",
                Some("Native XBDM (TCP 731) + JRPC2".into()),
                640.0,
                body.into_any_element(),
                vec![close_btn],
                cx,
            )
        }

        ActiveDialog::XboxDashlaunch {
            ini_text,
            plugins,
            feedback,
        } => {
            let ini_to_save = ini_text.clone();
            let body = v_flex()
                .gap_3()
                .child(v_flex().gap_1().children(plugins.into_iter().map(|(k, v)| {
                    h_flex()
                        .px_3()
                        .py_1()
                        .rounded_sm()
                        .bg(theme::raised())
                        .justify_between()
                        .child(
                            div()
                                .font_family(FONT_MONO)
                                .text_size(px(type_scale::MONO))
                                .text_color(theme::accent())
                                .child(k),
                        )
                        .child(
                            div()
                                .font_family(FONT_MONO)
                                .text_size(px(type_scale::MONO))
                                .text_color(theme::text_primary())
                                .child(if v.is_empty() { "(empty)".into() } else { v }),
                        )
                })))
                .child(info_box(&ini_text))
                .child(feedback_bar(&feedback));

            let save_btn = vermilion_button("xb-dl-save", "Write launch.ini to Xbox")
                .on_click(cx.listener(move |this, _, _, cx| {
                    let path = this.state.settings.launch_ini_file_path.clone();
                    let ini = LaunchIni::parse(&ini_to_save);
                    let res = {
                        let mut guard = this.state.session.lock().unwrap();
                        match guard.as_mut() {
                            Some(LiveConsoleSession::Xbox360 { xbdm }) => ini
                                .write_to_console(xbdm, &path)
                                .map_err(|e| format!("{e:#}")),
                            _ => Err("Connect to an Xbox 360 via XBDM first.".into()),
                        }
                    };
                    if let Some(ActiveDialog::XboxDashlaunch { feedback, .. }) =
                        this.state.active_dialog.as_mut()
                    {
                        *feedback = match res {
                            Ok(()) => format!("Saved {path} over XBDM."),
                            Err(e) => e,
                        };
                    }
                    cx.notify();
                }))
                .into_any_element();

            modal_frame(
                "Xbox 360 Dashlaunch Editor",
                Some(shell.state.settings.launch_ini_file_path.clone().into()),
                640.0,
                body.into_any_element(),
                vec![save_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::XboxSaveResigner {
            file_path,
            profile_id,
            console_id,
            device_id,
            parsed,
            feedback,
        } => {
            let p_copy = file_path.clone();
            let prof_copy = profile_id.clone();
            let cons_copy = console_id.clone();
            let dev_copy = device_id.clone();

            let parsed_view = match parsed {
                Some(m) => info_box(&format!(
                    "Title: {} ({}) · Display: {}\nProfile ID: {} · Console ID: {}\nHeader SHA-1 valid: {}",
                    m.title_name,
                    m.title_id_hex(),
                    m.display_name,
                    m.profile_id_hex(),
                    m.console_id_hex(),
                    m.header_hash_valid(),
                )),
                None => info_box(&format!(
                    "Target Profile ID: {profile_id}\nSTFS Engine ready (CON header SHA-1 recalculation + profile/console/device ID resigning)."
                )),
            };

            let body = v_flex()
                .gap_3()
                .child(parsed_view)
                .child(feedback_bar(&feedback));

            let resign_btn = vermilion_button("xb-stfs-resign", "Resign CON Save")
                .on_click(cx.listener(move |this, _, _, cx| {
                    let res = (|| -> anyhow::Result<moddeck_consoles::xbox360::StfsMetadata> {
                        if p_copy.trim().is_empty() {
                            anyhow::bail!("Provide a local STFS save file path (or use `moddeck-cli xbox-resign`).");
                        }
                        let ids = StfsResignIds::from_hex(
                            &prof_copy,
                            if cons_copy.is_empty() { None } else { Some(cons_copy.as_str()) },
                            if dev_copy.is_empty() { None } else { Some(dev_copy.as_str()) },
                        )?;
                        let (mut bytes, _) = read_stfs_file(Path::new(&p_copy))?;
                        let after = resign_stfs_in_place(&mut bytes, &ids)?;
                        std::fs::write(&p_copy, &bytes)?;
                        Ok(after)
                    })();
                    if let Some(ActiveDialog::XboxSaveResigner {
                        parsed, feedback, ..
                    }) = this.state.active_dialog.as_mut()
                    {
                        match res {
                            Ok(meta) => {
                                *feedback = format!("Resigned save cleanly (hash valid: {}).", meta.header_hash_valid());
                                *parsed = Some(meta);
                            }
                            Err(e) => *feedback = format!("{e:#}"),
                        }
                    }
                    cx.notify();
                }))
                .into_any_element();

            modal_frame(
                "Xbox 360 Game Save Resigner",
                Some("Native Rust STFS (CON) Reader & SHA-1 Resigner".into()),
                620.0,
                body.into_any_element(),
                vec![resign_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::XboxGameLauncher {
            xex_path,
            directory,
            feedback,
        } => {
            let xp = xex_path.clone();
            let dir = directory.clone();
            let body = v_flex()
                .gap_3()
                .child(info_box(&format!(
                    "XEX: {xex_path}\nDirectory: {directory}"
                )))
                .child(feedback_bar(&feedback));
            let launch_btn = vermilion_button("xb-launch-xex", "Launch Title (magicboot)")
                .on_click(cx.listener(move |this, _, _, cx| {
                    let res = {
                        let mut guard = this.state.session.lock().unwrap();
                        match guard.as_mut() {
                            Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                xbdm.launch_xex(&xp, &dir).map_err(|e| format!("{e:#}"))
                            }
                            _ => Err("Connect to an Xbox 360 via XBDM first.".into()),
                        }
                    };
                    if let Some(ActiveDialog::XboxGameLauncher { feedback, .. }) =
                        this.state.active_dialog.as_mut()
                    {
                        *feedback = match res {
                            Ok(()) => "Launched .xex via XBDM magicboot.".into(),
                            Err(e) => e,
                        };
                    }
                    cx.notify();
                }))
                .into_any_element();
            modal_frame(
                "Xbox 360 Game Launcher",
                Some("XBDM magicboot".into()),
                560.0,
                body.into_any_element(),
                vec![launch_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::XboxModuleLoader {
            module_path,
            feedback,
        } => {
            let mp = module_path.clone();
            let body = v_flex()
                .gap_3()
                .child(info_box(&format!("Module Path: {module_path}")))
                .child(feedback_bar(&feedback));
            let load_btn = vermilion_button("xb-load-mod", "Load Module (JRPC2)")
                .on_click(cx.listener(move |this, _, _, cx| {
                    let res = if let Some(p) = this.state.active_profile()
                        && let Some(host) = p.address.as_deref()
                    {
                        JrpcClient::connect(host, u16::try_from(p.port).unwrap_or(731))
                            .and_then(|mut j| j.load_module(&mp))
                            .map_err(|e| format!("{e:#}"))
                    } else {
                        Err("Select an Xbox 360 profile first.".into())
                    };
                    if let Some(ActiveDialog::XboxModuleLoader { feedback, .. }) =
                        this.state.active_dialog.as_mut()
                    {
                        *feedback = match res {
                            Ok(()) => format!("Loaded module {mp} via JRPC2."),
                            Err(e) => e,
                        };
                    }
                    cx.notify();
                }))
                .into_any_element();
            modal_frame(
                "Xbox 360 Module Loader",
                Some("JRPC2 XexLoadImage".into()),
                560.0,
                body.into_any_element(),
                vec![load_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::XboxNeighborhood {
            console_name,
            feedback,
        } => {
            let cname = console_name.clone();
            let body = v_flex()
                .gap_3()
                .child(info_box(&format!(
                    "Console Neighborhood Name: {console_name}"
                )))
                .child(feedback_bar(&feedback));
            let apply_btn = vermilion_button("xb-nb-set", "Apply Console Name")
                .on_click(cx.listener(move |this, _, _, cx| {
                    let res = {
                        let mut guard = this.state.session.lock().unwrap();
                        match guard.as_mut() {
                            Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                xbdm.set_console_name(&cname).map_err(|e| format!("{e:#}"))
                            }
                            _ => Err("Connect to an Xbox 360 via XBDM first.".into()),
                        }
                    };
                    if let Some(ActiveDialog::XboxNeighborhood { feedback, .. }) =
                        this.state.active_dialog.as_mut()
                    {
                        *feedback = match res {
                            Ok(()) => format!("Updated console name to {cname}."),
                            Err(e) => e,
                        };
                    }
                    cx.notify();
                }))
                .into_any_element();
            modal_frame(
                "Xbox Neighborhood Editor",
                Some("XBDM dbgname".into()),
                540.0,
                body.into_any_element(),
                vec![apply_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::XboxTakeScreenshot {
            last_saved,
            feedback,
        } => {
            let body = v_flex()
                .gap_3()
                .when_some(last_saved, |el, p| {
                    el.child(info_box(&format!("Saved: {p}")))
                })
                .child(feedback_bar(&feedback));
            let cap_btn = vermilion_button("xb-shot-btn", "Capture XBDM Framebuffer")
                .on_click(cx.listener(|this, _, _, cx| {
                    let res = {
                        let mut guard = this.state.session.lock().unwrap();
                        match guard.as_mut() {
                            Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                xbdm.capture_screenshot().map_err(|e| format!("{e:#}"))
                            }
                            _ => Err("Connect to an Xbox 360 via XBDM first.".into()),
                        }
                    };
                    if let Some(ActiveDialog::XboxTakeScreenshot {
                        last_saved,
                        feedback,
                    }) = this.state.active_dialog.as_mut()
                    {
                        match res {
                            Ok(bytes) => {
                                let dest = std::env::temp_dir().join("moddeck-xbox-shot.bin");
                                let _ = std::fs::write(&dest, &bytes);
                                *last_saved = Some(dest.display().to_string());
                                *feedback = format!("Captured {} bytes over XBDM.", bytes.len());
                            }
                            Err(e) => *feedback = e,
                        }
                    }
                    cx.notify();
                }))
                .into_any_element();
            modal_frame(
                "Xbox 360 Screenshot",
                Some("XBDM framebuffer capture".into()),
                540.0,
                body.into_any_element(),
                vec![cap_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::XboxXuidSpoofer {
            address_hex,
            xuid_hex,
            feedback,
        } => {
            let ah = address_hex.clone();
            let xh = xuid_hex.clone();
            let body = v_flex()
                .gap_3()
                .child(info_box(&format!(
                    "Target Memory Address: 0x{address_hex}\nSpoof XUID: {xuid_hex}"
                )))
                .child(feedback_bar(&feedback));
            let spoof_btn = vermilion_button("xb-xuid-go", "Apply XUID Spoof")
                .on_click(cx.listener(move |this, _, _, cx| {
                    let res = (|| -> anyhow::Result<()> {
                        let addr = u32::from_str_radix(ah.trim_start_matches("0x"), 16)?;
                        let p = this
                            .state
                            .active_profile()
                            .ok_or_else(|| anyhow::anyhow!("No active Xbox 360 profile"))?;
                        let host = p
                            .address
                            .as_deref()
                            .ok_or_else(|| anyhow::anyhow!("Profile IP missing"))?;
                        let mut jrpc =
                            JrpcClient::connect(host, u16::try_from(p.port).unwrap_or(731))?;
                        jrpc.spoof_xuid(addr, &xh)
                    })();
                    if let Some(ActiveDialog::XboxXuidSpoofer { feedback, .. }) =
                        this.state.active_dialog.as_mut()
                    {
                        *feedback = match res {
                            Ok(()) => format!("Wrote XUID {xh} to 0x{ah}."),
                            Err(e) => format!("{e:#}"),
                        };
                    }
                    cx.notify();
                }))
                .into_any_element();
            modal_frame(
                "Xbox 360 XUID Spoofer",
                Some("JRPC2 / XBDM setmem".into()),
                560.0,
                body.into_any_element(),
                vec![spoof_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::XboxHdKey {
            key_input,
            feedback,
        } => {
            let body = v_flex()
                .gap_3()
                .child(info_box(&format!(
                    "HD Key: {}",
                    if key_input.is_empty() {
                        "(not set)"
                    } else {
                        &key_input
                    }
                )))
                .child(feedback_bar(&feedback));
            modal_frame(
                "Xbox 360 HD Key",
                Some("STFS / HDD Profile Key Validator".into()),
                520.0,
                body.into_any_element(),
                vec![close_btn],
                cx,
            )
        }

        _ => div(),
    }
}

fn info_box(text: &str) -> gpui_kit::Div {
    div()
        .w_full()
        .p_3()
        .rounded_md()
        .bg(theme::recessed())
        .border_1()
        .border_color(theme::border())
        .font_family(FONT_MONO)
        .text_size(px(type_scale::MONO))
        .text_color(theme::text_primary())
        .child(text.to_string())
}

fn feedback_bar(text: &str) -> gpui_kit::Div {
    div()
        .w_full()
        .px_3()
        .py_2()
        .rounded_sm()
        .bg(theme::raised())
        .border_1()
        .border_color(theme::border())
        .font_weight(FontWeight::MEDIUM)
        .text_size(px(type_scale::CAPTION))
        .text_color(theme::accent())
        .child(text.to_string())
}
