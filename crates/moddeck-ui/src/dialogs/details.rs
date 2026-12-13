//! All 12 Detail Modals (`GameModDialog`, `HomebrewDialog`, `ResourceDialog`,
//! `PackageDialog`, `GameSaveDialog`, `GameCheatsDialog`, `GamePatchesDialog`,
//! `TrainerDialog`, `Ps4AppDialog`, `CustomModDialog`, `GameUpdatesFinder`,
//! `GameRegions`) on shared [`modal_frame`] (PLAN.md §10.3 / Phase 4).

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::{Context, FontWeight, div, prelude::*, px};
use moddeck_core::urls;

use crate::desktop::open_external_url;
use crate::dialogs::modal_frame;
use crate::pages::{badge, pill_button, vermilion_button};
use crate::shell::ModDeckShell;
use crate::state::{ActiveDialog, DetailPayload};
use crate::theme::{self, FONT_MONO, type_scale};

struct DetailProjection {
    title: String,
    subtitle: String,
    description: String,
    files: Vec<(String, String, Vec<String>)>,
}

pub fn render_detail_dialog(shell: &ModDeckShell, cx: &mut Context<ModDeckShell>) -> gpui_kit::Div {
    let Some(ActiveDialog::Detail {
        payload,
        active_tab,
        selected_file_idx,
        status_note,
    }) = shell.state.active_dialog.clone()
    else {
        return div();
    };

    let DetailProjection {
        title,
        subtitle,
        description,
        files: files_list,
    } = match &payload {
        DetailPayload::ModItem { item, .. } => DetailProjection {
            title: item.name.clone(),
            subtitle: format!(
                "{} · v{} · {} · {}",
                item.category_id,
                item.version.as_deref().unwrap_or("—"),
                item.region,
                item.created_by
            ),
            description: item
                .description
                .clone()
                .filter(|s| !s.trim().is_empty())
                .unwrap_or_else(|| "No description provided.".into()),
            files: item
                .download_files
                .iter()
                .map(|f| (f.name.clone(), f.url.clone(), f.install_paths.clone()))
                .collect(),
        },
        DetailPayload::Package(p) => DetailProjection {
            title: p.name.clone().unwrap_or_else(|| "PS3 Package".into()),
            subtitle: format!(
                "{} · {} · {}",
                p.title_id.as_deref().unwrap_or("—"),
                p.region.as_deref().unwrap_or("ALL"),
                p.size.as_deref().unwrap_or("PKG")
            ),
            description: format!(
                "Content ID: {}\nModified: {}\nRAP: {}",
                p.content_id.as_deref().unwrap_or("—"),
                p.modified_date.as_deref().unwrap_or("—"),
                p.rap.as_deref().unwrap_or("Not required")
            ),
            files: p
                .url
                .as_ref()
                .map(|u| {
                    vec![(
                        p.name.clone().unwrap_or_else(|| "package.pkg".into()),
                        u.clone(),
                        vec!["/dev_hdd0/packages/".into()],
                    )]
                })
                .unwrap_or_default(),
        },
        DetailPayload::GameSave(s) => DetailProjection {
            title: s.name.clone(),
            subtitle: format!(
                "{} · {} · {}",
                s.category_id,
                s.region.as_deref().unwrap_or("ALL"),
                s.created_by.as_deref().unwrap_or("Community")
            ),
            description: s
                .description
                .clone()
                .unwrap_or_else(|| "Console game save.".into()),
            files: s
                .download_files
                .iter()
                .map(|f| (f.name.clone(), f.url.clone(), f.install_paths.clone()))
                .collect(),
        },
        DetailPayload::Ps3Cheat(g) => DetailProjection {
            title: g.game.clone(),
            subtitle: format!("PS3 Cheats · {} · v{}", g.region, g.version),
            description: format!(
                "Cheat definition file: {}\nReady for live PS3MAPI memory writes when connected to webMAN MOD.",
                g.file
            ),
            files: vec![(
                g.file.clone(),
                format!(
                    "https://db.arisen.studio/data/ps3/cheats/game-cheats/{}",
                    g.file
                ),
                vec!["PS3MAPI setmem".into()],
            )],
        },
        DetailPayload::Trainer(t) => DetailProjection {
            title: t
                .description
                .clone()
                .unwrap_or_else(|| format!("Xbox 360 Trainer ({})", t.title_id)),
            subtitle: format!(
                "Xbox 360 · Title ID {} · {} trainer(s)",
                t.title_id,
                t.trainers.len()
            ),
            description: "Aurora / XBDM Xbox 360 trainer package. Install directly via XBDM or launch via JRPC2.".into(),
            files: t
                .trainers
                .iter()
                .map(|tr| (tr.name.clone(), tr.url.clone(), tr.install_paths.clone()))
                .collect(),
        },
        DetailPayload::Ps4App(a) => {
            let tid = a.title_id.clone().unwrap_or_default();
            DetailProjection {
                title: a.name.clone(),
                subtitle: format!(
                    "PS4 Homebrew · {} · v{} · {}",
                    tid,
                    a.version.as_deref().unwrap_or("1.0"),
                    a.created_by
                ),
                description: a
                    .description
                    .clone()
                    .unwrap_or_else(|| "PlayStation 4 Homebrew application.".into()),
                files: a
                    .download_files
                    .iter()
                    .map(|f| (f.name.clone(), f.file_url(&tid), vec![f.install_path.clone()]))
                    .collect(),
            }
        }
        DetailPayload::CustomMod(c) => DetailProjection {
            title: c.name.clone().unwrap_or_else(|| "Custom Mod".into()),
            subtitle: format!(
                "Custom Mod · {} · v{}",
                c.category.as_deref().unwrap_or("Custom"),
                c.version.as_deref().unwrap_or("1.0")
            ),
            description: c
                .description
                .clone()
                .unwrap_or_else(|| "Local custom mod.".into()),
            files: c
                .files
                .iter()
                .map(|f| {
                    (
                        f.name.clone().unwrap_or_else(|| "file".into()),
                        f.value.clone().unwrap_or_default(),
                        vec![],
                    )
                })
                .collect(),
        },
        DetailPayload::GameCategory(c) => DetailProjection {
            title: c.title.clone(),
            subtitle: format!("Game Category · {} · {} regions", c.id, c.regions.len()),
            description: format!(
                "Supported regions: {}",
                if c.regions.is_empty() {
                    "All".into()
                } else {
                    c.regions.join(", ")
                }
            ),
            files: vec![],
        },
    };

    let tab_bar = h_flex()
        .gap_2()
        .pb_2()
        .border_b_1()
        .border_color(theme::border())
        .child(
            pill_button("detail-tab-desc", "Description", active_tab == 0).on_click(cx.listener(
                |this, _, _, cx| {
                    if let Some(ActiveDialog::Detail { active_tab, .. }) =
                        this.state.active_dialog.as_mut()
                    {
                        *active_tab = 0;
                        cx.notify();
                    }
                },
            )),
        )
        .child(
            pill_button(
                "detail-tab-files",
                format!("Downloads ({})", files_list.len()),
                active_tab == 1,
            )
            .on_click(cx.listener(|this, _, _, cx| {
                if let Some(ActiveDialog::Detail { active_tab, .. }) =
                    this.state.active_dialog.as_mut()
                {
                    *active_tab = 1;
                    cx.notify();
                }
            })),
        );

    let tab_content = if active_tab == 0 {
        v_flex()
            .gap_3()
            .child(
                div()
                    .text_size(px(type_scale::BODY))
                    .text_color(theme::text_primary())
                    .child(description),
            )
            .into_any_element()
    } else if files_list.is_empty() {
        div()
            .text_size(px(type_scale::CAPTION))
            .text_color(theme::text_muted())
            .child("No downloadable files attached to this item.")
            .into_any_element()
    } else {
        v_flex()
            .gap_2()
            .children(
                files_list
                    .iter()
                    .enumerate()
                    .map(|(i, (fname, url, paths))| {
                        let selected = selected_file_idx == i;
                        v_flex()
                            .id(("detail-file", i))
                            .p_3()
                            .rounded_md()
                            .bg(theme::raised())
                            .border_1()
                            .border_color(if selected {
                                theme::accent()
                            } else {
                                theme::border()
                            })
                            .cursor_pointer()
                            .on_click(cx.listener(move |this, _, _, cx| {
                                if let Some(ActiveDialog::Detail {
                                    selected_file_idx, ..
                                }) = this.state.active_dialog.as_mut()
                                {
                                    *selected_file_idx = i;
                                    cx.notify();
                                }
                            }))
                            .gap_1()
                            .child(
                                h_flex()
                                    .justify_between()
                                    .child(
                                        div()
                                            .text_size(px(type_scale::BODY))
                                            .font_weight(FontWeight::SEMIBOLD)
                                            .text_color(theme::text_primary())
                                            .child(fname.clone()),
                                    )
                                    .child(badge(
                                        if selected { "Selected" } else { "Select" },
                                        if selected {
                                            theme::accent()
                                        } else {
                                            theme::text_muted()
                                        },
                                    )),
                            )
                            .child(
                                div()
                                    .font_family(FONT_MONO)
                                    .text_size(px(type_scale::MICRO))
                                    .text_color(theme::text_muted())
                                    .child(url.clone()),
                            )
                            .when(!paths.is_empty(), |el| {
                                el.child(
                                    div()
                                        .font_family(FONT_MONO)
                                        .text_size(px(type_scale::MICRO))
                                        .text_color(theme::status_ok())
                                        .child(format!("Install target: {}", paths.join(" · "))),
                                )
                            })
                            .into_any_element()
                    }),
            )
            .into_any_element()
    };

    let mut body = v_flex().gap_3().child(tab_bar).child(tab_content);
    if let Some(note) = status_note {
        body = body.child(
            div()
                .p_2p5()
                .rounded_md()
                .bg(theme::recessed())
                .border_1()
                .border_color(theme::border())
                .font_family(FONT_MONO)
                .text_size(px(type_scale::MONO))
                .text_color(theme::accent())
                .child(note),
        );
    }

    let selected_file = files_list.get(selected_file_idx).cloned();
    let title_for_xfer = title.clone();
    let mut footer = vec![
        pill_button("detail-report", "Report Issue ↗", false)
            .on_click(cx.listener(|_, _, _, _| {
                open_external_url(urls::FORM_REPORT_ISSUE);
            }))
            .into_any_element(),
    ];

    if let Some((fname, url, _)) = selected_file {
        let dl_url = url.clone();
        let dl_name = fname.clone();
        footer.push(
            pill_button("detail-download", "Download to PC", false)
                .on_click(cx.listener(move |this, _, _, cx| {
                    this.start_download_to_pc(dl_name.clone(), dl_url.clone(), cx);
                }))
                .into_any_element(),
        );
        footer.push(
            vermilion_button("detail-install", "Install to Console")
                .on_click(cx.listener(move |this, _, _, cx| {
                    this.start_console_transfer(
                        title_for_xfer.clone(),
                        fname.clone(),
                        url.clone(),
                        cx,
                    );
                }))
                .into_any_element(),
        );
    }

    footer.push(
        pill_button("detail-close", "Close", false)
            .on_click(cx.listener(|this, _, _, cx| {
                this.state.active_dialog = None;
                cx.notify();
            }))
            .into_any_element(),
    );

    modal_frame(
        title,
        Some(subtitle.into()),
        680.0,
        body.into_any_element(),
        footer,
        cx,
    )
}

