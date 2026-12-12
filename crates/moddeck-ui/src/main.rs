//! ModDeck — GPUI application (Rust port).
//!
//! Phase 0 spike (PLAN.md §15): proves the toolchain renders the ModDeck
//! design system — palette, typography, command bar geometry, the Signal
//! Vermilion CTA — in a real GPU-composited window.
//!
//! Run: `cargo run -p moddeck-ui`            (stays open until closed)
//! Capture: `cargo run -p moddeck-ui -- --exit-after-ms 2500` then screenshot.

mod theme;

use std::time::Duration;

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::{
    App, AsyncApp, Bounds, Context, FontWeight, Render, Window, WindowBounds, WindowOptions,
    application, div, prelude::*, px, size,
};

use theme::*;

struct Spike;

fn load_fonts(cx: &mut App) {
    const FONT_FILES: &[&[u8]] = &[
        include_bytes!("../assets/fonts/Inter-Regular.ttf").as_slice(),
        include_bytes!("../assets/fonts/Inter-Medium.ttf").as_slice(),
        include_bytes!("../assets/fonts/Inter-SemiBold.ttf").as_slice(),
        include_bytes!("../assets/fonts/Inter-Bold.ttf").as_slice(),
        include_bytes!("../assets/fonts/IBMPLexMono-Regular.ttf").as_slice(),
        include_bytes!("../assets/fonts/IBMPLexMono-Medium.ttf").as_slice(),
    ];
    if let Err(error) = cx.text_system().add_fonts(
        FONT_FILES
            .iter()
            .map(|b| std::borrow::Cow::Borrowed(*b))
            .collect(),
    ) {
        eprintln!("failed to load bundled fonts: {error:#}");
    }
}

