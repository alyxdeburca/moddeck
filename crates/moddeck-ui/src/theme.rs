//! ModDeck design system tokens & layout geometry (PLAN.md §6.1–§6.4).
//!
//! Source of truth: `src/ModDeck Mono/Controls/Theme/OldDarkSkin.cs` — matte
//! carbon/graphite industrial hardware palette with Signal Vermilion (`#ff5a26`)
//! as the single deliberate accent.
#![allow(dead_code)]

use gpui_kit::rgb;

/// Window and primary canvas ground.
pub const GROUND_HEX: u32 = 0x0c0d0f;
/// Sidebar, top command bar, and status chrome.
pub const CHROME_HEX: u32 = 0x141518;
/// Recessed secondary toolbar / command deck surface.
pub const RECESSED_HEX: u32 = 0x111215;
/// Card, panel, and group container surface.
pub const SURFACE_HEX: u32 = 0x141518;
/// Raised interactive surfaces: buttons, pills, active tabs, chips.
pub const RAISED_HEX: u32 = 0x1c1e22;
/// Text box, combo box, date picker, and list background.
pub const INPUT_BG_HEX: u32 = 0x1c1e22;
/// Primary warm off-white ink.
pub const TEXT_PRIMARY_HEX: u32 = 0xf3f2ee;
/// Secondary text, captions, and column headers.
pub const TEXT_MUTED_HEX: u32 = 0x9e9f9a;
/// Crisp 1 px machined dividers and structural borders.
pub const BORDER_HEX: u32 = 0x26292e;
/// Emphasized 1 px borders on inputs, buttons, and modal frames.
pub const BORDER_EMPH_HEX: u32 = 0x363a42;
/// Signal Vermilion — the single deliberate brand accent.
pub const ACCENT_HEX: u32 = 0xff5a26;
/// High-contrast dark ink on solid Signal Vermilion surfaces.
pub const ACCENT_INK_HEX: u32 = 0x0c0d0f;
/// Connected/online/installed semantic status (emerald).
pub const STATUS_OK_HEX: u32 = 0x3fb27f;
/// Warning/connecting semantic status (amber).
pub const STATUS_WARN_HEX: u32 = 0xe5a03c;
/// Error/destructive semantic status (crimson).
pub const STATUS_ERR_HEX: u32 = 0xe05252;
/// Offline/disconnected semantic status (slate muted).
pub const STATUS_MUTED_HEX: u32 = 0x6b6d72;

pub fn ground() -> gpui_kit::Rgba {
    rgb(GROUND_HEX)
}
pub fn chrome() -> gpui_kit::Rgba {
    rgb(CHROME_HEX)
}
pub fn recessed() -> gpui_kit::Rgba {
    rgb(RECESSED_HEX)
}
pub fn surface() -> gpui_kit::Rgba {
    rgb(SURFACE_HEX)
}
pub fn raised() -> gpui_kit::Rgba {
    rgb(RAISED_HEX)
}
pub fn input_bg() -> gpui_kit::Rgba {
    rgb(INPUT_BG_HEX)
}
pub fn text_primary() -> gpui_kit::Rgba {
    rgb(TEXT_PRIMARY_HEX)
}
pub fn text_muted() -> gpui_kit::Rgba {
    rgb(TEXT_MUTED_HEX)
}
pub fn border() -> gpui_kit::Rgba {
    rgb(BORDER_HEX)
}
pub fn border_emph() -> gpui_kit::Rgba {
    rgb(BORDER_EMPH_HEX)
}
pub fn accent() -> gpui_kit::Rgba {
    rgb(ACCENT_HEX)
}
pub fn accent_ink() -> gpui_kit::Rgba {
    rgb(ACCENT_INK_HEX)
}
pub fn status_ok() -> gpui_kit::Rgba {
    rgb(STATUS_OK_HEX)
}
pub fn status_warn() -> gpui_kit::Rgba {
    rgb(STATUS_WARN_HEX)
}
pub fn status_err() -> gpui_kit::Rgba {
    rgb(STATUS_ERR_HEX)
}
pub fn status_muted() -> gpui_kit::Rgba {
    rgb(STATUS_MUTED_HEX)
}

/// The UI sans family (bundled in `assets/fonts/`, PLAN.md §6.2).
pub const FONT_SANS: &str = "Inter";
/// The mono family for counters, paths, and version labels.
pub const FONT_MONO: &str = "IBM Plex Mono";

