//! Rust translation of `Tests/SelfCheck/PlatformTextChecks.cs` — offline
//! checks for [`moddeck_core::platform_text::parse`]: exact text, case
//! variants, the Xbox360 spelling, empty, null, garbage, the eight
//! profile-combo texts, and each of the three enum values round-tripping.

use moddeck_core::enums::Platform;
use moddeck_core::platform_text::{self, PLATFORM_DESCRIPTIONS, PLATFORM_VALUES};

/// `PlatformTextChecks.Expect`: `Parse("<text>")` must give exactly
/// `expected`.
fn expect(text: Option<&str>, expected: Option<Platform>) {
    assert_eq!(platform_text::parse(text), expected, "Parse({text:?})");
}

// PlatformText.Parse.Exact
#[test]
fn parse_exact() {
    expect(Some("PlayStation 3"), Some(Platform::Ps3));
    expect(Some("PlayStation 4"), Some(Platform::Ps4));
    expect(Some("Xbox 360"), Some(Platform::Xbox360));
    expect(Some("PS3"), Some(Platform::Ps3));
    expect(Some("PS4"), Some(Platform::Ps4));
    expect(Some("XBOX360"), Some(Platform::Xbox360));
    expect(Some("XBOX"), Some(Platform::Xbox360));
}

// PlatformText.Parse.CaseVariants
#[test]
fn parse_case_variants() {
    expect(Some("playstation 3"), Some(Platform::Ps3));
    expect(Some("PLAYSTATION 4"), Some(Platform::Ps4));
    expect(Some("xbox 360"), Some(Platform::Xbox360));
    expect(Some("ps3"), Some(Platform::Ps3));
    expect(Some("ps4"), Some(Platform::Ps4));
    expect(Some("xbox"), Some(Platform::Xbox360));
    expect(Some("  PS4  "), Some(Platform::Ps4));
    expect(Some("\tXbox 360\n"), Some(Platform::Xbox360));
}

// PlatformText.Parse.Xbox360Spelling
#[test]
fn parse_xbox360_spelling() {
    // The enum name in any case, with no space: must reach XBOX360, not fall
    // through to null.
    expect(Some("Xbox360"), Some(Platform::Xbox360));
    expect(Some("xbox360"), Some(Platform::Xbox360));
    expect(Some("XBOX360"), Some(Platform::Xbox360));
}

// PlatformText.Parse.ComboTexts
#[test]
fn parse_combo_texts() {
    // The eight texts of the NewProfileDialog platform combo
    // (port NewProfileDialog.cs:79-86).
    expect(Some("PlayStation 3 (Fat)"), Some(Platform::Ps3));
    expect(Some("PlayStation 3 (Slim)"), Some(Platform::Ps3));
    expect(Some("PlayStation 3 (Super Slim)"), Some(Platform::Ps3));
    expect(Some("PlayStation 4 (All Models)"), Some(Platform::Ps4));
    expect(Some("Xbox 360 (Fat/White)"), Some(Platform::Xbox360));
    expect(Some("Xbox 360 Elite (Fat/Black)"), Some(Platform::Xbox360));
    expect(Some("Xbox 360 S (Slim)"), Some(Platform::Xbox360));
    expect(Some("Xbox 360 E (Slim E)"), Some(Platform::Xbox360));
}

// PlatformText.Parse.Empty
#[test]
fn parse_empty() {
    expect(Some(""), None);
    expect(Some("   "), None);
}

// PlatformText.Parse.Null
#[test]
fn parse_null() {
    expect(None, None);
}

// PlatformText.Parse.Garbage
#[test]
fn parse_garbage() {
    expect(Some("PS5"), None);
    expect(Some("PS"), None);
    expect(Some("PS 3"), None);
    expect(Some("PlayStation"), None);
    expect(Some("Xbox"), Some(Platform::Xbox360));
    expect(Some("Xbox 360 X"), None);
    expect(Some("Wii"), None);
    expect(Some("3"), None);
    expect(Some("PS3;PS4"), None);
}

// PlatformText.Parse.RoundTrip
#[test]
fn parse_round_trip() {
    // Each enum value parses back from its name and from its description.
    for (value, description) in PLATFORM_VALUES.iter().zip(PLATFORM_DESCRIPTIONS) {
        expect(Some(platform_text::enum_name(*value)), Some(*value));
        expect(Some(description), Some(*value));
    }
}

// PlatformText.Enum.ThreeValues
#[test]
fn enum_has_three_values() {
    // If a value is added, the mapping above and the description table must
    // be updated with it.
    assert_eq!(PLATFORM_VALUES.len(), 3, "Platform value count");
    for (index, value) in PLATFORM_VALUES.iter().enumerate() {
        assert_eq!(
            Platform::from_discriminator(index as i32),
            Some(*value),
            "the C# enum discriminators are PS3 = 0, PS4 = 1, XBOX360 = 2"
        );
    }
    assert!(
        Platform::from_discriminator(3).is_none(),
        "no fourth Platform value"
    );
}
