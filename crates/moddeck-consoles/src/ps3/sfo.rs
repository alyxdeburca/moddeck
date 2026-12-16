//! Binary `PARAM.SFO` reader for PlayStation 3 / PS4 game metadata
//! (PLAN.md §9.1 — parity with `ParamSfoReader`).
//!
//! Format specification:
//! - Magic: `0x00 'P' 'S' 'F'` (`\0PSF`)
//! - Version: little-endian `u32` (typically `0x00000101`)
//! - `key_table_start`: `u32`
//! - `data_table_start`: `u32`
//! - `tables_entries`: `u32`
//! - Index table: `tables_entries` × 16-byte entries:
//!   - `key_offset`: `u16`
//!   - `data_fmt`: `u16` (`0x0004` UTF-8 non-null, `0x0204` UTF-8 null-terminated, `0x0404` u32)
//!   - `data_len`: `u32`
//!   - `data_max_len`: `u32`
//!   - `data_offset`: `u32`

use std::collections::BTreeMap;
use std::path::Path;

use anyhow::{Context, Result, bail};

const SFO_MAGIC: &[u8; 4] = b"\0PSF";
const MAX_SFO_ENTRIES: usize = 4096;
/// Upper bound for a single NUL-terminated key, keeping key parsing O(table)
/// instead of O(file) even for hostile layouts.
const MAX_SFO_KEY_BYTES: usize = 1024;

/// Value stored in a `PARAM.SFO` entry.
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum SfoValue {
    Utf8(String),
    Int(u32),
    Raw(Vec<u8>),
}

/// Parsed `PARAM.SFO` table.
#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct ParamSfo {
    pub version: u32,
    pub entries: BTreeMap<String, SfoValue>,
}

impl ParamSfo {
    pub fn from_file(path: &Path) -> Result<Self> {
        let bytes = std::fs::read(path)
            .with_context(|| format!("reading PARAM.SFO from {}", path.display()))?;
        Self::parse(&bytes)
    }

    pub fn parse(bytes: &[u8]) -> Result<Self> {
        if bytes.len() < 20 {
            bail!("PARAM.SFO truncated ({} bytes)", bytes.len());
        }
        if &bytes[0..4] != SFO_MAGIC {
            bail!("invalid PARAM.SFO magic: {:?}", &bytes[0..4]);
        }

        let version = read_u32_le(bytes, 4)?;
        let key_table_start = read_u32_le(bytes, 8)? as usize;
        let data_table_start = read_u32_le(bytes, 12)? as usize;
        let count = read_u32_le(bytes, 16)? as usize;

        if count > MAX_SFO_ENTRIES {
            bail!("PARAM.SFO entry count {count} exceeds safety cap {MAX_SFO_ENTRIES}");
        }
        let index_end = 20usize
            .checked_add(count.saturating_mul(16))
            .ok_or_else(|| anyhow::anyhow!("PARAM.SFO index overflow"))?;
        if index_end > bytes.len()
            || key_table_start > bytes.len()
            || data_table_start > bytes.len()
        {
            bail!("PARAM.SFO header offsets exceed buffer length");
        }
        // Table regions must be laid out in order: header+index, key table, data
        // table. This also bounds the key scan below to the key-table region,
        // preventing keys from running to end-of-file (memory-amplification DoS).
        if key_table_start < index_end || data_table_start < key_table_start {
            bail!("PARAM.SFO table regions overlap or are out of order");
        }

        let mut entries = BTreeMap::new();
        for i in 0..count {
            let base = 20 + i * 16;
            let key_offset = read_u16_le(bytes, base)? as usize;
            let data_fmt = read_u16_le(bytes, base + 2)?;
            let data_len = read_u32_le(bytes, base + 4)? as usize;
            let _data_max_len = read_u32_le(bytes, base + 8)? as usize;
            let data_offset = read_u32_le(bytes, base + 12)? as usize;

            let key_pos = key_table_start
                .checked_add(key_offset)
                .ok_or_else(|| anyhow::anyhow!("SFO key offset overflow"))?;
            if key_pos >= data_table_start {
                bail!("SFO key offset beyond the key table");
            }
            // Keys are NUL-terminated within the key table (before the data table).
            let key_slice = &bytes[key_pos..data_table_start];
            let nul = key_slice.iter().position(|&b| b == 0).ok_or_else(|| {
                anyhow::anyhow!("SFO key is not NUL-terminated within the key table")
            })?;
            if nul > MAX_SFO_KEY_BYTES {
                bail!("SFO key exceeds the {MAX_SFO_KEY_BYTES}-byte cap");
            }
            let key = String::from_utf8_lossy(&key_slice[..nul]).into_owned();

            let data_pos = data_table_start
                .checked_add(data_offset)
                .ok_or_else(|| anyhow::anyhow!("SFO data offset overflow"))?;
            let data_end = data_pos
                .checked_add(data_len)
                .ok_or_else(|| anyhow::anyhow!("SFO data length overflow"))?;
            if data_end > bytes.len() {
                bail!("SFO data slice for key {key:?} exceeds buffer");
            }
            let raw = &bytes[data_pos..data_end];

            let value = match data_fmt {
                0x0004 | 0x0204 => {
                    let trimmed = match raw.iter().position(|&b| b == 0) {
                        Some(pos) => &raw[..pos],
                        None => raw,
                    };
                    SfoValue::Utf8(String::from_utf8_lossy(trimmed).into_owned())
                }
                0x0404 if raw.len() >= 4 => SfoValue::Int(read_u32_le(raw, 0)?),
                _ => SfoValue::Raw(raw.to_vec()),
            };
            entries.insert(key, value);
        }

        Ok(Self { version, entries })
    }

