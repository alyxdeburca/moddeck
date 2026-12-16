//! Downloads, Installed Files, and Console File Manager pages (PLAN.md §10.3 / Phase 5 + Milestone 3).
//!
//! File Manager provides full live CRUD (navigate, address bar, upload, download,
//! mkdir, rename, delete) backed by [`ConsoleFileService`] across PS3 FTP, PS4 FTP,
//! and native Xbox 360 XBDM.

use std::path::{Path, PathBuf};
use std::sync::atomic::AtomicBool;

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::component::input::Input;
use gpui_kit::{Context, FontWeight, div, prelude::*, px};
use moddeck_consoles::transfers::execute_uninstall;
use moddeck_core::console_service::ConsoleFileService;
use moddeck_core::enums::Platform;
use moddeck_core::window_policy::page_keys;

use crate::desktop::open_local_folder;
use crate::pages::{badge, page_header, pill_button, vermilion_button};
use crate::shell::ModDeckShell;
use crate::state::{
    ActiveDialog, CONSOLE_BUSY, LiveConsoleSession, localized_page_title, platform_short_name,
};
use crate::theme::{self, FONT_MONO, layout, type_scale};

pub fn render_downloads_page(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> impl IntoElement {
    let items = shell.state.settings.downloaded_mods.clone();
    let count = items.len();
    let downloads_dir = shell.state.settings.path_downloads.clone();

    let actions = vec![
        pill_button("dl-open-folder", "Open Downloads Folder", false)
            .on_click(cx.listener(move |_, _, _, _| {
                open_local_folder(Path::new(&downloads_dir));
            }))
            .into_any_element(),
        pill_button("dl-prune", "Prune Missing", false)
            .on_click(cx.listener(|this, _, _, cx| {
                let before = this.state.settings.downloaded_mods.len();
                this.state.settings.downloaded_mods.retain(|m| {
                    m.file_path
                        .as_deref()
                        .is_some_and(|p| Path::new(p).exists())
                });
                let removed = before - this.state.settings.downloaded_mods.len();
                this.state.persist_settings();
                this.state.status_banner = format!("Pruned {removed} missing download record(s).");
                cx.notify();
            }))
            .into_any_element(),
        pill_button("dl-delete-all", "Clear All", false)
            .on_click(cx.listener(|this, _, _, cx| {
                this.state.settings.downloaded_mods.clear();
                this.state.persist_settings();
                this.state.status_banner = "Cleared downloads history.".into();
                cx.notify();
            }))
            .into_any_element(),
    ];

    let body =
        if items.is_empty() {
            v_flex()
                .flex_1()
                .items_center()
                .justify_center()
                .child(
                    div()
                        .text_size(px(type_scale::BODY))
                        .text_color(theme::text_muted())
                        .child("No local downloads yet. Download any mod from the Library."),
                )
                .into_any_element()
        } else {
            v_flex()
                .id("downloads-scroll")
                .flex_1()
                .min_h_0()
                .overflow_y_scroll()
                .children(items.into_iter().enumerate().map(|(i, item)| {
                    let path_str = item.file_path.clone().unwrap_or_default();
                    let exists = !path_str.is_empty() && Path::new(&path_str).exists();
                    let status_badge = if exists {
                        badge("On Disk", theme::status_ok())
                    } else {
                        badge("Missing", theme::status_warn())
                    };
                    let title = item.download_file.name.clone();
                    let install_paths = item.download_file.install_paths.clone();
                    let source = if exists {
                        path_str.clone()
                    } else {
                        item.url.clone().unwrap_or_default()
                    };
                    let fname = Path::new(&path_str)
                        .file_name()
                        .and_then(|s| s.to_str())
                        .unwrap_or(&title)
                        .to_string();

                    h_flex()
                        .id(("dl-row", i))
                        .h(px(layout::TABLE_ROW_PX))
                        .w_full()
                        .px_5()
                        .gap_3()
                        .border_b_1()
                        .border_color(theme::border())
                        .items_center()
                        .child(
                            div()
                                .flex_1()
                                .min_w_0()
                                .text_size(px(type_scale::BODY))
                                .text_color(theme::text_primary())
                                .overflow_hidden()
                                .whitespace_nowrap()
                                .child(item.download_file.name),
                        )
                        .child(
                            div()
                                .w(px(90.0))
                                .font_family(FONT_MONO)
                                .text_size(px(type_scale::MONO))
                                .text_color(theme::text_muted())
                                .child(platform_short_name(item.platform)),
                        )
                        .child(status_badge)
                        .when(!source.is_empty(), |el| {
                            el.child(vermilion_button(("dl-inst", i), "Install").on_click(
                                cx.listener(move |this, _, _, cx| {
                                    this.start_console_transfer(
                                        title.clone(),
                                        fname.clone(),
                                        source.clone(),
                                        install_paths.clone(),
                                        cx,
                                    );
                                }),
                            ))
                        })
                        .child(
                            pill_button(("dl-rm", i), "Remove", false).on_click(cx.listener(
                                move |this, _, _, cx| {
                                    if i < this.state.settings.downloaded_mods.len() {
                                        this.state.settings.downloaded_mods.remove(i);
                                        this.state.persist_settings();
                                        cx.notify();
                                    }
                                },
                            )),
                        )
                        .into_any_element()
                }))
                .into_any_element()
        };

    v_flex()
        .size_full()
        .bg(theme::ground())
        .child(page_header(
            localized_page_title(page_keys::DOWNLOADS),
            format!("{count} recorded"),
            actions,
        ))
        .child(body)
}

pub fn render_installed_files_page(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> impl IntoElement {
    let installed = shell
        .state
        .active_profile()
        .map(|p| p.installed_mods.clone())
        .unwrap_or_default();
    let count = installed.len();

    let body = if installed.is_empty() {
        v_flex()
            .flex_1()
            .items_center()
            .justify_center()
            .child(
                div()
                    .text_size(px(type_scale::BODY))
                    .text_color(theme::text_muted())
                    .child("No mods recorded as installed on the active console profile."),
            )
            .into_any_element()
    } else {
        v_flex()
                .id("installed-scroll")
                .flex_1()
                .min_h_0()
                .overflow_y_scroll()
                .children(installed.into_iter().enumerate().map(|(i, m)| {
                    let name = m
                        .name
                        .clone()
                        .unwrap_or_else(|| format!("Mod #{}", m.mod_id));
                    let date = m.date_installed.clone().unwrap_or_else(|| "—".into());
                    let paths = m.download_files.install_paths.clone();
                    h_flex()
                        .id(("inst-row", i))
                        .h(px(layout::TABLE_ROW_PX))
                        .w_full()
                        .px_5()
                        .gap_3()
                        .border_b_1()
                        .border_color(theme::border())
                        .items_center()
                        .child(
                            div()
                                .flex_1()
                                .min_w_0()
                                .text_size(px(type_scale::BODY))
                                .text_color(theme::text_primary())
                                .overflow_hidden()
                                .whitespace_nowrap()
                                .child(name),
                        )
                        .child(
                            div()
                                .w(px(110.0))
                                .font_family(FONT_MONO)
                                .text_size(px(type_scale::MONO))
                                .text_color(theme::text_muted())
                                .child(format!("{} files", m.total_files)),
                        )
                        .child(
                            div()
                                .w(px(130.0))
                                .font_family(FONT_MONO)
                                .text_size(px(type_scale::MONO))
                                .text_color(theme::text_muted())
                                .child(date),
                        )
                        .child(pill_button(("inst-rm", i), "Uninstall", false).on_click(
                            cx.listener(move |this, _, _, cx| {
                                // The console delete runs on the background executor
                                // under `try_lock` (U1): a transfer holding the session
                                // lock surfaces the busy banner instead of freezing
                                // input.
                                let attempted =
                                    !paths.is_empty() && this.state.connection.is_connected();
                                let session_arc = this.state.session.clone();
                                let paths_bg = paths.clone();
                                cx.spawn(async move |this, cx| {
                                    let outcome: Result<usize, String> = cx
                                        .background_spawn(async move {
                                            if !attempted {
                                                return Ok(0);
                                            }
                                            let Ok(mut guard) = session_arc.try_lock() else {
                                                return Err(CONSOLE_BUSY.to_string());
                                            };
                                            let cancel = AtomicBool::new(false);
                                            match guard.as_mut() {
                                                Some(LiveConsoleSession::Ps3 { ftp, .. })
                                                | Some(LiveConsoleSession::Ps4 { ftp }) => {
                                                    execute_uninstall(
                                                        &paths_bg,
                                                        ftp,
                                                        &cancel,
                                                        &mut |_| {},
                                                    )
                                                    .map_err(|e| format!("{e:#}"))
                                                }
                                                Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                                    execute_uninstall(
                                                        &paths_bg,
                                                        xbdm,
                                                        &cancel,
                                                        &mut |_| {},
                                                    )
                                                    .map_err(|e| format!("{e:#}"))
                                                }
                                                None => Ok(0),
                                            }
                                        })
                                        .await;
                                    let (removed_remote, remote_err) = match outcome {
                                        Ok(removed) => (removed, None),
                                        Err(e) => (0usize, Some(e)),
                                    };
                                    let _ = this.update(cx, |shell, cx| {
                                        // Only drop the local record when the console
                                        // delete succeeded (or there was nothing to
                                        // delete): on failure the files remain on the
                                        // console and the record must survive so the
                                        // user can retry.
                                        let console_delete_failed = remote_err.is_some();
                                        if !console_delete_failed
                                            && let Some(idx) = shell.state.active_profile_idx
                                                && let Some(profile) = shell
                                                    .state
                                                    .settings
                                                    .console_profiles
                                                    .get_mut(idx)
                                                && i < profile.installed_mods.len()
                                        {
                                            profile.installed_mods.remove(i);
                                            shell.state.persist_settings();
                                        }
                                        shell.state.status_banner = if let Some(err) = remote_err {
                                            format!(
                                                "Record kept for retry; console delete failed: {err}"
                                            )
                                        } else if removed_remote > 0 {
                                            format!(
                                                "Uninstalled {removed_remote} file(s) from console and removed record."
                                            )
                                        } else if attempted {
                                            "Removed installed mod record.".into()
                                        } else {
                                            "Removed installed mod record. (Console not connected — remote files were not deleted.)".into()
                                        };
                                        cx.notify();
                                    });
                                })
                                .detach();
                            }),
                        ))
                        .into_any_element()
                }))
                .into_any_element()
    };

    v_flex()
        .size_full()
        .bg(theme::ground())
        .child(page_header(
            localized_page_title(page_keys::INSTALLED_FILES),
            format!("{count} installed"),
            vec![],
        ))
        .child(body)
}

pub fn render_file_manager_page(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> impl IntoElement {
    let cwd = shell.state.remote_cwd.clone();
    let connected = shell.state.connection.is_connected();
    let entries = shell.state.remote_entries.clone();
    let status = shell.state.remote_status.clone();
    let plat = shell.state.active_platform;
    let selected = shell.state.selected_row_idx;

    let mut actions = vec![
        pill_button("fm-up", "↑ Parent", false)
            .on_click(cx.listener(move |this, _, window, cx| {
                this.state.remote_cwd = parent_console_path(&this.state.remote_cwd, plat);
                let next = this.state.remote_cwd.clone();
                this.forms.set_fm_path(&next, window, cx);
                this.state.selected_row_idx = None;
                this.refresh_remote_dir_async(cx);
                cx.notify();
            }))
            .into_any_element(),
        pill_button("fm-refresh", "Refresh", false)
            .on_click(cx.listener(|this, _, _, cx| {
                this.refresh_remote_dir_async(cx);
                cx.notify();
            }))
            .into_any_element(),
    ];

    if !connected {
        actions.push(
            vermilion_button("fm-connect", "Connect Console")
                .on_click(cx.listener(|this, _, window, cx| {
                    this.open_dialog(
                        ActiveDialog::Connections {
                            scanning: false,
                            discovered: vec![],
                            scan_status: "Select a saved profile or scan your LAN.".into(),
                        },
                        window,
                        cx,
                    );
                }))
                .into_any_element(),
        );
    }

    let toolbar =
        if connected {
            Some(
                v_flex()
                    .w_full()
                    .bg(theme::chrome())
                    .border_b_1()
                    .border_color(theme::border())
                    .px_5()
                    .py_2()
                    .gap_2()
                    // Row 1: Path address bar
                    .child(
                        h_flex()
                            .w_full()
                            .gap_2()
                            .items_center()
                            .child(
                                div()
                                    .font_family(FONT_MONO)
                                    .text_size(px(type_scale::MICRO))
                                    .text_color(theme::text_muted())
                                    .child("PATH"),
                            )
                            .child(div().flex_1().child(Input::new(&shell.forms.fm_path)))
                            .child(pill_button("fm-go", "Go", false).on_click(cx.listener(
                                |this, _, _, cx| {
                                    let p = this.forms.fm_path_value(cx).trim().to_string();
                                    if !p.is_empty() {
                                        this.state.remote_cwd = p;
                                        this.state.selected_row_idx = None;
                                        this.refresh_remote_dir_async(cx);
                                        cx.notify();
                                    }
                                },
                            ))),
                    )
                    // Row 2: Upload / Mkdir / Rename bar
                    .child(
                        h_flex()
                            .w_full()
                            .gap_2()
                            .items_center()
                            .child(
                                div()
                                    .font_family(FONT_MONO)
                                    .text_size(px(type_scale::MICRO))
                                    .text_color(theme::text_muted())
                                    .child("ACTION"),
                            )
                            .child(div().flex_1().child(Input::new(&shell.forms.fm_arg)))
                            .child(vermilion_button("fm-upload", "Upload File").on_click(
                                cx.listener(move |this, _, window, cx| {
                                    let local = this.forms.fm_arg_value(cx).trim().to_string();
                                    if local.is_empty() || !Path::new(&local).is_file() {
                                        this.state.remote_status =
                                            "Enter a valid local file path to upload.".into();
                                        cx.notify();
                                        return;
                                    }
                                    let fname = Path::new(&local)
                                        .file_name()
                                        .and_then(|s| s.to_str())
                                        .unwrap_or("upload.bin");
                                    let remote =
                                        join_console_path(&this.state.remote_cwd, fname, plat);
                                    // The upload runs on the background executor under
                                    // `try_lock` (U1): a transfer holding the session lock
                                    // surfaces the busy status instead of freezing input.
                                    let session_arc = this.state.session.clone();
                                    let cwd = this.state.remote_cwd.clone();
                                    let fm_arg = this.forms.fm_arg.clone();
                                    let win = window.window_handle();
                                    let local_bg = local.clone();
                                    let remote_bg = remote.clone();
                                    cx.spawn(async move |this, cx| {
                                        let res = cx
                                            .background_spawn(async move {
                                                let Ok(mut guard) = session_arc.try_lock() else {
                                                    return Err(anyhow::anyhow!(CONSOLE_BUSY));
                                                };
                                                let cancel = AtomicBool::new(false);
                                                match guard.as_mut() {
                                                    Some(LiveConsoleSession::Ps3 {
                                                        ftp, ..
                                                    })
                                                    | Some(LiveConsoleSession::Ps4 { ftp }) => ftp
                                                        .upload_file(
                                                            Path::new(&local_bg),
                                                            &remote_bg,
                                                            &cancel,
                                                            &mut |_| {},
                                                        ),
                                                    Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                                        xbdm.upload_file(
                                                            Path::new(&local_bg),
                                                            &remote_bg,
                                                            &cancel,
                                                            &mut |_| {},
                                                        )
                                                    }
                                                    None => Err(anyhow::anyhow!("not connected")),
                                                }
                                            })
                                            .await;
                                        let ok = res.is_ok();
                                        let _ = this.update(cx, |shell, cx| {
                                            match res {
                                                Ok(bytes) => {
                                                    // A stale upload (the user navigated to
                                                    // another directory while it ran) must
                                                    // not overwrite the newer status.
                                                    if shell.state.remote_cwd == cwd {
                                                        shell.state.remote_status = format!(
                                                            "Uploaded {bytes} B → {remote}"
                                                        );
                                                        shell.refresh_remote_dir_async(cx);
                                                    }
                                                }
                                                Err(e) => {
                                                    shell.state.remote_status =
                                                        format!("Upload failed: {e:#}")
                                                }
                                            }
                                            cx.notify();
                                        });
                                        if ok {
                                            let _ = win.update(cx, |_, window, cx| {
                                                fm_arg.update(cx, |inp, cx| {
                                                    inp.set_value("", window, cx);
                                                });
                                            });
                                        }
                                    })
                                    .detach();
                                }),
                            ))
                            .child(pill_button("fm-mkdir", "New Folder", false).on_click(
                                cx.listener(move |this, _, window, cx| {
                                    let name = this.forms.fm_arg_value(cx).trim().to_string();
                                    if name.is_empty() {
                                        this.state.remote_status =
                                            "Enter a folder name in the Action field.".into();
                                        cx.notify();
                                        return;
                                    }
                                    let target =
                                        join_console_path(&this.state.remote_cwd, &name, plat);
                                    // The mkdir runs on the background executor under
                                    // `try_lock` (U1): a transfer holding the session lock
                                    // surfaces the busy status instead of freezing input.
                                    let session_arc = this.state.session.clone();
                                    let cwd = this.state.remote_cwd.clone();
                                    let fm_arg = this.forms.fm_arg.clone();
                                    let win = window.window_handle();
                                    let target_bg = target.clone();
                                    cx.spawn(async move |this, cx| {
                                        let res = cx
                                            .background_spawn(async move {
                                                let Ok(mut guard) = session_arc.try_lock() else {
                                                    return Err(anyhow::anyhow!(CONSOLE_BUSY));
                                                };
                                                match guard.as_mut() {
                                                    Some(LiveConsoleSession::Ps3 {
                                                        ftp, ..
                                                    })
                                                    | Some(LiveConsoleSession::Ps4 { ftp }) => {
                                                        ftp.create_dir_all(&target_bg)
                                                    }
                                                    Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                                        xbdm.create_dir_all(&target_bg)
                                                    }
                                                    None => Err(anyhow::anyhow!("not connected")),
                                                }
                                            })
                                            .await;
                                        let ok = res.is_ok();
                                        let _ = this.update(cx, |shell, cx| {
                                            match res {
                                                Ok(()) => {
                                                    // A stale mkdir (the user navigated to
                                                    // another directory while it ran) must
                                                    // not overwrite the newer status.
                                                    if shell.state.remote_cwd == cwd {
                                                        shell.state.remote_status =
                                                            format!("Created folder {target}");
                                                        shell.refresh_remote_dir_async(cx);
                                                    }
                                                }
                                                Err(e) => {
                                                    shell.state.remote_status =
                                                        format!("Mkdir failed: {e:#}")
                                                }
                                            }
                                            cx.notify();
                                        });
                                        if ok {
                                            let _ = win.update(cx, |_, window, cx| {
                                                fm_arg.update(cx, |inp, cx| {
                                                    inp.set_value("", window, cx);
                                                });
                                            });
                                        }
                                    })
                                    .detach();
                                }),
                            ))
                            .child(pill_button("fm-rename", "Rename Selected", false).on_click(
                                cx.listener(move |this, _, window, cx| {
                                    let new_name = this.forms.fm_arg_value(cx).trim().to_string();
                                    let Some(idx) = this.state.selected_row_idx else {
                                        this.state.remote_status =
                                            "Click a row first to select an item to rename.".into();
                                        cx.notify();
                                        return;
                                    };
                                    let Some(entry) = this.state.remote_entries.get(idx).cloned()
                                    else {
                                        return;
                                    };
                                    if new_name.is_empty() {
                                        this.state.remote_status =
                                            "Enter a new name in the Action field.".into();
                                        cx.notify();
                                        return;
                                    }
                                    let dst =
                                        join_console_path(&this.state.remote_cwd, &new_name, plat);
                                    // The rename runs on the background executor under
                                    // `try_lock` (U1): a transfer holding the session lock
                                    // surfaces the busy status instead of freezing input.
                                    let session_arc = this.state.session.clone();
                                    let cwd = this.state.remote_cwd.clone();
                                    let fm_arg = this.forms.fm_arg.clone();
                                    let win = window.window_handle();
                                    let src_bg = entry.full_path.clone();
                                    let dst_bg = dst.clone();
                                    cx.spawn(async move |this, cx| {
                                        let res = cx
                                            .background_spawn(async move {
                                                let Ok(mut guard) = session_arc.try_lock() else {
                                                    return Err(anyhow::anyhow!(CONSOLE_BUSY));
                                                };
                                                match guard.as_mut() {
                                                    Some(LiveConsoleSession::Ps3 {
                                                        ftp, ..
                                                    })
                                                    | Some(LiveConsoleSession::Ps4 { ftp }) => {
                                                        ftp.rename(&src_bg, &dst_bg)
                                                    }
                                                    Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                                        xbdm.rename(&src_bg, &dst_bg)
                                                    }
                                                    None => Err(anyhow::anyhow!("not connected")),
                                                }
                                            })
                                            .await;
                                        let ok = res.is_ok();
                                        let _ = this.update(cx, |shell, cx| {
                                            match res {
                                                Ok(()) => {
                                                    // A stale rename (the user navigated to
                                                    // another directory while it ran) must
                                                    // not overwrite the newer status or
                                                    // clear the newer row selection.
                                                    if shell.state.remote_cwd == cwd {
                                                        shell.state.selected_row_idx = None;
                                                        shell.state.remote_status =
                                                            format!("Renamed → {dst}");
                                                        shell.refresh_remote_dir_async(cx);
                                                    }
                                                }
                                                Err(e) => {
                                                    shell.state.remote_status =
                                                        format!("Rename failed: {e:#}")
                                                }
                                            }
                                            cx.notify();
                                        });
                                        if ok {
                                            let _ = win.update(cx, |_, window, cx| {
                                                fm_arg.update(cx, |inp, cx| {
                                                    inp.set_value("", window, cx);
                                                });
                                            });
                                        }
                                    })
                                    .detach();
                                }),
                            )),
                    ),
            )
        } else {
            None
        };

    let body = if !connected {
        v_flex()
            .flex_1()
            .items_center()
            .justify_center()
            .gap_3()
            .child(
                div()
                    .text_size(px(type_scale::BODY))
                    .text_color(theme::text_muted())
                    .child("Connect to a PS3 (FTP), PS4 (FTP), or Xbox 360 (XBDM) console to browse and manage files."),
            )
            .child(
                vermilion_button("fm-connect-body", "Open Console Connections").on_click(
                    cx.listener(|this, _, window, cx| {
                        this.open_dialog(
                            ActiveDialog::Connections {
                                scanning: false,
                                discovered: vec![],
                                scan_status: "Select a saved profile or scan your LAN.".into(),
                            },
                            window,
                            cx,
                        );
                    }),
                ),
            )
            .into_any_element()
    } else {
        v_flex()
            .id("fm-scroll")
            .flex_1()
            .min_h_0()
            .overflow_y_scroll()
            .children(entries.into_iter().enumerate().map(|(i, entry)| {
                let full_path = entry.full_path.clone();
                let is_dir = entry.is_dir;
                let del_path = entry.full_path.clone();
                let dl_path = entry.full_path.clone();
                let dl_name = entry.name.clone();
                let click_name = entry.name.clone();
                let is_selected = selected == Some(i);

                h_flex()
                    .id(("fm-row", i))
                    .h(px(layout::TABLE_ROW_PX))
                    .w_full()
                    .px_5()
                    .gap_3()
                    .border_b_1()
                    .border_color(theme::border())
                    .bg(if is_selected {
                        theme::raised()
                    } else {
                        theme::ground()
                    })
                    .hover(|s| s.bg(theme::raised()))
                    .items_center()
                    .cursor_pointer()
                    .on_click(cx.listener(move |this, _, window, cx| {
                        if is_dir {
                            this.state.remote_cwd = full_path.clone();
                            this.forms.set_fm_path(&full_path, window, cx);
                            this.state.selected_row_idx = None;
                            this.refresh_remote_dir_async(cx);
                        } else {
                            this.state.selected_row_idx = Some(i);
                            this.forms.fm_arg.update(cx, |inp, cx| {
                                inp.set_value(click_name.clone(), window, cx);
                            });
                        }
                        cx.notify();
                    }))
                    .child(badge(
                        if is_dir { "DIR" } else { "FILE" },
                        if is_dir {
                            theme::accent()
                        } else {
                            theme::text_muted()
                        },
                    ))
                    .child(
                        div()
                            .flex_1()
                            .min_w_0()
                            .font_family(FONT_MONO)
                            .text_size(px(type_scale::BODY))
                            .font_weight(if is_dir {
                                FontWeight::SEMIBOLD
                            } else {
                                FontWeight::NORMAL
                            })
                            .text_color(theme::text_primary())
                            .overflow_hidden()
                            .whitespace_nowrap()
                            .child(entry.name),
                    )
                    .child(
                        div()
                            .w(px(100.0))
                            .font_family(FONT_MONO)
                            .text_size(px(type_scale::MONO))
                            .text_color(theme::text_muted())
                            .child(if is_dir {
                                "—".to_string()
                            } else {
                                format!("{} B", entry.size)
                            }),
                    )
                    .when(!is_dir, |el| {
                        el.child(pill_button(("fm-dl", i), "Download", false).on_click(
                            cx.listener(move |this, _, _, cx| {
                                cx.stop_propagation();
                                let safe = moddeck_core::safe_path::clean_segment(Some(&dl_name));
                                let dest = PathBuf::from(&this.state.settings.path_downloads).join(
                                    if safe.is_empty() {
                                        "console-file.bin".into()
                                    } else {
                                        safe
                                    },
                                );
                                // The download runs on the background executor under
                                // `try_lock` (U1): a transfer holding the session lock
                                // surfaces the busy status instead of freezing input.
                                let session_arc = this.state.session.clone();
                                let cwd = this.state.remote_cwd.clone();
                                let dest_bg = dest.clone();
                                let dl_path_bg = dl_path.clone();
                                cx.spawn(async move |this, cx| {
                                    let res = cx
                                        .background_spawn(async move {
                                            let Ok(mut guard) = session_arc.try_lock() else {
                                                return Err(anyhow::anyhow!(CONSOLE_BUSY));
                                            };
                                            let cancel = AtomicBool::new(false);
                                            match guard.as_mut() {
                                                Some(LiveConsoleSession::Ps3 { ftp, .. })
                                                | Some(LiveConsoleSession::Ps4 { ftp }) => ftp
                                                    .download_file(
                                                        &dl_path_bg,
                                                        &dest_bg,
                                                        &cancel,
                                                        &mut |_| {},
                                                    ),
                                                Some(LiveConsoleSession::Xbox360 { xbdm }) => xbdm
                                                    .download_file(
                                                        &dl_path_bg,
                                                        &dest_bg,
                                                        &cancel,
                                                        &mut |_| {},
                                                    ),
                                                None => Err(anyhow::anyhow!("not connected")),
                                            }
                                        })
                                        .await;
                                    let dest_display = dest.display().to_string();
                                    let _ = this.update(cx, |shell, cx| {
                                        match res {
                                            Ok(bytes) => {
                                                // A stale download (the user navigated to
                                                // another directory while it ran) must not
                                                // overwrite the newer status.
                                                if shell.state.remote_cwd == cwd {
                                                    shell.state.remote_status = format!(
                                                        "Downloaded {bytes} B → {dest_display}"
                                                    );
                                                    shell.state.status_banner =
                                                        shell.state.remote_status.clone();
                                                }
                                            }
                                            Err(e) => {
                                                shell.state.remote_status =
                                                    format!("Download failed: {e:#}")
                                            }
                                        }
                                        cx.notify();
                                    });
                                })
                                .detach();
                            }),
                        ))
                    })
                    .child(
                        pill_button(("fm-del", i), "Delete", false).on_click(cx.listener(
                            move |this, _, _, cx| {
                                cx.stop_propagation();
                                // The delete runs on the background executor under
                                // `try_lock` (U1): a transfer holding the session lock
                                // surfaces the busy status instead of freezing input.
                                let session_arc = this.state.session.clone();
                                let del_path_bg = del_path.clone();
                                cx.spawn(async move |this, cx| {
                                    let res = cx
                                        .background_spawn(async move {
                                            let Ok(mut guard) = session_arc.try_lock() else {
                                                return Err(anyhow::anyhow!(CONSOLE_BUSY));
                                            };
                                            match guard.as_mut() {
                                                Some(LiveConsoleSession::Ps3 { ftp, .. })
                                                | Some(LiveConsoleSession::Ps4 { ftp }) => {
                                                    if is_dir {
                                                        ftp.delete_dir(&del_path_bg)
                                                    } else {
                                                        ftp.delete_file(&del_path_bg)
                                                    }
                                                }
                                                Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                                    if is_dir {
                                                        xbdm.delete_dir(&del_path_bg)
                                                    } else {
                                                        xbdm.delete_file(&del_path_bg)
                                                    }
                                                }
                                                None => Err(anyhow::anyhow!("not connected")),
                                            }
                                        })
                                        .await;
                                    let _ = this.update(cx, |shell, cx| {
                                        match res {
                                            Ok(()) => shell.refresh_remote_dir_async(cx),
                                            Err(e) => {
                                                shell.state.remote_status =
                                                    format!("Delete failed: {e:#}")
                                            }
                                        }
                                        cx.notify();
                                    });
                                })
                                .detach();
                            },
                        )),
                    )
                    .into_any_element()
            }))
            .into_any_element()
    };

    v_flex()
        .size_full()
        .bg(theme::ground())
        .child(page_header(
            localized_page_title(page_keys::FILE_MANAGER),
            format!("{cwd} · {status}"),
            actions,
        ))
        .when_some(toolbar, |el, tb| el.child(tb))
        .child(body)
}

fn parent_console_path(path: &str, platform: Platform) -> String {
    match platform {
        Platform::Xbox360 => {
            let trimmed = path.trim_end_matches('\\');
            match trimmed.rsplit_once('\\') {
                Some((parent, _)) if parent.ends_with(':') => format!("{parent}\\"),
                Some((parent, _)) => parent.to_string(),
                None => r"HDD:\".to_string(),
            }
        }
        Platform::Ps3 | Platform::Ps4 => {
            let trimmed = path.trim_end_matches('/');
            match trimmed.rsplit_once('/') {
                Some(("", _)) | None => "/".to_string(),
                Some((parent, _)) => parent.to_string(),
            }
        }
    }
}

fn join_console_path(base: &str, child: &str, platform: Platform) -> String {
    match platform {
        Platform::Xbox360 => {
            let b = base.trim_end_matches('\\');
            format!("{b}\\{}", child.trim_start_matches('\\'))
        }
        Platform::Ps3 | Platform::Ps4 => {
            let b = base.trim_end_matches('/');
            format!("{b}/{}", child.trim_start_matches('/'))
        }
    }
}
