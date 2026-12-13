//! Platform text mapping (Rust port of
//! `src/ModDeck Mono/Services/Extra/PlatformText.cs`).
//!
//! Maps platform text to [`Platform`] without a silent default:
//! [`parse`] returns `None` for text it does not know, so the caller decides
//! what an unknown platform means (refuse, report, or skip) instead of
//! receiving PS3. Text is compared ignoring case and surrounding white space.
//! Accepted text: the enum descriptions ("PlayStation 3", "PlayStation 4",
//! "Xbox 360") and enum names ("PS3", "PS4", "XBOX360", and "Xbox360" in any
//! case); "XBOX", the short form the old ModItemData.GetPlatform switch read;
//! and the eight profile-combo texts in NewProfileDialog
//! (Forms/Dialogs/NewProfileDialog.cs:79-86 in the port tree).
//! Pure: no UI, no I/O, no network.

use crate::enums::Platform;

/// The platform values in C# enum order, with their descriptions.
pub const PLATFORM_VALUES: [Platform; 3] = [Platform::Ps3, Platform::Ps4, Platform::Xbox360];
pub const PLATFORM_DESCRIPTIONS: [&str; 3] = ["PlayStation 3", "PlayStation 4", "Xbox 360"];

/// C# enum name of a platform, as `ToString()` prints it.
pub fn enum_name(value: Platform) -> &'static str {
    match value {
        Platform::Ps3 => "PS3",
        Platform::Ps4 => "PS4",
        Platform::Xbox360 => "XBOX360",
    }
}

/// The platform for `text`, or `None` when the text is empty, null, or not
/// one of the accepted texts.
pub fn parse(text: Option<&str>) -> Option<Platform> {
    let text = text?;
    if text.trim().is_empty() {
        return None;
    }

    // Keys are upper case; the comparison is invariant, so case variants all
    // reach the same case label.
    match text.trim().to_ascii_uppercase().as_str() {
        "PLAYSTATION 3"
        | "PLAYSTATION 3 (FAT)"
        | "PLAYSTATION 3 (SLIM)"
        | "PLAYSTATION 3 (SUPER SLIM)"
        | "PS3" => Some(Platform::Ps3),

        "PLAYSTATION 4" | "PLAYSTATION 4 (ALL MODELS)" | "PS4" => Some(Platform::Ps4),

        "XBOX 360"
        | "XBOX 360 (FAT/WHITE)"
        | "XBOX 360 ELITE (FAT/BLACK)"
        | "XBOX 360 S (SLIM)"
        | "XBOX 360 E (SLIM E)"
        | "XBOX360"
        | "XBOX" => Some(Platform::Xbox360),

        _ => None,
    }
}