    pub fn get_str(&self, key: &str) -> Option<&str> {
        match self.entries.get(key) {
            Some(SfoValue::Utf8(s)) => Some(s.as_str()),
            _ => None,
        }
    }

    pub fn get_u32(&self, key: &str) -> Option<u32> {
        match self.entries.get(key) {
            Some(SfoValue::Int(v)) => Some(*v),
            _ => None,
        }
    }

    pub fn title_id(&self) -> Option<&str> {
        self.get_str("TITLE_ID")
    }

    pub fn title(&self) -> Option<&str> {
        self.get_str("TITLE")
    }

    pub fn app_ver(&self) -> Option<&str> {
        self.get_str("APP_VER").or_else(|| self.get_str("VERSION"))
    }

    pub fn category(&self) -> Option<&str> {
        self.get_str("CATEGORY")
    }

    /// Serializes a `ParamSfo` back into valid binary PSF format (useful for
    /// tests and synthetic fixture generation).
    pub fn to_bytes(&self) -> Vec<u8> {
        let mut keys_buf = Vec::new();
        let mut data_buf = Vec::new();
        let mut index = Vec::with_capacity(self.entries.len());

        for (k, v) in &self.entries {
            let key_offset = keys_buf.len() as u16;
            keys_buf.extend_from_slice(k.as_bytes());
            keys_buf.push(0);

            let data_offset = data_buf.len() as u32;
            let (fmt, len, max_len): (u16, u32, u32) = match v {
                SfoValue::Utf8(s) => {
                    let mut b = s.as_bytes().to_vec();
                    b.push(0);
                    let l = b.len() as u32;
                    let padded = (l + 3) & !3;
                    b.resize(padded as usize, 0);
                    data_buf.extend_from_slice(&b);
                    (0x0204, l, padded)
                }
                SfoValue::Int(n) => {
                    data_buf.extend_from_slice(&n.to_le_bytes());
                    (0x0404, 4, 4)
                }
                SfoValue::Raw(raw) => {
                    let l = raw.len() as u32;
                    let padded = (l + 3) & !3;
                    data_buf.extend_from_slice(raw);
                    data_buf.resize(data_buf.len() + (padded - l) as usize, 0);
                    (0x0004, l, padded)
                }
            };
            index.push((key_offset, fmt, len, max_len, data_offset));
        }

        // Align key table to 4 bytes.
        while keys_buf.len() % 4 != 0 {
            keys_buf.push(0);
        }

        let key_table_start = (20 + index.len() * 16) as u32;
        let data_table_start = key_table_start + keys_buf.len() as u32;

        let mut out = Vec::with_capacity(data_table_start as usize + data_buf.len());
        out.extend_from_slice(SFO_MAGIC);
        out.extend_from_slice(&self.version.to_le_bytes());
        out.extend_from_slice(&key_table_start.to_le_bytes());
        out.extend_from_slice(&data_table_start.to_le_bytes());
        out.extend_from_slice(&(index.len() as u32).to_le_bytes());

        for (ko, fmt, len, max_len, doff) in index {
            out.extend_from_slice(&ko.to_le_bytes());
            out.extend_from_slice(&fmt.to_le_bytes());
            out.extend_from_slice(&len.to_le_bytes());
            out.extend_from_slice(&max_len.to_le_bytes());
            out.extend_from_slice(&doff.to_le_bytes());
        }
        out.extend_from_slice(&keys_buf);
        out.extend_from_slice(&data_buf);
        out
    }
}

