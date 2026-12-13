//! Generic library page powering all 9 catalogue leaves (PLAN.md §10.3 / Phase 4):
//! Games, Game Mods, Game Cheats, Game Saves, PKG Store, Homebrew, Resources,
//! Trainers, and Custom Mods.
//!
//! Layout matches `LibraryPageBase.cs` + `DarkGridRules.cs`:
//! - 52px page header (localized title + mono `shown` counter + action pills)
//! - 58px `#141518` filter bar (real `Input` search box, region/PKG pills, Favorites toggle)
//! - Virtualized `uniform_list` of 36px data rows (120 FPS even on 7,000+ PKG Store rows)
//!   with 1px `#26292e` hairlines, favorite star toggle, and 3px Signal Vermilion selection rail.

use std::sync::Arc;

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::component::input::Input;
use gpui_kit::{Context, FontWeight, div, prelude::*, px, uniform_list};
use moddeck_core::window_policy::page_keys;

use crate::pages::{badge, page_header, pill_button, vermilion_button};
use crate::shell::ModDeckShell;
use crate::state::{ActiveDialog, localized_page_title};
use crate::theme::{self, FONT_MONO, layout, type_scale};

const PKG_KINDS: [&str; 5] = ["Games", "Avatars", "Demos", "DLCs", "Themes"];
const REGIONS: [&str; 5] = ["All", "BLUS", "BLES", "NPUB", "NPEB"];

