//! Console/platform enums (port of `src/Arisen Studio/Enums/Enums.cs`).
//!
//! The settings file serializes enums as **integers** (Newtonsoft default),
//! so every enum carries its exact C# discriminator values.

use serde::{Deserialize, Serialize};

macro_rules! int_enum_serde {
    ($name:ty) => {
        impl Serialize for $name {
            fn serialize<S: serde::Serializer>(&self, serializer: S) -> Result<S::Ok, S::Error> {
                serializer.serialize_i32(*self as i32)
            }
        }

        impl<'de> Deserialize<'de> for $name {
            fn deserialize<D: serde::Deserializer<'de>>(deserializer: D) -> Result<Self, D::Error> {
                let value = i32::deserialize(deserializer)?;
                <$name>::from_discriminator(value).ok_or_else(|| {
                    serde::de::Error::custom(format!("unknown discriminator {value}"))
                })
            }
        }
    };
}

/// Port of `ArisenStudio.Platform` — values are the C# enum discriminators
/// (`PS3 = 0`, `PS4 = 1`, `XBOX360 = 2`). The settings file serializes these
/// as integers.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
#[repr(i32)]
pub enum Platform {
    Ps3 = 0,
    Ps4 = 1,
    Xbox360 = 2,
}

int_enum_serde!(Platform);

impl Platform {
    /// Stable integer used in the settings file (serde with these literals).
    pub fn from_discriminator(value: i32) -> Option<Self> {
        match value {
            0 => Some(Platform::Ps3),
            1 => Some(Platform::Ps4),
            2 => Some(Platform::Xbox360),
            _ => None,
        }
    }
}

/// Port of `ArisenStudio.PlatformType` (`PS3Fat = 0` … `Xbox360SlimE = 7`).
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
#[repr(i32)]
pub enum PlatformType {
    PlayStation3Fat = 0,
    PlayStation3Slim = 1,
    PlayStation3SuperSlim = 2,
    PlayStation4 = 3,
    Xbox360FatWhite = 4,
    Xbox360EliteFatBlack = 5,
    Xbox360Slim = 6,
    Xbox360SlimE = 7,
}

int_enum_serde!(PlatformType);

impl PlatformType {
    pub fn from_discriminator(value: i32) -> Option<Self> {
        Some(match value {
            0 => PlatformType::PlayStation3Fat,
            1 => PlatformType::PlayStation3Slim,
            2 => PlatformType::PlayStation3SuperSlim,
            3 => PlatformType::PlayStation4,
            4 => PlatformType::Xbox360FatWhite,
            5 => PlatformType::Xbox360EliteFatBlack,
            6 => PlatformType::Xbox360Slim,
            7 => PlatformType::Xbox360SlimE,
            _ => return None,
        })
    }
}

/// Port of `ArisenStudio.CategoryType` — the full settings-file enum
/// (`Game = 0` … `GameSave = 4`). The database `CategoryItem` switch only ever
/// produces the first four; see [`crate::models::CategoryType`].
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
#[repr(i32)]
pub enum SettingsCategoryType {
    Game = 0,
    Homebrew = 1,
    Resource = 2,
    Package = 3,
    GameSave = 4,
}

int_enum_serde!(SettingsCategoryType);

impl SettingsCategoryType {
    pub fn from_discriminator(value: i32) -> Option<Self> {
        Some(match value {
            0 => SettingsCategoryType::Game,
            1 => SettingsCategoryType::Homebrew,
            2 => SettingsCategoryType::Resource,
            3 => SettingsCategoryType::Package,
            4 => SettingsCategoryType::GameSave,
            _ => return None,
        })
    }
}

/// Port of `ArisenStudio.TrainerType` (the settings-side discriminator form;
/// the database files carry it as a string, see `models::TrainerItem`).
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
#[repr(i32)]
pub enum TrainerTypeDiscriminator {
    Aurora = 0,
    Xbdm = 1,
}

impl TrainerTypeDiscriminator {
    pub fn from_discriminator(value: i32) -> Option<Self> {
        Some(match value {
            0 => TrainerTypeDiscriminator::Aurora,
            1 => TrainerTypeDiscriminator::Xbdm,
            _ => return None,
        })
    }
}

int_enum_serde!(TrainerTypeDiscriminator);

#[cfg(test)]
mod discriminators {
    use super::*;

    /// The real settings file on the-thinker uses Platform: 2 (Xbox 360) and
    /// PlatformType: 4 (Xbox 360 Fat/White) — these must decode exactly.
    #[test]
    fn real_settings_values_decode() {
        assert_eq!(Platform::from_discriminator(2), Some(Platform::Xbox360));
        assert_eq!(
            PlatformType::from_discriminator(4),
            Some(PlatformType::Xbox360FatWhite)
        );
        assert_eq!(
            SettingsCategoryType::from_discriminator(4),
            Some(SettingsCategoryType::GameSave)
        );
    }
}