impl Render for Spike {
    fn render(&mut self, _window: &mut Window, _cx: &mut Context<Self>) -> impl IntoElement {
        // Geometry constants from RibbonHost/NavListPanel/ShellForm.
        const RAIL: f32 = 3.0;
        const BRAND_BAR: f32 = 44.0;
        const COMMAND_DECK: f32 = 38.0;
        const STATUS_BAR: f32 = 30.0;

        v_flex()
            .size_full()
            .bg(ground())
            .text_color(text_primary())
            .font_family(FONT_SANS)
            // 3px Signal Vermilion top rail — the signature.
            .child(div().h(px(RAIL)).w_full().bg(accent()))
            // 44px brand bar (chrome).
            .child(
                h_flex()
                    .h(px(BRAND_BAR))
                    .w_full()
                    .bg(chrome())
                    .border_b_1()
                    .border_color(border())
                    .px_4()
                    .items_center()
                    .justify_between()
                    .child(
                        h_flex()
                            .items_center()
                            .gap_2()
                            .child(div().size_4().rounded_sm().bg(accent()))
                            .child(
                                div()
                                    .text_size(px(15.0))
                                    .font_weight(FontWeight::BOLD)
                                    .child(moddeck_core::APP_NAME),
                            ),
                    )
                    .child(
                        div()
                            .font_family(FONT_MONO)
                            .text_size(px(11.0))
                            .text_color(text_muted())
                            .child("Rust + GPUI · Phase 0"),
                    ),
            )
            // 38px command deck (recessed) with the primary vermilion CTA.
            .child(
                h_flex()
                    .h(px(COMMAND_DECK))
                    .w_full()
                    .bg(recessed())
                    .border_b_1()
                    .border_color(border())
                    .px_4()
                    .gap_3()
                    .items_center()
                    .child(
                        // Primary CTA: vermilion surface, dark-ink text (DarkButton.IsPrimary).
                        div()
                            .id("connect-cta")
                            .px_3()
                            .py_1()
                            .rounded_md()
                            .bg(accent())
                            .text_color(accent_ink())
                            .text_size(px(12.0))
                            .font_weight(FontWeight::SEMIBOLD)
                            .cursor_pointer()
                            .hover(|s| s.opacity(0.88))
                            .child("Connect Console"),
                    )
                    .child(
                        div()
                            .id("profiles-menu")
                            .px_2()
                            .py_1()
                            .rounded_md()
                            .cursor_pointer()
                            .hover(|s| s.bg(raised()))
                            .text_size(px(12.0))
                            .text_color(text_primary())
                            .child("Profiles"),
                    )
                    .child(
                        div()
                            .id("more-menu")
                            .px_2()
                            .py_1()
                            .rounded_md()
                            .cursor_pointer()
                            .hover(|s| s.bg(raised()))
                            .text_size(px(12.0))
                            .text_color(text_primary())
                            .child("More"),
                    )
                    .child(
                        div()
                            .id("help-menu")
                            .px_2()
                            .py_1()
                            .rounded_md()
                            .cursor_pointer()
                            .hover(|s| s.bg(raised()))
                            .text_size(px(12.0))
                            .text_color(text_primary())
                            .child("Help"),
                    ),
            )
            // Body: palette swatch wall over token captions.
            .child(
                v_flex()
                    .flex_1()
                    .min_h_0()
                    .p_6()
                    .gap_4()
                    .child(
                        div()
                            .text_size(px(17.0))
                            .font_weight(FontWeight::SEMIBOLD)
                            .child("Design system — matte carbon / graphite"),
                    )
                    .child(
                        div()
                            .font_family(FONT_MONO)
                            .text_size(px(11.0))
                            .text_color(text_muted())
                            .child("OldDarkSkin.cs → GPUI tokens · pinned by tests"),
                    )
                    .child(
                        h_flex().flex_wrap().gap_2().children(
                            [
                                (ground(), "GROUND", "#0c0d0f"),
                                (chrome(), "CHROME", "#141518"),
                                (recessed(), "RECESSED", "#111215"),
                                (raised(), "RAISED", "#1c1e22"),
                                (border_emph(), "BORDER_EMPH", "#363a42"),
                                (text_primary(), "TEXT", "#f3f2ee"),
                                (text_muted(), "MUTED", "#9e9f9a"),
                                (accent(), "ACCENT", "#ff5a26"),
                                (status_ok(), "STATUS_OK", "#3fb27f"),
                            ]
                            .map(|(color, name, hex)| {
                                v_flex()
                                    .w(px(108.0))
                                    .gap_1()
                                    .child(
                                        div()
                                            .h(px(44.0))
                                            .rounded_md()
                                            .bg(color)
                                            .border_1()
                                            .border_color(border()),
                                    )
                                    .child(
                                        div()
                                            .font_family(FONT_MONO)
                                            .text_size(px(9.5))
                                            .text_color(text_muted())
                                            .child(format!("{name}\n{hex}")),
                                    )
                                    .into_any_element()
                            }),
                        ),
                    )
                    .child(div().flex_1())
                    .child(
                        h_flex()
                            .gap_2()
                            .items_center()
                            .child(
                                div()
                                    .px_2()
                                    .py_1()
                                    .rounded_md()
                                    .bg(raised())
                                    .border_1()
                                    .border_color(border())
                                    .text_size(px(11.0))
                                    .child("Game Mods"),
                            )
                            .child(
                                div()
                                    .font_family(FONT_MONO)
                                    .text_size(px(11.0))
                                    .text_color(text_muted())
                                    .child("214 / 1,903 shown"),
                            ),
                    ),
            )
            // 30px status bar (chrome) with connection dot.
            .child(
                h_flex()
                    .h(px(STATUS_BAR))
                    .w_full()
                    .bg(chrome())
                    .border_t_1()
                    .border_color(border())
                    .px_4()
                    .gap_2()
                    .items_center()
                    .child(div().size_2().rounded_full().bg(status_ok()))
                    .child(
                        div()
                            .text_size(px(11.0))
                            .text_color(text_muted())
                            .child("Not connected"),
                    )
                    .child(div().flex_1())
                    .child(
                        div()
                            .font_family(FONT_MONO)
                            .text_size(px(11.0))
                            .text_color(text_muted())
                            .child(format!(
                                "v{} · C# SelfCheck 879/879",
                                env!("CARGO_PKG_VERSION")
                            )),
                    ),
            )
    }
}

fn main() {
    let exit_after_ms = std::env::args()
        .position(|a| a == "--exit-after-ms")
        .and_then(|i| std::env::args().nth(i + 1))
        .and_then(|v| v.parse::<u64>().ok());

    application().run(move |cx: &mut App| {
        load_fonts(cx);

        if let Some(ms) = exit_after_ms {
            cx.spawn(async move |cx: &mut AsyncApp| {
                cx.background_executor()
                    .timer(Duration::from_millis(ms))
                    .await;
                cx.update(|cx| cx.quit());
            })
            .detach();
        }

        let bounds = Bounds::centered(None, size(px(1040.0), px(640.0)), cx);
        gpui_kit::open_window(
            WindowOptions {
                window_bounds: Some(WindowBounds::Windowed(bounds)),
                titlebar: Some(gpui_kit::TitlebarOptions {
                    title: Some("ModDeck — Rust + GPUI spike".into()),
                    ..Default::default()
                }),
                ..Default::default()
            },
            cx,
            |_, cx| cx.new(|_| Spike),
        )
        .detach_and_log_err(cx);

        cx.activate(true);
    });
}