fn read_u16_le(bytes: &[u8], offset: usize) -> Result<u16> {
    let slice: [u8; 2] = bytes
        .get(
            offset
                ..offset
                    .checked_add(2)
                    .ok_or_else(|| anyhow::anyhow!("unexpected EOF reading u16 at {offset}"))?,
        )
        .ok_or_else(|| anyhow::anyhow!("unexpected EOF reading u16 at {offset}"))?
        .try_into()?;
    Ok(u16::from_le_bytes(slice))
}

fn read_u32_le(bytes: &[u8], offset: usize) -> Result<u32> {
    let slice: [u8; 4] = bytes
        .get(
            offset
                ..offset
                    .checked_add(4)
                    .ok_or_else(|| anyhow::anyhow!("unexpected EOF reading u32 at {offset}"))?,
        )
        .ok_or_else(|| anyhow::anyhow!("unexpected EOF reading u32 at {offset}"))?
        .try_into()?;
    Ok(u32::from_le_bytes(slice))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn round_trips_valid_param_sfo() {
        let mut sfo = ParamSfo {
            version: 0x0000_0101,
            entries: BTreeMap::new(),
        };
        sfo.entries
            .insert("TITLE_ID".into(), SfoValue::Utf8("BLUS30377".into()));
        sfo.entries.insert(
            "TITLE".into(),
            SfoValue::Utf8("Call of Duty: Modern Warfare 2".into()),
        );
        sfo.entries
            .insert("APP_VER".into(), SfoValue::Utf8("01.14".into()));
        sfo.entries
            .insert("CATEGORY".into(), SfoValue::Utf8("DG".into()));
        sfo.entries
            .insert("PARENTAL_LEVEL".into(), SfoValue::Int(9));

        let bytes = sfo.to_bytes();
        let parsed = ParamSfo::parse(&bytes).unwrap();
        assert_eq!(parsed.title_id(), Some("BLUS30377"));
        assert_eq!(parsed.title(), Some("Call of Duty: Modern Warfare 2"));
        assert_eq!(parsed.app_ver(), Some("01.14"));
        assert_eq!(parsed.category(), Some("DG"));
        assert_eq!(parsed.get_u32("PARENTAL_LEVEL"), Some(9));
    }

    #[test]
    fn rejects_bad_magic_and_truncated_input() {
        assert!(ParamSfo::parse(b"NOT_SFO").is_err());
        assert!(ParamSfo::parse(b"\0PSF1234567890123456").is_err());
    }

    /// header(20) + one 16-byte index entry + trailing bytes.
    fn minimal_sfo_bytes(
        count: u32,
        key_table_start: u32,
        data_table_start: u32,
        tail: &[u8],
    ) -> Vec<u8> {
        let mut bytes = Vec::new();
        bytes.extend_from_slice(SFO_MAGIC);
        bytes.extend_from_slice(&0x0000_0101u32.to_le_bytes());
        bytes.extend_from_slice(&key_table_start.to_le_bytes());
        bytes.extend_from_slice(&data_table_start.to_le_bytes());
        bytes.extend_from_slice(&count.to_le_bytes());
        // index entry: key_offset 0, fmt 0x0204, data_len 4, max 4, offset 0
        bytes.extend_from_slice(&0u16.to_le_bytes());
        bytes.extend_from_slice(&0x0204u16.to_le_bytes());
        bytes.extend_from_slice(&4u32.to_le_bytes());
        bytes.extend_from_slice(&4u32.to_le_bytes());
        bytes.extend_from_slice(&0u32.to_le_bytes());
        bytes.extend_from_slice(tail);
        bytes
    }

    #[test]
    fn rejects_keys_running_past_the_key_table() {
        // No NUL anywhere between the key table and end of file: the key scan
        // must refuse instead of consuming the whole file (× 4096 entries).
        let tail = b"UNTERMINATED-KEY-BYTES-NO-NUL";
        let bytes = minimal_sfo_bytes(1, 36, (20 + 16 + tail.len()) as u32, tail);
        let err = ParamSfo::parse(&bytes).unwrap_err().to_string();
        assert!(err.contains("NUL-terminated"), "got: {err}");
    }

    #[test]
    fn rejects_out_of_order_table_regions() {
        // data_table_start < key_table_start is not a valid SFO layout.
        let bytes = minimal_sfo_bytes(1, 60, 36, &[0u8; 60]);
        let err = ParamSfo::parse(&bytes).unwrap_err().to_string();
        assert!(err.contains("out of order"), "got: {err}");
    }
}