pub fn render_game_updates_dialog(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> gpui_kit::Div {
    let Some(ActiveDialog::GameUpdatesFinder {
        title_id,
        results,
        feedback,
    }) = shell.state.active_dialog.clone()
    else {
        return div();
    };

    let body = v_flex()
        .gap_3()
        .child(
            div()
                .font_family(FONT_MONO)
                .text_size(px(type_scale::BODY))
                .text_color(theme::text_primary())
                .child(format!("Title ID: {title_id}")),
        )
        .child(
            div()
                .text_size(px(type_scale::CAPTION))
                .text_color(theme::text_muted())
                .child(feedback),
        )
        .children(results.into_iter().map(|r| {
            div()
                .p_2p5()
                .rounded_md()
                .bg(theme::raised())
                .border_1()
                .border_color(theme::border())
                .font_family(FONT_MONO)
                .text_size(px(type_scale::MONO))
                .text_color(theme::status_ok())
                .child(r)
        }));

    let footer = vec![
        pill_button("guf-close", "Close", false)
            .on_click(cx.listener(|this, _, _, cx| {
                this.state.active_dialog = None;
                cx.notify();
            }))
            .into_any_element(),
    ];

    modal_frame(
        "PS3 Game Updates Finder",
        Some("Sony CDN Title Patch XML".into()),
        560.0,
        body.into_any_element(),
        footer,
        cx,
    )
}

pub fn render_game_regions_dialog(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> gpui_kit::Div {
    let saved = shell.state.settings.game_regions_ps3.clone();
    let body = if saved.is_empty() {
        div()
            .text_size(px(type_scale::CAPTION))
            .text_color(theme::text_muted())
            .child("No saved PS3 game regions yet. Regions chosen during mod install are remembered here.")
            .into_any_element()
    } else {
        v_flex()
            .gap_2()
            .children(saved.into_iter().map(|r| {
                h_flex()
                    .p_2p5()
                    .rounded_md()
                    .bg(theme::raised())
                    .justify_between()
                    .child(r.game_id.unwrap_or_default())
                    .child(
                        div()
                            .font_family(FONT_MONO)
                            .text_color(theme::accent())
                            .child(r.region.unwrap_or_default()),
                    )
            }))
            .into_any_element()
    };

    let footer = vec![
        pill_button("gr-clear", "Clear Saved Regions", false)
            .on_click(cx.listener(|this, _, _, cx| {
                this.state.settings.game_regions_ps3.clear();
                this.state.persist_settings();
                cx.notify();
            }))
            .into_any_element(),
        pill_button("gr-close", "Close", false)
            .on_click(cx.listener(|this, _, _, cx| {
                this.state.active_dialog = None;
                cx.notify();
            }))
            .into_any_element(),
    ];

    modal_frame(
        "Saved PS3 Game Regions",
        Some("Remembered {REGION} install mappings".into()),
        520.0,
        body,
        footer,
        cx,
    )
}