pub fn render_library_page(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> impl IntoElement {
    let page_key = shell.state.active_page.clone();
    let title = localized_page_title(&page_key);
    let rows = Arc::new(shell.state.current_library_rows());
    let shown = rows.len();

    let mut actions = vec![
        pill_button("lib-sort", "Sort", false)
            .on_click(cx.listener(|this, _, window, cx| {
                this.open_dialog(ActiveDialog::SortOptions, window, cx);
            }))
            .into_any_element(),
        pill_button("lib-refresh", "Refresh", false)
            .on_click(cx.listener(|this, _, _, cx| {
                this.trigger_active_page_fetch(cx);
            }))
            .into_any_element(),
    ];

    if page_key == page_keys::CUSTOM_MODS {
        actions.push(
            vermilion_button("lib-add-custom", "+ Add Custom Mod")
                .on_click(cx.listener(|this, _, window, cx| {
                    this.open_dialog(
                        ActiveDialog::NewCustomMod {
                            name: String::new(),
                            category: "Custom".into(),
                            version: "1.0".into(),
                            description: String::new(),
                            file_path: String::new(),
                        },
                        window,
                        cx,
                    );
                }))
                .into_any_element(),
        );
    } else if page_key == page_keys::PKG_STORE {
        actions.push(
            pill_button("lib-pkg-faq", "PKG FAQ", false)
                .on_click(cx.listener(|this, _, window, cx| {
                    this.open_dialog(ActiveDialog::PackagesFaq, window, cx);
                }))
                .into_any_element(),
        );
    }

    let filter_bar = render_filter_bar(shell, &page_key, cx);
    let table_header = render_table_header();

    let table_body = if let Some(loading) = &shell.state.loading_message {
        v_flex()
            .flex_1()
            .items_center()
            .justify_center()
            .gap_2()
            .child(
                div()
                    .font_family(FONT_MONO)
                    .text_size(px(type_scale::BODY))
                    .text_color(theme::accent())
                    .child(loading.clone()),
            )
            .into_any_element()
    } else if rows.is_empty() {
        v_flex()
            .flex_1()
            .items_center()
            .justify_center()
            .gap_2()
            .child(
                div()
                    .text_size(px(type_scale::BODY))
                    .text_color(theme::text_muted())
                    .child("No items match the current filter."),
            )
            .child(
                pill_button("lib-clear-empty", "Clear Filters & Refresh", false).on_click(
                    cx.listener(|this, _, window, cx| {
                        this.state.search_query.clear();
                        this.state.filter_region = "All".into();
                        this.state.favorites_only = false;
                        this.search_input.update(cx, |inp, cx| {
                            inp.set_value("", window, cx);
                        });
                        this.trigger_active_page_fetch(cx);
                        cx.notify();
                    }),
                ),
            )
            .into_any_element()
    } else {
        let rows_for_list = rows.clone();
        uniform_list(
            "library-table-virtual",
            shown,
            cx.processor(move |this, range: std::ops::Range<usize>, _window, cx| {
                let selected = this.state.selected_row_idx;
                let mut out = Vec::with_capacity(range.len());
                for idx in range {
                    let Some(row) = rows_for_list.get(idx) else {
                        continue;
                    };
                    let is_selected = selected == Some(idx);
                    let payload = row.detail.clone();
                    let mod_id = row.mod_id;
                    let cat_id = row.category_id.clone();
                    let is_fav = row.is_favorite;

                    let el =
                        h_flex()
                            .id(("lib-row", idx))
                            .h(px(layout::TABLE_ROW_PX))
                            .w_full()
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
                                this.state.selected_row_idx = Some(idx);
                                this.open_dialog(
                                    ActiveDialog::Detail {
                                        payload: payload.clone(),
                                        active_tab: 0,
                                        selected_file_idx: 0,
                                        cheats: vec![],
                                        processes: vec![],
                                        selected_pid: None,
                                        status_note: None,
                                    },
                                    window,
                                    cx,
                                );
                            }))
                            // 3px Signal Vermilion selection rail (`DarkGridRules.cs`)
                            .child(div().w(px(layout::SELECTION_RAIL_PX)).h_full().bg(
                                if is_selected {
                                    theme::accent()
                                } else {
                                    gpui_kit::rgba(0x0000_0000)
                                },
                            ))
                            // Favorite toggle star
                            .child(
                                div()
                                    .id(("lib-fav", idx))
                                    .w(px(28.0))
                                    .h_full()
                                    .flex()
                                    .items_center()
                                    .justify_center()
                                    .text_size(px(13.0))
                                    .text_color(if is_fav {
                                        theme::accent()
                                    } else {
                                        theme::border_emph()
                                    })
                                    .hover(|s| s.text_color(theme::accent()))
                                    .on_click(cx.listener(move |this, _, _, cx| {
                                        cx.stop_propagation();
                                        if let Some(id) = mod_id {
                                            this.state.toggle_favorite(id, &cat_id);
                                            cx.notify();
                                        }
                                    }))
                                    .child(if mod_id.is_none() {
                                        ""
                                    } else if is_fav {
                                        "★"
                                    } else {
                                        "☆"
                                    }),
                            )
                            .child(
                                div()
                                    .flex_1()
                                    .min_w_0()
                                    .px_2()
                                    .text_size(px(type_scale::BODY))
                                    .font_weight(if is_selected {
                                        FontWeight::SEMIBOLD
                                    } else {
                                        FontWeight::NORMAL
                                    })
                                    .text_color(theme::text_primary())
                                    .overflow_hidden()
                                    .whitespace_nowrap()
                                    .child(row.name.clone()),
                            )
                            .child(
                                div()
                                    .w(px(190.0))
                                    .px_2()
                                    .text_size(px(type_scale::CAPTION))
                                    .text_color(theme::text_muted())
                                    .overflow_hidden()
                                    .whitespace_nowrap()
                                    .child(row.category.clone()),
                            )
                            .child(
                                div()
                                    .w(px(95.0))
                                    .px_2()
                                    .font_family(FONT_MONO)
                                    .text_size(px(type_scale::MONO))
                                    .text_color(theme::text_muted())
                                    .overflow_hidden()
                                    .whitespace_nowrap()
                                    .child(row.region.clone()),
                            )
                            .child(
                                div()
                                    .w(px(80.0))
                                    .px_2()
                                    .font_family(FONT_MONO)
                                    .text_size(px(type_scale::MONO))
                                    .text_color(theme::text_muted())
                                    .overflow_hidden()
                                    .whitespace_nowrap()
                                    .child(row.version.clone()),
                            )
                            .child(
                                div()
                                    .w(px(130.0))
                                    .px_2()
                                    .text_size(px(type_scale::CAPTION))
                                    .text_color(theme::text_muted())
                                    .overflow_hidden()
                                    .whitespace_nowrap()
                                    .child(row.author.clone()),
                            )
                            .child(
                                div()
                                    .w(px(105.0))
                                    .px_2()
                                    .child(badge(row.status_tag.clone(), theme::status_ok())),
                            );
                    out.push(el);
                }
                out
            }),
        )
        .flex_1()
        .w_full()
        .min_h_0()
        .into_any_element()
    };

    v_flex()
        .size_full()
        .bg(theme::ground())
        .child(page_header(title, format!("{shown} shown"), actions))
        .child(filter_bar)
        .child(table_header)
        .child(table_body)
}

