//! Xbox 360 Dashlaunch `launch.ini` round-trip parser, editor, and XBDM sync
//! (PLAN.md §9.2 — unlocks TODO.MD §2 `DashlaunchEditor` and preserves
//! `LaunchIniRoundTripChecks` comment/order fidelity).

use std::sync::atomic::AtomicBool;

use anyhow::Result;
use moddeck_core::console_service::ConsoleFileService;

use super::xbdm::XbdmClient;

pub const DEFAULT_LAUNCH_INI_PATH: &str = r"Hdd1:\launch.ini";

#[derive(Debug, Clone, PartialEq, Eq)]
enum LineKind {
    BlankOrComment(String),
    Section {
        raw: String,
        name: String,
    },
    Entry {
        section: String,
        key: String,
        value: String,
    },
}

/// Lossless round-trip editor for Xbox 360 Dashlaunch `launch.ini`.
#[derive(Debug, Clone, Default)]
pub struct LaunchIni {
    lines: Vec<LineKind>,
}

impl LaunchIni {
    pub fn parse(text: &str) -> Self {
        let mut lines = Vec::new();
        let mut current_section = String::new();
        for raw_line in text.lines() {
            let trimmed = raw_line.trim();
            if trimmed.is_empty() || trimmed.starts_with(';') || trimmed.starts_with('#') {
                lines.push(LineKind::BlankOrComment(raw_line.to_string()));
            } else if trimmed.starts_with('[') && trimmed.ends_with(']') {
                let name = trimmed[1..trimmed.len() - 1].trim().to_string();
                current_section = name.clone();
                lines.push(LineKind::Section {
                    raw: raw_line.to_string(),
                    name,
                });
            } else if let Some((k, v)) = raw_line.split_once('=') {
                lines.push(LineKind::Entry {
                    section: current_section.clone(),
                    key: k.trim().to_string(),
                    value: v.trim().to_string(),
                });
            } else {
                lines.push(LineKind::BlankOrComment(raw_line.to_string()));
            }
        }
        Self { lines }
    }

    pub fn get(&self, section: &str, key: &str) -> Option<&str> {
        for line in &self.lines {
            if let LineKind::Entry {
                section: s,
                key: k,
                value: v,
            } = line
                && s.eq_ignore_ascii_case(section)
                && k.eq_ignore_ascii_case(key)
            {
                return Some(v.as_str());
            }
        }
        None
    }

    pub fn set(&mut self, section: &str, key: &str, value: impl Into<String>) {
        let value = value.into();
        for line in &mut self.lines {
            if let LineKind::Entry {
                section: s,
                key: k,
                value: v,
            } = line
                && s.eq_ignore_ascii_case(section)
                && k.eq_ignore_ascii_case(key)
            {
                *v = value;
                return;
            }
        }

        // Insert right after the matching section's last entry if the section exists.
        let mut insert_at = None;
        let mut in_section = false;
        for (idx, line) in self.lines.iter().enumerate() {
            match line {
                LineKind::Section { name, .. } => {
                    if in_section {
                        break;
                    }
                    if name.eq_ignore_ascii_case(section) {
                        in_section = true;
                        insert_at = Some(idx + 1);
                    }
                }
                LineKind::Entry { .. } if in_section => {
                    insert_at = Some(idx + 1);
                }
                _ => {}
            }
        }

        let entry = LineKind::Entry {
            section: section.to_string(),
            key: key.to_string(),
            value,
        };
        if let Some(pos) = insert_at {
            self.lines.insert(pos, entry);
        } else {
            if !self.lines.is_empty() {
                self.lines.push(LineKind::BlankOrComment(String::new()));
            }
            self.lines.push(LineKind::Section {
                raw: format!("[{section}]"),
                name: section.to_string(),
            });
            self.lines.push(entry);
        }
    }

    pub fn plugins(&self) -> Vec<(String, String)> {
        (1..=5)
            .map(|i| {
                let key = format!("plugin{i}");
                let val = self.get("Plugins", &key).unwrap_or("").to_string();
                (key, val)
            })
            .collect()
    }

    pub fn serialize(&self) -> String {
        let mut out = Vec::with_capacity(self.lines.len());
        for line in &self.lines {
            match line {
                LineKind::BlankOrComment(raw) => out.push(raw.clone()),
                LineKind::Section { raw, .. } => out.push(raw.clone()),
                LineKind::Entry { key, value, .. } => out.push(format!("{key} = {value}")),
            }
        }
        out.join("\r\n")
    }

    /// Reads `Hdd1:\launch.ini` from an Xbox 360 over XBDM.
    pub fn read_from_console(xbdm: &mut XbdmClient, remote_path: &str) -> Result<Self> {
        let tmp = std::env::temp_dir().join(format!("moddeck-launch-{}.ini", std::process::id()));
        let cancel = AtomicBool::new(false);
        xbdm.download_file(remote_path, &tmp, &cancel, &mut |_| {})?;
        let text = std::fs::read_to_string(&tmp)?;
        let _ = std::fs::remove_file(&tmp);
        Ok(Self::parse(&text))
    }

    /// Writes `launch.ini` back to an Xbox 360 over XBDM.
    pub fn write_to_console(&self, xbdm: &mut XbdmClient, remote_path: &str) -> Result<()> {
        let tmp =
            std::env::temp_dir().join(format!("moddeck-launch-out-{}.ini", std::process::id()));
        std::fs::write(&tmp, self.serialize())?;
        let cancel = AtomicBool::new(false);
        let res = xbdm.upload_file(&tmp, remote_path, &cancel, &mut |_| {});
        let _ = std::fs::remove_file(&tmp);
        res.map(|_| ())
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn round_trips_launch_ini_preserving_comments_and_updating_plugins() {
        let sample = "; Dashlaunch config\r\n[Paths]\r\nDefault = Hdd1:\\Aurora\\Aurora.xex\r\n[Plugins]\r\nplugin1 = Hdd1:\\xbdm.xex\r\nplugin2 = \r\n[Settings]\r\nnoupdater = true\r\n";
        let mut ini = LaunchIni::parse(sample);
        assert_eq!(
            ini.get("Paths", "Default"),
            Some(r"Hdd1:\Aurora\Aurora.xex")
        );
        assert_eq!(ini.get("Plugins", "plugin1"), Some(r"Hdd1:\xbdm.xex"));

        ini.set("Plugins", "plugin2", r"Hdd1:\JRPC2.xex");
        ini.set("Settings", "liveblock", "true");

        let rendered = ini.serialize();
        assert!(rendered.contains("; Dashlaunch config"));
        assert!(rendered.contains("plugin2 = Hdd1:\\JRPC2.xex"));
        assert!(rendered.contains("liveblock = true"));
    }
}