/// Geometry constants carried over from `RibbonHost`, `NavListPanel`,
/// `LibraryPageBase`, `DarkGridRules`, and `ShellForm` (PLAN.md §6.4).
pub mod layout {
    pub const TOP_RAIL_PX: f32 = 3.0;
    pub const BRAND_BAR_PX: f32 = 44.0;
    pub const COMMAND_DECK_PX: f32 = 38.0;
    pub const SIDEBAR_WIDTH_PX: f32 = 216.0;
    pub const NAV_ROW_PX: f32 = 34.0;
    pub const PAGE_HEADER_PX: f32 = 52.0;
    pub const FILTER_BAR_PX: f32 = 58.0;
    pub const TABLE_ROW_PX: f32 = 36.0;
    pub const SELECTION_RAIL_PX: f32 = 3.0;
    pub const STATUS_BAR_PX: f32 = 30.0;
}

/// Type scale ladder in px (PLAN.md §6.2).
pub mod type_scale {
    pub const PAGE_TITLE: f32 = 17.0;
    pub const SECTION_TITLE: f32 = 14.0;
    pub const BODY: f32 = 12.5;
    pub const CAPTION: f32 = 11.5;
    pub const MONO: f32 = 11.0;
    pub const MICRO: f32 = 10.0;
}

#[cfg(test)]
mod pinned_tokens {
    use super::*;

    #[test]
    fn palette_matches_the_c_design_system() {
        assert_eq!(GROUND_HEX, 0x0c0d0f);
        assert_eq!(CHROME_HEX, 0x141518);
        assert_eq!(RECESSED_HEX, 0x111215);
        assert_eq!(SURFACE_HEX, 0x141518);
        assert_eq!(RAISED_HEX, 0x1c1e22);
        assert_eq!(INPUT_BG_HEX, 0x1c1e22);
        assert_eq!(TEXT_PRIMARY_HEX, 0xf3f2ee);
        assert_eq!(TEXT_MUTED_HEX, 0x9e9f9a);
        assert_eq!(BORDER_HEX, 0x26292e);
        assert_eq!(BORDER_EMPH_HEX, 0x363a42);
        assert_eq!(ACCENT_HEX, 0xff5a26);
        assert_eq!(ACCENT_INK_HEX, 0x0c0d0f);
        assert_eq!(STATUS_OK_HEX, 0x3fb27f);
    }

    #[test]
    fn accessors_return_the_pinned_hex() {
        let hex = |c: gpui_kit::Rgba| -> u32 {
            ((c.r * 255.0).round() as u32) << 16
                | ((c.g * 255.0).round() as u32) << 8
                | (c.b * 255.0).round() as u32
        };
        assert_eq!(hex(ground()), GROUND_HEX);
        assert_eq!(hex(chrome()), CHROME_HEX);
        assert_eq!(hex(recessed()), RECESSED_HEX);
        assert_eq!(hex(raised()), RAISED_HEX);
        assert_eq!(hex(text_primary()), TEXT_PRIMARY_HEX);
        assert_eq!(hex(text_muted()), TEXT_MUTED_HEX);
        assert_eq!(hex(border()), BORDER_HEX);
        assert_eq!(hex(border_emph()), BORDER_EMPH_HEX);
        assert_eq!(hex(accent()), ACCENT_HEX);
        assert_eq!(hex(accent_ink()), ACCENT_INK_HEX);
        assert_eq!(hex(status_ok()), STATUS_OK_HEX);
    }

    #[test]
    fn layout_constants_match_spec() {
        assert_eq!(layout::TOP_RAIL_PX, 3.0);
        assert_eq!(layout::BRAND_BAR_PX, 44.0);
        assert_eq!(layout::COMMAND_DECK_PX, 38.0);
        assert_eq!(layout::NAV_ROW_PX, 34.0);
        assert_eq!(layout::PAGE_HEADER_PX, 52.0);
        assert_eq!(layout::TABLE_ROW_PX, 36.0);
        assert_eq!(layout::STATUS_BAR_PX, 30.0);
    }

    #[test]
    fn font_families() {
        assert_eq!(FONT_SANS, "Inter");
        assert_eq!(FONT_MONO, "IBM Plex Mono");
    }
}
