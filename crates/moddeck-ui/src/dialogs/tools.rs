//! PS3 and Xbox 360 Tool Dialogs with real editable GPUI inputs backed by
//! `moddeck-consoles` transports (Milestones 2 & 3).

use std::path::Path;
use std::sync::atomic::AtomicBool;

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::{Context, FontWeight, div, prelude::*, px};
use moddeck_consoles::ps3::screenshot_upload::upload_screenshot;
use moddeck_consoles::transfers::{read_remote_text, write_remote_text};
use moddeck_consoles::xbox360::{
    JrpcClient, LaunchIni, StfsResignIds, XNotifyType, list_stfs_files, resign_stfs_in_place,
    stfs::read_stfs_file,
};
use moddeck_core::console_service::{BuzzerMode, ConsoleFileService, ConsolePowerAction, LedColor};

use crate::desktop::unique_temp_path;
use crate::dialogs::modal_frame;
use crate::forms::labeled_input;
use crate::pages::{badge, pill_button, vermilion_button};
use crate::shell::ModDeckShell;
use crate::state::{ActiveDialog, CONSOLE_BUSY, LiveConsoleSession};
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
            buzzer_mode,
            led_color,
            led_mode,
            feedback,
            ..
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
                None => "Click Query Console Info to read webMAN / PS3MAPI telemetry.".into(),
            };

            let body =
                v_flex()
                    .gap_3()
                    .child(info_box(&summary))
                    .child(labeled_input("IDPS (32 HEX CHARS)", &shell.forms.f[0]))
                    .child(labeled_input("PSID (32 HEX CHARS)", &shell.forms.f[1]))
                    .child(labeled_input("XMB NOTIFICATION MESSAGE", &shell.forms.f[2]))
                    .child(
                        h_flex()
                            .gap_2()
                            .items_center()
                            .child(caption("Buzzer:"))
                            .child(
                                pill_button("bz-1", "1×", buzzer_mode == BuzzerMode::Single)
                                    .on_click(cx.listener(|this, _, _, cx| {
                                        if let Some(ActiveDialog::Ps3ConsoleManager {
                                            buzzer_mode,
                                            ..
                                        }) = this.state.active_dialog.as_mut()
                                        {
                                            *buzzer_mode = BuzzerMode::Single;
                                            cx.notify();
                                        }
                                    })),
                            )
                            .child(
                                pill_button("bz-2", "2×", buzzer_mode == BuzzerMode::Double)
                                    .on_click(cx.listener(|this, _, _, cx| {
                                        if let Some(ActiveDialog::Ps3ConsoleManager {
                                            buzzer_mode,
                                            ..
                                        }) = this.state.active_dialog.as_mut()
                                        {
                                            *buzzer_mode = BuzzerMode::Double;
                                            cx.notify();
                                        }
                                    })),
                            )
                            .child(
                                pill_button("bz-3", "3×", buzzer_mode == BuzzerMode::Triple)
                                    .on_click(cx.listener(|this, _, _, cx| {
                                        if let Some(ActiveDialog::Ps3ConsoleManager {
                                            buzzer_mode,
                                            ..
                                        }) = this.state.active_dialog.as_mut()
                                        {
                                            *buzzer_mode = BuzzerMode::Triple;
                                            cx.notify();
                                        }
                                    })),
                            )
                            .child(caption("LED:"))
                            .child(
                                pill_button("led-r", "Red", led_color == LedColor::Red).on_click(
                                    cx.listener(|this, _, _, cx| {
                                        if let Some(ActiveDialog::Ps3ConsoleManager {
                                            led_color,
                                            ..
                                        }) = this.state.active_dialog.as_mut()
                                        {
                                            *led_color = LedColor::Red;
                                            cx.notify();
                                        }
                                    }),
                                ),
                            )
                            .child(
                                pill_button("led-g", "Green", led_color == LedColor::Green)
                                    .on_click(cx.listener(|this, _, _, cx| {
                                        if let Some(ActiveDialog::Ps3ConsoleManager {
                                            led_color,
                                            ..
                                        }) = this.state.active_dialog.as_mut()
                                        {
                                            *led_color = LedColor::Green;
                                            cx.notify();
                                        }
                                    })),
                            )
                            .child(
                                pill_button("led-y", "Yellow", led_color == LedColor::Yellow)
                                    .on_click(cx.listener(|this, _, _, cx| {
                                        if let Some(ActiveDialog::Ps3ConsoleManager {
                                            led_color,
                                            ..
                                        }) = this.state.active_dialog.as_mut()
                                        {
                                            *led_color = LedColor::Yellow;
                                            cx.notify();
                                        }
                                    })),
                            ),
                    )
                    .child(
                        h_flex()
                            .flex_wrap()
                            .gap_2()
                            .child(
                                vermilion_button("ps3-query", "Query Console Info").on_click(
                                    cx.listener(|this, _, window, cx| {
                                        match this.state.fetch_active_console_info() {
                                            Ok(ci) => {
                                                if let Some(v) = &ci.idps {
                                                    this.forms.set_slot(0, v, window, cx);
                                                }
                                                if let Some(v) = &ci.psid {
                                                    this.forms.set_slot(1, v, window, cx);
                                                }
                                                if let Some(ActiveDialog::Ps3ConsoleManager {
                                                    info,
                                                    feedback,
                                                    ..
                                                }) = this.state.active_dialog.as_mut()
                                                {
                                                    *info = Some(ci);
                                                    *feedback =
                                                        "Refreshed PS3 info via webMAN/PS3MAPI."
                                                            .into();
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
                            .child(pill_button("ps3-beep", "Ring Buzzer", false).on_click(
                                cx.listener(move |this, _, _, cx| {
                                    this.run_ps3_webman_action(
                                        move |wm| wm.ring_buzzer(buzzer_mode),
                                        "Triggered PS3 buzzer.",
                                        cx,
                                    );
                                }),
                            ))
                            .child(pill_button("ps3-led", "Apply LED", false).on_click(
                                cx.listener(move |this, _, _, cx| {
                                    this.run_ps3_webman_action(
                                        move |wm| wm.set_led(led_color, led_mode),
                                        "Applied PS3 LED state.",
                                        cx,
                                    );
                                }),
                            ))
                            .child(
                                pill_button("ps3-notify", "Send XMB Notify", false).on_click(
                                    cx.listener(|this, _, _, cx| {
                                        let m = this.forms.get(2, cx);
                                        this.run_ps3_webman_action(
                                            move |wm| wm.notify(&m),
                                            "Sent XMB notification.",
                                            cx,
                                        );
                                    }),
                                ),
                            )
                            .child(pill_button("ps3-set-idps", "Set IDPS", false).on_click(
                                cx.listener(|this, _, _, cx| {
                                    let v = this.forms.get(0, cx);
                                    this.run_ps3_webman_action(
                                        move |wm| wm.set_idps(&v),
                                        "Updated IDPS via PS3MAPI.",
                                        cx,
                                    );
                                }),
                            ))
                            .child(pill_button("ps3-set-psid", "Set PSID", false).on_click(
                                cx.listener(|this, _, _, cx| {
                                    let v = this.forms.get(1, cx);
                                    this.run_ps3_webman_action(
                                        move |wm| wm.set_psid(&v),
                                        "Updated PSID via PS3MAPI.",
                                        cx,
                                    );
                                }),
                            ))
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
                680.0,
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
                                    let res = match this.state.session.try_lock() {
                                        Err(_) => Err(CONSOLE_BUSY.into()),
                                        Ok(guard) => match guard.as_ref() {
                                            Some(LiveConsoleSession::Ps3 { webman, .. }) => {
                                                webman.list_games().map_err(|e| format!("{e:#}"))
                                            }
                                            _ => Err("Connect to a PS3 console first.".into()),
                                        },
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
            let lines_to_save = lines.clone();
            let body = v_flex()
                .gap_3()
                .child(
                    h_flex()
                        .gap_2()
                        .child(
                            pill_button("bp-load", "Load from PS3 (FTP)", false).on_click(
                                cx.listener(|this, _, _, cx| {
                                    let path = this.state.settings.boot_plugins_file_path.clone();
                                    let res = match this.state.session.try_lock() {
                                        Err(_) => Err(CONSOLE_BUSY.into()),
                                        Ok(mut guard) => match guard.as_mut() {
                                            Some(LiveConsoleSession::Ps3 { ftp, .. }) => {
                                                read_remote_text(ftp, &path)
                                                    .map_err(|e| format!("{e:#}"))
                                            }
                                            _ => Err("Connect to a PS3 console first.".into()),
                                        },
                                    };
                                    if let Some(ActiveDialog::Ps3BootPlugins { lines, feedback }) =
                                        this.state.active_dialog.as_mut()
                                    {
                                        match res {
                                            Ok(text) => {
                                                *lines = text
                                                    .lines()
                                                    .map(str::trim)
                                                    .filter(|l| !l.is_empty())
                                                    .map(str::to_string)
                                                    .collect();
                                                *feedback = format!(
                                                    "Loaded {} plugin line(s) from {path}.",
                                                    lines.len()
                                                );
                                            }
                                            Err(e) => *feedback = e,
                                        }
                                    }
                                    cx.notify();
                                }),
                            ),
                        )
                        .child(vermilion_button("bp-save", "Save to PS3 (FTP)").on_click(
                            cx.listener(move |this, _, _, cx| {
                                let path = this.state.settings.boot_plugins_file_path.clone();
                                let content = format!("{}\n", lines_to_save.join("\n"));
                                let res = match this.state.session.try_lock() {
                                    Err(_) => Err(CONSOLE_BUSY.into()),
                                    Ok(mut guard) => match guard.as_mut() {
                                        Some(LiveConsoleSession::Ps3 { ftp, .. }) => {
                                            write_remote_text(ftp, &path, &content)
                                                .map_err(|e| format!("{e:#}"))
                                        }
                                        _ => Err("Connect to a PS3 console first.".into()),
                                    },
                                };
                                if let Some(ActiveDialog::Ps3BootPlugins { feedback, .. }) =
                                    this.state.active_dialog.as_mut()
                                {
                                    *feedback = match res {
                                        Ok(()) => format!("Saved {path} over FTP."),
                                        Err(e) => e,
                                    };
                                }
                                cx.notify();
                            }),
                        )),
                )
                .child(labeled_input("ADD PLUGIN SPRX PATH", &shell.forms.f[0]))
                .child(
                    h_flex().child(pill_button("bp-add", "+ Add Plugin Line", false).on_click(
                        cx.listener(|this, _, window, cx| {
                            let val = this.forms.get(0, cx).trim().to_string();
                            if !val.is_empty() {
                                if let Some(ActiveDialog::Ps3BootPlugins { lines, feedback }) =
                                    this.state.active_dialog.as_mut()
                                {
                                    lines.push(val);
                                    *feedback =
                                        "Added plugin line (click Save to PS3 to write).".into();
                                }
                                this.forms.set_slot(0, "/dev_hdd0/plugins/", window, cx);
                                cx.notify();
                            }
                        }),
                    )),
                )
                .children(lines.into_iter().enumerate().map(|(i, line)| {
                    h_flex()
                        .p_2()
                        .rounded_sm()
                        .bg(theme::raised())
                        .border_1()
                        .border_color(theme::border())
                        .justify_between()
                        .items_center()
                        .child(
                            div()
                                .font_family(FONT_MONO)
                                .text_size(px(type_scale::MONO))
                                .text_color(theme::text_primary())
                                .child(line),
                        )
                        .child(
                            pill_button(("bp-rm", i), "Remove", false).on_click(cx.listener(
                                move |this, _, _, cx| {
                                    if let Some(ActiveDialog::Ps3BootPlugins { lines, .. }) =
                                        this.state.active_dialog.as_mut()
                                        && i < lines.len()
                                    {
                                        lines.remove(i);
                                        cx.notify();
                                    }
                                },
                            )),
                        )
                }))
                .child(feedback_bar(&feedback));

            modal_frame(
                "PS3 Boot Plugins Editor",
                Some(shell.state.settings.boot_plugins_file_path.clone().into()),
                620.0,
                body.into_any_element(),
                vec![close_btn],
                cx,
            )
        }

        ActiveDialog::Ps3BackupFiles { files, feedback } => {
            let body = v_flex()
                .gap_3()
                .child(h_flex().gap_2().child(
                    pill_button("bak-refresh", "Refresh Local Backups", false).on_click(
                        cx.listener(|this, _, _, cx| {
                            let list = this.state.list_local_backup_files();
                            if let Some(ActiveDialog::Ps3BackupFiles { files, feedback }) =
                                this.state.active_dialog.as_mut()
                            {
                                *feedback = format!("Found {} local backup file(s).", list.len());
                                *files = list;
                            }
                            cx.notify();
                        }),
                    ),
                ))
                .children(files.into_iter().enumerate().map(|(i, path)| {
                    let restore_path = path.clone();
                    let del_path = path.clone();
                    let label = path
                        .file_name()
                        .and_then(|n| n.to_str())
                        .unwrap_or("backup")
                        .to_string();
                    h_flex()
                        .p_2()
                        .rounded_sm()
                        .bg(theme::raised())
                        .border_1()
                        .border_color(theme::border())
                        .justify_between()
                        .items_center()
                        .child(
                            div()
                                .font_family(FONT_MONO)
                                .text_size(px(type_scale::MONO))
                                .text_color(theme::text_primary())
                                .child(label.clone()),
                        )
                        .child(
                            h_flex()
                                .gap_1()
                                .child(
                                    vermilion_button(("bak-rest", i), "Restore to Console")
                                        .on_click(cx.listener(move |this, _, _, cx| {
                                            let remote = format!(
                                                "{}/{}",
                                                this.state.remote_cwd.trim_end_matches('/'),
                                                label
                                            );
                                            let cancel = AtomicBool::new(false);
                                            let res = match this.state.session.try_lock() {
                                                Err(_) => Err(CONSOLE_BUSY.into()),
                                                Ok(mut guard) => match guard.as_mut() {
                                                    Some(LiveConsoleSession::Ps3 {
                                                        ftp, ..
                                                    })
                                                    | Some(LiveConsoleSession::Ps4 { ftp }) => ftp
                                                        .upload_file(
                                                            &restore_path,
                                                            &remote,
                                                            &cancel,
                                                            &mut |_| {},
                                                        )
                                                        .map_err(|e| format!("{e:#}")),
                                                    Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                                        xbdm.upload_file(
                                                            &restore_path,
                                                            &remote,
                                                            &cancel,
                                                            &mut |_| {},
                                                        )
                                                        .map_err(|e| format!("{e:#}"))
                                                    }
                                                    None => {
                                                        Err("Connect to a console first.".into())
                                                    }
                                                },
                                            };
                                            if let Some(ActiveDialog::Ps3BackupFiles {
                                                feedback,
                                                ..
                                            }) = this.state.active_dialog.as_mut()
                                            {
                                                *feedback = match res {
                                                    Ok(n) => {
                                                        format!("Restored {n} bytes to {remote}.")
                                                    }
                                                    Err(e) => e,
                                                };
                                            }
                                            cx.notify();
                                        })),
                                )
                                .child(pill_button(("bak-del", i), "Delete", false).on_click(
                                    cx.listener(move |this, _, _, cx| {
                                        let removed = std::fs::remove_file(&del_path);
                                        let list = this.state.list_local_backup_files();
                                        if let Some(ActiveDialog::Ps3BackupFiles {
                                            files,
                                            feedback,
                                        }) = this.state.active_dialog.as_mut()
                                        {
                                            *files = list;
                                            // Only claim success when the file is
                                            // really gone; report the error
                                            // otherwise so the entry does not
                                            // "reappear" after refresh.
                                            *feedback = match removed {
                                                Ok(()) => "Deleted local backup file.".into(),
                                                Err(e) => format!(
                                                    "Failed to delete local backup file: {e}"
                                                ),
                                            };
                                        }
                                        cx.notify();
                                    }),
                                )),
                        )
                }))
                .child(feedback_bar(&feedback));

            modal_frame(
                "Backup Files Manager",
                Some("~/.config/ModDeck/Backup Files".into()),
                620.0,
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
                            let res = match this.state.session.try_lock() {
                                Err(_) => Err(CONSOLE_BUSY.into()),
                                Ok(mut guard) => match guard.as_mut() {
                                    Some(LiveConsoleSession::Ps3 { ftp, .. }) => ftp
                                        .list_dir("/dev_hdd0/packages")
                                        .map_err(|e| format!("{e:#}")),
                                    _ => Err("Connect to a PS3 console first.".into()),
                                },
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
                .children(packages.into_iter().enumerate().map(|(i, p)| {
                    let del_path = p.full_path.clone();
                    h_flex()
                        .p_2()
                        .rounded_md()
                        .bg(theme::raised())
                        .justify_between()
                        .items_center()
                        .child(p.name)
                        .child(
                            h_flex()
                                .gap_2()
                                .child(badge(format!("{} B", p.size), theme::text_muted()))
                                .child(pill_button(("ps3-pkg-del", i), "Delete", false).on_click(
                                    cx.listener(move |this, _, _, cx| {
                                        let res = match this.state.session.try_lock() {
                                            Err(_) => Err(CONSOLE_BUSY.into()),
                                            Ok(mut guard) => match guard.as_mut() {
                                                Some(LiveConsoleSession::Ps3 { ftp, .. }) => ftp
                                                    .delete_file(&del_path)
                                                    .and_then(|()| {
                                                        ftp.list_dir("/dev_hdd0/packages")
                                                    })
                                                    .map_err(|e| format!("{e:#}")),
                                                _ => Err("Connect to a PS3 console first.".into()),
                                            },
                                        };
                                        if let Some(ActiveDialog::Ps3PackageFiles {
                                            packages,
                                            feedback,
                                        }) = this.state.active_dialog.as_mut()
                                        {
                                            match res {
                                                Ok(list) => {
                                                    *packages = list;
                                                    *feedback = "Deleted package from PS3.".into();
                                                }
                                                Err(e) => *feedback = e,
                                            }
                                        }
                                        cx.notify();
                                    }),
                                )),
                        )
                }))
                .child(feedback_bar(&feedback));

            modal_frame(
                "PS3 Package Files Manager",
                Some("/dev_hdd0/packages".into()),
                620.0,
                body.into_any_element(),
                vec![close_btn],
                cx,
            )
        }

        ActiveDialog::Ps3TakeScreenshot {
            last_saved,
            feedback,
            ..
        } => {
            let body = v_flex()
                .gap_3()
                .child(labeled_input(
                    "OPTIONAL HTTPS UPLOAD ENDPOINT",
                    &shell.forms.f[0],
                ))
                .child(h_flex().gap_2().child(
                    vermilion_button("ps3-cap-shot", "Capture Screenshot").on_click(cx.listener(
                        |this, _, _, cx| {
                            let ep = this.forms.get(0, cx).trim().to_string();
                            this.state.screenshot_upload_endpoint = ep.clone();
                            let res = match this.state.session.try_lock() {
                                Err(_) => Err(CONSOLE_BUSY.into()),
                                Ok(guard) => match guard.as_ref() {
                                    Some(LiveConsoleSession::Ps3 { webman, .. }) => {
                                        webman.capture_screenshot().map_err(|e| format!("{e:#}"))
                                    }
                                    _ => Err("Connect to a PS3 console first.".into()),
                                },
                            };
                            match res {
                                Ok(bytes) => {
                                    // Unique temp path (pid + nanos): concurrent
                                    // instances never overwrite each other and
                                    // no one can pre-plant a symlink at a
                                    // predictable shared name.
                                    let dest = unique_temp_path("moddeck-ps3-shot", "png");
                                    let write_res = std::fs::write(&dest, &bytes);
                                    let write_ok = write_res.is_ok();
                                    let mut msg = match write_res {
                                        Ok(()) => format!(
                                            "Saved {} bytes to {}",
                                            bytes.len(),
                                            dest.display()
                                        ),
                                        Err(e) => format!(
                                            "Captured {} bytes but failed to write {}: {e}",
                                            bytes.len(),
                                            dest.display()
                                        ),
                                    };
                                    if !ep.is_empty() {
                                        match upload_screenshot(
                                            &ep,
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
                                        endpoint,
                                    }) = this.state.active_dialog.as_mut()
                                    {
                                        *endpoint = ep;
                                        // Only report a saved path when the write
                                        // actually succeeded.
                                        if write_ok {
                                            *last_saved = Some(dest.display().to_string());
                                        }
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
                580.0,
                body.into_any_element(),
                vec![close_btn],
                cx,
            )
        }

        ActiveDialog::XboxConsoleManager {
            info,
            notify_icon,
            feedback,
            ..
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

            let body = v_flex()
                .gap_3()
                .child(info_box(&summary))
                .child(labeled_input("XNOTIFY MESSAGE", &shell.forms.f[0]))
                .child(
                    h_flex()
                        .gap_2()
                        .items_center()
                        .child(caption("Icon:"))
                        .child(
                            pill_button(
                                "xn-logo",
                                "Xbox Logo",
                                notify_icon == XNotifyType::XboxLogo,
                            )
                            .on_click(cx.listener(|this, _, _, cx| {
                                if let Some(ActiveDialog::XboxConsoleManager {
                                    notify_icon, ..
                                }) = this.state.active_dialog.as_mut()
                                {
                                    *notify_icon = XNotifyType::XboxLogo;
                                    cx.notify();
                                }
                            })),
                        )
                        .child(
                            pill_button(
                                "xn-happy",
                                "Happy Face",
                                notify_icon == XNotifyType::FlashingHappyFace,
                            )
                            .on_click(cx.listener(|this, _, _, cx| {
                                if let Some(ActiveDialog::XboxConsoleManager {
                                    notify_icon, ..
                                }) = this.state.active_dialog.as_mut()
                                {
                                    *notify_icon = XNotifyType::FlashingHappyFace;
                                    cx.notify();
                                }
                            })),
                        ),
                )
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
                                let nmsg = this.forms.get(0, cx);
                                let res = if let Some(p) = this.state.active_profile()
                                    && let Some(host) = p.address.as_deref()
                                {
                                    JrpcClient::connect(host, u16::try_from(p.port).unwrap_or(730))
                                        .and_then(|mut j| j.xnotify(&nmsg, notify_icon))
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
                        .child(
                            pill_button("xb-soft", "Soft Reboot", false).on_click(cx.listener(
                                |this, _, _, cx| {
                                    this.run_xbox_power(ConsolePowerAction::SoftReboot, cx);
                                },
                            )),
                        )
                        .child(
                            pill_button("xb-hard", "Cold Reboot", false).on_click(cx.listener(
                                |this, _, _, cx| {
                                    this.run_xbox_power(ConsolePowerAction::HardReboot, cx);
                                },
                            )),
                        )
                        .child(
                            pill_button("xb-shut", "Shutdown", false).on_click(cx.listener(
                                |this, _, _, cx| {
                                    this.run_xbox_power(ConsolePowerAction::Shutdown, cx);
                                },
                            )),
                        ),
                )
                .child(feedback_bar(&feedback));

            modal_frame(
                "Xbox 360 Console Manager",
                Some("Native XBDM (TCP 730) + JRPC2".into()),
                640.0,
                body.into_any_element(),
                vec![close_btn],
                cx,
            )
        }

        ActiveDialog::XboxDashlaunch {
            ini_text,
            noupdater,
            liveblock,
            feedback,
            ..
        } => {
            let base_ini = ini_text.clone();
            let body = v_flex()
                .gap_2p5()
                .child(labeled_input("DEFAULT DASHBOARD PATH", &shell.forms.f[0]))
                .child(labeled_input("PLUGIN 1", &shell.forms.f[1]))
                .child(labeled_input("PLUGIN 2", &shell.forms.f[2]))
                .child(labeled_input("PLUGIN 3", &shell.forms.f[3]))
                .child(labeled_input("PLUGIN 4", &shell.forms.f[4]))
                .child(labeled_input("PLUGIN 5", &shell.forms.f[5]))
                .child(
                    h_flex()
                        .gap_2()
                        .child(
                            pill_button("dl-noupd", format!("noupdater: {noupdater}"), noupdater)
                                .on_click(cx.listener(|this, _, _, cx| {
                                    if let Some(ActiveDialog::XboxDashlaunch {
                                        noupdater, ..
                                    }) = this.state.active_dialog.as_mut()
                                    {
                                        *noupdater = !*noupdater;
                                        cx.notify();
                                    }
                                })),
                        )
                        .child(
                            pill_button("dl-liveblk", format!("liveblock: {liveblock}"), liveblock)
                                .on_click(cx.listener(|this, _, _, cx| {
                                    if let Some(ActiveDialog::XboxDashlaunch {
                                        liveblock, ..
                                    }) = this.state.active_dialog.as_mut()
                                    {
                                        *liveblock = !*liveblock;
                                        cx.notify();
                                    }
                                })),
                        ),
                )
                .child(feedback_bar(&feedback));

            let load_btn = pill_button("xb-dl-load", "Reload from Xbox", false)
                .on_click(cx.listener(|this, _, window, cx| {
                    let (def, ini_t, plugins, nu, lb, fb) = this.state.load_dashlaunch_ini();
                    let dlg = ActiveDialog::XboxDashlaunch {
                        default_path: def,
                        ini_text: ini_t,
                        plugins,
                        noupdater: nu,
                        liveblock: lb,
                        feedback: fb,
                    };
                    this.open_dialog(dlg, window, cx);
                }))
                .into_any_element();

            let save_btn = vermilion_button("xb-dl-save", "Write launch.ini to Xbox")
                .on_click(cx.listener(move |this, _, _, cx| {
                    let path = this.state.settings.launch_ini_file_path.clone();
                    let mut ini = LaunchIni::parse(&base_ini);
                    ini.set("Paths", "Default", this.forms.get(0, cx));
                    for i in 1..=5 {
                        ini.set("Plugins", &format!("plugin{i}"), this.forms.get(i, cx));
                    }
                    ini.set(
                        "Settings",
                        "noupdater",
                        if noupdater { "true" } else { "false" },
                    );
                    ini.set(
                        "Settings",
                        "liveblock",
                        if liveblock { "true" } else { "false" },
                    );
                    let res = match this.state.session.try_lock() {
                        Err(_) => Err(CONSOLE_BUSY.into()),
                        Ok(mut guard) => match guard.as_mut() {
                            Some(LiveConsoleSession::Xbox360 { xbdm }) => ini
                                .write_to_console(xbdm, &path)
                                .map_err(|e| format!("{e:#}")),
                            _ => Err("Connect to an Xbox 360 via XBDM first.".into()),
                        },
                    };
                    if let Some(ActiveDialog::XboxDashlaunch {
                        ini_text, feedback, ..
                    }) = this.state.active_dialog.as_mut()
                    {
                        *ini_text = ini.serialize();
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
                vec![load_btn, save_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::XboxSaveResigner {
            parsed,
            embedded_files,
            console_profiles,
            feedback,
            ..
        } => {
            let parsed_view = match parsed {
                Some(m) => info_box(&format!(
                    "Title: {} ({}) · Display: {}\nProfile ID: {} · Console ID: {}\nHeader SHA-1 valid: {} · Embedded files: {}",
                    m.title_name,
                    m.title_id_hex(),
                    m.display_name,
                    m.profile_id_hex(),
                    m.console_id_hex(),
                    m.header_hash_valid(),
                    embedded_files.len()
                )),
                None => info_box(
                    "Enter a local CON/STFS save path and click Inspect Save, or Load Profiles from Xbox.",
                ),
            };

            let body = v_flex()
                .gap_2p5()
                .child(labeled_input("LOCAL STFS SAVE FILE PATH", &shell.forms.f[0]))
                .child(labeled_input("TARGET PROFILE ID (16 HEX)", &shell.forms.f[1]))
                .child(labeled_input("OPTIONAL CONSOLE ID (10 HEX)", &shell.forms.f[2]))
                .child(labeled_input("OPTIONAL DEVICE ID (40 HEX)", &shell.forms.f[3]))
                .child(
                    h_flex()
                        .gap_2()
                        .child(pill_button("stfs-inspect", "Inspect Save & Files", false).on_click(
                            cx.listener(|this, _, window, cx| {
                                let path = this.forms.get(0, cx);
                                match read_stfs_file(Path::new(&path)) {
                                    Ok((bytes, meta)) => {
                                        let files = list_stfs_files(&bytes).unwrap_or_default();
                                        this.forms.set_slot(1, &meta.profile_id_hex(), window, cx);
                                        this.forms.set_slot(2, &meta.console_id_hex(), window, cx);
                                        this.forms.set_slot(3, &meta.device_id_hex(), window, cx);
                                        if let Some(ActiveDialog::XboxSaveResigner {
                                            parsed,
                                            embedded_files,
                                            feedback,
                                            ..
                                        }) = this.state.active_dialog.as_mut()
                                        {
                                            *feedback = format!(
                                                "Loaded {} ({} embedded file(s)).",
                                                meta.title_name,
                                                files.len()
                                            );
                                            *parsed = Some(meta);
                                            *embedded_files = files;
                                        }
                                    }
                                    Err(e) => {
                                        if let Some(ActiveDialog::XboxSaveResigner {
                                            feedback, ..
                                        }) = this.state.active_dialog.as_mut()
                                        {
                                            *feedback = format!("{e:#}");
                                        }
                                    }
                                }
                                cx.notify();
                            }),
                        ))
                        .child(
                            pill_button("stfs-load-prof", "Load Profiles from Xbox", false)
                                .on_click(cx.listener(|this, _, _, cx| {
                                    let res = match this.state.session.try_lock() {
                                        Err(_) => Err(CONSOLE_BUSY.into()),
                                        Ok(mut guard) => match guard.as_mut() {
                                            Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                                xbdm.list_profiles().map_err(|e| format!("{e:#}"))
                                            }
                                            _ => Err("Connect to an Xbox 360 via XBDM first.".into()),
                                        }
                                    };
                                    if let Some(ActiveDialog::XboxSaveResigner {
                                        console_profiles,
                                        feedback,
                                        ..
                                    }) = this.state.active_dialog.as_mut()
                                    {
                                        match res {
                                            Ok(ids) => {
                                                *feedback = format!(
                                                    "Found {} profile(s) in HDD:\\Content\\. Click one to select.",
                                                    ids.len()
                                                );
                                                *console_profiles = ids;
                                            }
                                            Err(e) => *feedback = e,
                                        }
                                    }
                                    cx.notify();
                                })),
                        ),
                )
                .when(!console_profiles.is_empty(), |el| {
                    el.child(
                        h_flex().flex_wrap().gap_1().children(
                            console_profiles.into_iter().enumerate().map(|(i, pid)| {
                                let fill = pid.clone();
                                pill_button(("xb-prof-id", i), pid, false).on_click(cx.listener(
                                    move |this, _, window, cx| {
                                        this.forms.set_slot(1, &fill, window, cx);
                                        cx.notify();
                                    },
                                ))
                            }),
                        ),
                    )
                })
                .child(parsed_view)
                .when(!embedded_files.is_empty(), |el| {
                    el.child(info_box(
                        &embedded_files
                            .iter()
                            .take(12)
                            .map(|f| format!("{} ({} B)", f.name, f.size))
                            .collect::<Vec<_>>()
                            .join("\n"),
                    ))
                })
                .child(feedback_bar(&feedback));

            let resign_btn = vermilion_button("xb-stfs-resign", "Resign & Rehash CON Save")
                .on_click(cx.listener(|this, _, _, cx| {
                    let p_copy = this.forms.get(0, cx);
                    let prof_copy = this.forms.get(1, cx);
                    let cons_copy = this.forms.get(2, cx);
                    let dev_copy = this.forms.get(3, cx);
                    let res = (|| -> anyhow::Result<moddeck_consoles::xbox360::StfsMetadata> {
                        if p_copy.trim().is_empty() {
                            anyhow::bail!("Enter a local STFS save file path first.");
                        }
                        let ids = StfsResignIds::from_hex(
                            &prof_copy,
                            if cons_copy.trim().is_empty() {
                                None
                            } else {
                                Some(cons_copy.as_str())
                            },
                            if dev_copy.trim().is_empty() {
                                None
                            } else {
                                Some(dev_copy.as_str())
                            },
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
                                *feedback = format!(
                                    "Resigned & rehashed save cleanly (hash valid: {}).",
                                    meta.header_hash_valid()
                                );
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
                Some("Native Rust STFS (CON) Reader, File Table & SHA-1 Resigner".into()),
                660.0,
                body.into_any_element(),
                vec![resign_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::XboxGameLauncher { feedback, .. } => {
            let body = v_flex()
                .gap_3()
                .child(labeled_input("TITLE .XEX PATH", &shell.forms.f[0]))
                .child(labeled_input("WORKING DIRECTORY", &shell.forms.f[1]))
                .child(feedback_bar(&feedback));
            let launch_btn = vermilion_button("xb-launch-xex", "Launch Title (magicboot)")
                .on_click(cx.listener(|this, _, _, cx| {
                    let xp = this.forms.get(0, cx);
                    let dir = this.forms.get(1, cx);
                    let res = match this.state.session.try_lock() {
                        Err(_) => Err(CONSOLE_BUSY.into()),
                        Ok(mut guard) => match guard.as_mut() {
                            Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                xbdm.launch_xex(&xp, &dir).map_err(|e| format!("{e:#}"))
                            }
                            _ => Err("Connect to an Xbox 360 via XBDM first.".into()),
                        },
                    };
                    if let Some(ActiveDialog::XboxGameLauncher { feedback, .. }) =
                        this.state.active_dialog.as_mut()
                    {
                        *feedback = match res {
                            Ok(()) => format!("Launched {xp} via XBDM magicboot."),
                            Err(e) => e,
                        };
                    }
                    cx.notify();
                }))
                .into_any_element();
            modal_frame(
                "Xbox 360 Game Launcher",
                Some("XBDM magicboot".into()),
                580.0,
                body.into_any_element(),
                vec![launch_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::XboxModuleLoader {
            loaded_modules,
            feedback,
            ..
        } => {
            let body = v_flex()
                .gap_3()
                .child(labeled_input("MODULE .XEX PATH TO LOAD", &shell.forms.f[0]))
                .child(h_flex().gap_2().child(
                    pill_button("xb-mod-list", "List Loaded Modules (XBDM)", false).on_click(
                        cx.listener(|this, _, _, cx| {
                            let res = match this.state.session.try_lock() {
                                Err(_) => Err(CONSOLE_BUSY.into()),
                                Ok(mut guard) => match guard.as_mut() {
                                    Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                        xbdm.list_modules().map_err(|e| format!("{e:#}"))
                                    }
                                    _ => Err("Connect to an Xbox 360 via XBDM first.".into()),
                                },
                            };
                            if let Some(ActiveDialog::XboxModuleLoader {
                                loaded_modules,
                                feedback,
                                ..
                            }) = this.state.active_dialog.as_mut()
                            {
                                match res {
                                    Ok(list) => {
                                        *feedback = format!("{} loaded module(s).", list.len());
                                        *loaded_modules = list;
                                    }
                                    Err(e) => *feedback = e,
                                }
                            }
                            cx.notify();
                        }),
                    ),
                ))
                .children(loaded_modules.into_iter().take(15).map(|m| {
                    h_flex()
                        .p_2()
                        .rounded_sm()
                        .bg(theme::raised())
                        .justify_between()
                        .child(m.name)
                        .child(badge(
                            format!("0x{:08X} ({} B)", m.base_address, m.size),
                            theme::text_muted(),
                        ))
                }))
                .child(feedback_bar(&feedback));
            let load_btn = vermilion_button("xb-load-mod", "Load Module (JRPC2)")
                .on_click(cx.listener(|this, _, _, cx| {
                    let mp = this.forms.get(0, cx);
                    let res = if let Some(p) = this.state.active_profile()
                        && let Some(host) = p.address.as_deref()
                    {
                        JrpcClient::connect(host, u16::try_from(p.port).unwrap_or(730))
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
                Some("XBDM modules + JRPC2 XexLoadImage".into()),
                600.0,
                body.into_any_element(),
                vec![load_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::XboxNeighborhood { feedback, .. } => {
            let body = v_flex()
                .gap_3()
                .child(labeled_input("XBOX NEIGHBORHOOD NAME", &shell.forms.f[0]))
                .child(feedback_bar(&feedback));
            let read_btn = pill_button("xb-nb-read", "Read Current", false)
                .on_click(cx.listener(|this, _, window, cx| {
                    let res = match this.state.session.try_lock() {
                        Err(_) => Err(CONSOLE_BUSY.into()),
                        Ok(mut guard) => match guard.as_mut() {
                            Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                xbdm.get_console_name().map_err(|e| format!("{e:#}"))
                            }
                            _ => Err("Connect to an Xbox 360 via XBDM first.".into()),
                        },
                    };
                    match res {
                        Ok(n) => {
                            this.forms.set_slot(0, &n, window, cx);
                            if let Some(ActiveDialog::XboxNeighborhood { feedback, .. }) =
                                this.state.active_dialog.as_mut()
                            {
                                *feedback = format!("Read current console name: {n}");
                            }
                        }
                        Err(e) => {
                            if let Some(ActiveDialog::XboxNeighborhood { feedback, .. }) =
                                this.state.active_dialog.as_mut()
                            {
                                *feedback = e;
                            }
                        }
                    }
                    cx.notify();
                }))
                .into_any_element();
            let apply_btn = vermilion_button("xb-nb-set", "Apply Console Name")
                .on_click(cx.listener(|this, _, _, cx| {
                    let cname = this.forms.get(0, cx);
                    let res = match this.state.session.try_lock() {
                        Err(_) => Err(CONSOLE_BUSY.into()),
                        Ok(mut guard) => match guard.as_mut() {
                            Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                xbdm.set_console_name(&cname).map_err(|e| format!("{e:#}"))
                            }
                            _ => Err("Connect to an Xbox 360 via XBDM first.".into()),
                        },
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
                560.0,
                body.into_any_element(),
                vec![read_btn, apply_btn, close_btn],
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
                    let res = match this.state.session.try_lock() {
                        Err(_) => Err(CONSOLE_BUSY.into()),
                        Ok(mut guard) => match guard.as_mut() {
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
                                // Unique temp path (pid + nanos); see the PS3
                                // screenshot handler.
                                let dest = unique_temp_path("moddeck-xbox-shot", "bin");
                                match std::fs::write(&dest, &bytes) {
                                    Ok(()) => {
                                        *last_saved = Some(dest.display().to_string());
                                        *feedback =
                                            format!("Captured {} bytes over XBDM.", bytes.len());
                                    }
                                    Err(e) => {
                                        *feedback = format!(
                                            "Captured {} bytes over XBDM but failed to write {}: {e}",
                                            bytes.len(),
                                            dest.display()
                                        );
                                    }
                                }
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

        ActiveDialog::XboxXuidSpoofer { feedback, .. } => {
            let body = v_flex()
                .gap_3()
                .child(labeled_input(
                    "MEMORY ADDRESS (HEX, E.G. 838BA820)",
                    &shell.forms.f[0],
                ))
                .child(labeled_input(
                    "SPOOF XUID (16 HEX CHARS)",
                    &shell.forms.f[1],
                ))
                .child(feedback_bar(&feedback));
            let read_btn = pill_button("xb-xuid-rd", "Read Current", false)
                .on_click(cx.listener(|this, _, window, cx| {
                    let ah = this.forms.get(0, cx);
                    let res = (|| -> anyhow::Result<String> {
                        let addr = u32::from_str_radix(ah.trim().trim_start_matches("0x"), 16)?;
                        let mut guard = this
                            .state
                            .session
                            .try_lock()
                            .map_err(|_| anyhow::anyhow!(CONSOLE_BUSY))?;
                        match guard.as_mut() {
                            Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                let bytes = xbdm.get_memory(addr, 8)?;
                                Ok(bytes.iter().map(|b| format!("{b:02X}")).collect())
                            }
                            _ => anyhow::bail!("Connect to an Xbox 360 via XBDM first."),
                        }
                    })();
                    match res {
                        Ok(hex) => {
                            this.forms.set_slot(1, &hex, window, cx);
                            if let Some(ActiveDialog::XboxXuidSpoofer { feedback, .. }) =
                                this.state.active_dialog.as_mut()
                            {
                                *feedback = format!("Read current XUID: {hex}");
                            }
                        }
                        Err(e) => {
                            if let Some(ActiveDialog::XboxXuidSpoofer { feedback, .. }) =
                                this.state.active_dialog.as_mut()
                            {
                                *feedback = format!("{e:#}");
                            }
                        }
                    }
                    cx.notify();
                }))
                .into_any_element();
            let spoof_btn = vermilion_button("xb-xuid-go", "Apply XUID Spoof")
                .on_click(cx.listener(|this, _, _, cx| {
                    let ah = this.forms.get(0, cx);
                    let xh = this.forms.get(1, cx);
                    let res = (|| -> anyhow::Result<()> {
                        let addr = u32::from_str_radix(ah.trim().trim_start_matches("0x"), 16)?;
                        let p = this
                            .state
                            .active_profile()
                            .ok_or_else(|| anyhow::anyhow!("No active Xbox 360 profile"))?;
                        let host = p
                            .address
                            .as_deref()
                            .ok_or_else(|| anyhow::anyhow!("Profile IP missing"))?;
                        let mut jrpc =
                            JrpcClient::connect(host, u16::try_from(p.port).unwrap_or(730))?;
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
                Some("JRPC2 / XBDM getmem & setmem".into()),
                580.0,
                body.into_any_element(),
                vec![read_btn, spoof_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::XboxHdKey { feedback, .. } => {
            let body = v_flex()
                .gap_3()
                .child(labeled_input("XBOX 360 HD KEY (32 HEX)", &shell.forms.f[0]))
                .child(feedback_bar(&feedback));
            let validate_btn = vermilion_button("xb-hdkey-val", "Validate HD Key")
                .on_click(cx.listener(|this, _, _, cx| {
                    // Trim pasted input first: a valid key with a trailing
                    // space/newline must not be rejected.
                    let raw = this.forms.get(0, cx).trim().to_string();
                    let valid = raw.len() == 32 && moddeck_core::hdkey::is_hexadecimal(Some(&raw));
                    if let Some(ActiveDialog::XboxHdKey {
                        key_input,
                        feedback,
                    }) = this.state.active_dialog.as_mut()
                    {
                        *key_input = raw;
                        *feedback = if valid {
                            "Valid 32-hex Xbox 360 HD Key.".into()
                        } else {
                            "Invalid HD Key — must be exactly 32 hexadecimal characters.".into()
                        };
                    }
                    cx.notify();
                }))
                .into_any_element();
            modal_frame(
                "Xbox 360 HD Key",
                Some("STFS / HDD Profile Key Validator".into()),
                540.0,
                body.into_any_element(),
                vec![validate_btn, close_btn],
                cx,
            )
        }

        _ => div(),
    }
}

fn caption(text: &'static str) -> gpui_kit::Div {
    div()
        .font_family(FONT_MONO)
        .text_size(px(type_scale::MICRO))
        .text_color(theme::text_muted())
        .child(text)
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