fn render_filter_bar(
    shell: &ModDeckShell,
    page_key: &str,
    cx: &mut Context<ModDeckShell>,
) -> gpui_kit::Div {
    let mut bar = h_flex()
        .h(px(layout::FILTER_BAR_PX))
        .w_full()
        .px_5()
        .gap_3()
        .bg(theme::chrome())
        .border_b_1()
        .border_color(theme::border())
        .items_center()
        .child(div().w(px(280.0)).child(Input::new(&shell.search_input)));

    if page_key == page_keys::PKG_STORE {
        bar = bar.child(h_flex().gap_1().children(PKG_KINDS.iter().enumerate().map(
            |(i, &kind)| {
                let active = shell.state.active_pkg_kind == kind;
                pill_button(("pkg-kind", i), kind, active)
                    .on_click(cx.listener(move |this, _, _, cx| {
                        this.state.active_pkg_kind = kind;
                        this.trigger_active_page_fetch(cx);
                        cx.notify();
                    }))
                    .into_any_element()
            },
        )));
    } else {
        bar = bar.child(
            h_flex()
                .gap_1()
                .children(REGIONS.iter().enumerate().map(|(i, &reg)| {
                    let active = shell.state.filter_region == reg;
                    pill_button(("reg-filter", i), reg, active)
                        .on_click(cx.listener(move |this, _, _, cx| {
                            this.state.filter_region = reg.to_string();
                            cx.notify();
                        }))
                        .into_any_element()
                })),
        );
    }

    bar.child(
        pill_button("fav-only-filter", "★ Favorites", shell.state.favorites_only).on_click(
            cx.listener(|this, _, _, cx| {
                this.state.favorites_only = !this.state.favorites_only;
                this.state.selected_row_idx = None;
                cx.notify();
            }),
        ),
    )
    .child(div().flex_1())
    .child(
        pill_button("clear-filters", "Clear", false).on_click(cx.listener(
            |this, _, window, cx| {
                this.state.search_query.clear();
                this.state.filter_region = "All".into();
                this.state.favorites_only = false;
                this.search_input.update(cx, |inp, cx| {
                    inp.set_value("", window, cx);
                });
                cx.notify();
            },
        )),
    )
}

fn render_table_header() -> gpui_kit::Div {
    h_flex()
        .h(px(30.0))
        .w_full()
        .bg(theme::chrome())
        .border_b_1()
        .border_color(theme::border())
        .items_center()
        .pl(px(layout::SELECTION_RAIL_PX + 28.0))
        .child(header_col("NAME", None))
        .child(header_col("CATEGORY", Some(190.0)))
        .child(header_col("REGION", Some(95.0)))
        .child(header_col("VERSION", Some(80.0)))
        .child(header_col("AUTHOR", Some(130.0)))
        .child(header_col("STATUS", Some(105.0)))
}

fn header_col(label: &'static str, width: Option<f32>) -> gpui_kit::Div {
    let mut d = div()
        .px_2()
        .font_family(FONT_MONO)
        .text_size(px(type_scale::MICRO))
        .font_weight(FontWeight::SEMIBOLD)
        .text_color(theme::text_muted());
    if let Some(w) = width {
        d = d.w(px(w));
    } else {
        d = d.flex_1().min_w_0();
    }
    d.child(label)
}
