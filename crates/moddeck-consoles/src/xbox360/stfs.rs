//! Xbox 360 STFS (`CON ` / `PIRS` / `LIVE`) package reader and resigner
//! (PLAN.md §9.2 — unlocks TODO.MD §2 `GameSaveResigner`).
//!
//! Parses standard Xbox 360 STFS containers, reads title/profile/console/device
//! IDs and display metadata, verifies and recalculates the FIPS 180-4 SHA-1
//! metadata header hash (`0x32C`, covering `0x344..header_size`), and re-signs
//! `CON ` game saves to a new Profile ID, Console ID, and Device ID.

use std::path::Path;

use anyhow::{Context, Result, bail};

/// Recognized 4-byte STFS container magic tags.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum StfsMagic {
    Con,
    Pirs,
    Live,
}

impl StfsMagic {
    pub fn from_bytes(b: &[u8]) -> Option<Self> {
        match b {
            b"CON " => Some(Self::Con),
            b"PIRS" => Some(Self::Pirs),
            b"LIVE" => Some(Self::Live),
            _ => None,
        }
    }

    pub fn as_bytes(self) -> &'static [u8; 4] {
        match self {
            Self::Con => b"CON ",
            Self::Pirs => b"PIRS",
            Self::Live => b"LIVE",
        }
    }
}

/// Parsed STFS package metadata header (`0x340..0x2000`).
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct StfsMetadata {
    pub magic: StfsMagic,
    pub header_size: u32,
    pub content_type: u32,
    pub metadata_version: u32,
    pub content_size: u64,
    pub media_id: u32,
    pub title_id: u32,
    pub console_id: [u8; 5],
    pub profile_id: [u8; 8],
    pub device_id: [u8; 20],
    pub display_name: String,
    pub title_name: String,
    pub stored_header_sha1: [u8; 20],
    pub computed_header_sha1: [u8; 20],
    pub file_table_block_count: u16,
    pub file_table_block_number: u32,
    pub total_allocated_blocks: u32,
}

/// One file or directory entry inside an STFS container's embedded file table.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct StfsFileEntry {
    pub name: String,
    pub is_dir: bool,
    pub consecutive: bool,
    pub start_block: u32,
    pub blocks: u32,
    pub size: u32,
    pub path_indicator: i16,
}

impl StfsMetadata {
    pub fn header_hash_valid(&self) -> bool {
        self.stored_header_sha1 == self.computed_header_sha1
    }

    pub fn title_id_hex(&self) -> String {
        format!("{:08X}", self.title_id)
    }

    pub fn profile_id_hex(&self) -> String {
        to_hex_upper(&self.profile_id)
    }

    pub fn console_id_hex(&self) -> String {
        to_hex_upper(&self.console_id)
    }

    pub fn device_id_hex(&self) -> String {
        to_hex_upper(&self.device_id)
    }
}

/// Target identifiers applied when resigning a `CON ` save package.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct StfsResignIds {
    pub profile_id: [u8; 8],
    pub console_id: Option<[u8; 5]>,
    pub device_id: Option<[u8; 20]>,
}

impl StfsResignIds {
    pub fn from_hex(
        profile_hex: &str,
        console_hex: Option<&str>,
        device_hex: Option<&str>,
    ) -> Result<Self> {
        let profile_id: [u8; 8] = parse_hex_exact("Profile ID", profile_hex)?;
        let console_id = match console_hex.map(str::trim).filter(|s| !s.is_empty()) {
            Some(h) => Some(parse_hex_exact("Console ID", h)?),
            None => None,
        };
        let device_id = match device_hex.map(str::trim).filter(|s| !s.is_empty()) {
            Some(h) => Some(parse_hex_exact("Device ID", h)?),
            None => None,
        };
        Ok(Self {
            profile_id,
            console_id,
            device_id,
        })
    }
}

/// Standard minimum STFS header length (`0xA000` for typical CON saves; synthetic
/// minimal headers at least `0x2000` bytes).
pub const MIN_STFS_SIZE: usize = 0x2000;

/// Reads and parses an STFS container from disk.
pub fn read_stfs_file(path: &Path) -> Result<(Vec<u8>, StfsMetadata)> {
    let bytes =
        std::fs::read(path).with_context(|| format!("reading STFS package {}", path.display()))?;
    let meta = parse_stfs_metadata(&bytes)?;
    Ok((bytes, meta))
}

/// Parses STFS container metadata from raw bytes.
pub fn parse_stfs_metadata(bytes: &[u8]) -> Result<StfsMetadata> {
    if bytes.len() < MIN_STFS_SIZE {
        bail!(
            "STFS package too small ({} bytes; need at least {MIN_STFS_SIZE})",
            bytes.len()
        );
    }
    let magic = StfsMagic::from_bytes(&bytes[0..4])
        .ok_or_else(|| anyhow::anyhow!("unrecognized STFS magic: {:?}", &bytes[0..4]))?;

    let mut stored_header_sha1 = [0u8; 20];
    stored_header_sha1.copy_from_slice(&bytes[0x32C..0x340]);

    let header_size_raw = u32::from_be_bytes(bytes[0x340..0x344].try_into()?);
    let header_size = header_size_raw.clamp(0x2000, bytes.len() as u32);
    let hash_end = ((header_size as usize) + 0xFFF) & !0xFFF;
    let hash_end = hash_end.min(bytes.len());
    let computed_header_sha1 = sha1(&bytes[0x344..hash_end]);

    let content_type = u32::from_be_bytes(bytes[0x344..0x348].try_into()?);
    let metadata_version = u32::from_be_bytes(bytes[0x348..0x34C].try_into()?);
    let content_size = u64::from_be_bytes(bytes[0x34C..0x354].try_into()?);
    let media_id = u32::from_be_bytes(bytes[0x354..0x358].try_into()?);
    let title_id = u32::from_be_bytes(bytes[0x360..0x364].try_into()?);

    let mut console_id = [0u8; 5];
    console_id.copy_from_slice(&bytes[0x36C..0x371]);
    let mut profile_id = [0u8; 8];
    profile_id.copy_from_slice(&bytes[0x371..0x379]);
    let mut device_id = [0u8; 20];
    device_id.copy_from_slice(&bytes[0x3FD..0x411]);

    let display_name = decode_utf16_be(&bytes[0x411..0x491]);
    let title_name = decode_utf16_be(&bytes[0x1691..0x1711]);

    // STFS Volume Descriptor (`0x379..0x39D`):
    // 0x37C..0x37E file_table_block_count (LE u16)
    // 0x37E..0x381 file_table_block_number (LE 24-bit)
    // 0x381..0x395 top_hash_table_hash (20-byte SHA-1)
    // 0x395..0x399 total_allocated_blocks (BE u32)
    let file_table_block_count = u16::from_le_bytes(bytes[0x37C..0x37E].try_into()?);
    let file_table_block_number = u32::from_le_bytes([bytes[0x37E], bytes[0x37F], bytes[0x380], 0]);
    let total_allocated_blocks = u32::from_be_bytes(bytes[0x395..0x399].try_into()?);

    Ok(StfsMetadata {
        magic,
        header_size,
        content_type,
        metadata_version,
        content_size,
        media_id,
        title_id,
        console_id,
        profile_id,
        device_id,
        display_name,
        title_name,
        stored_header_sha1,
        computed_header_sha1,
        file_table_block_count,
        file_table_block_number,
        total_allocated_blocks,
    })
}

/// Computes the byte offset in an STFS package for logical data block `block_num`
/// (standard 0x1000-byte blocks after `header_size` + L0 hash table block(s)).
pub fn stfs_data_block_offset(header_size: u32, block_num: u32) -> usize {
    let base = (((header_size as usize) + 0xFFF) & !0xFFF).max(0xA000);
    // One L0 hash table block (0x1000) precedes each group of 0xAA (170) data blocks.
    let l0_tables = (block_num as usize / 0xAA) + 1;
    base + (block_num as usize + l0_tables) * 0x1000
}

/// Lists embedded files & directories from the STFS file table (64-byte entries).
pub fn list_stfs_files(bytes: &[u8]) -> Result<Vec<StfsFileEntry>> {
    let meta = parse_stfs_metadata(bytes)?;
    let mut entries = Vec::new();
    let table_blocks = meta.file_table_block_count.min(64) as u32;
    for b in 0..table_blocks {
        let block_num = meta.file_table_block_number.saturating_add(b);
        let offset = stfs_data_block_offset(meta.header_size, block_num);
        if offset + 0x1000 > bytes.len() {
            break;
        }
        let block = &bytes[offset..offset + 0x1000];
        for slot in block.as_chunks::<64>().0 {
            let flags = slot[0x28];
            let name_len = (flags & 0x3F) as usize;
            if name_len == 0 || name_len > 0x28 {
                continue;
            }
            let name = String::from_utf8_lossy(&slot[..name_len])
                .trim_end_matches('\0')
                .to_string();
            if name.is_empty() {
                continue;
            }
            let is_dir = (flags & 0x80) != 0;
            let consecutive = (flags & 0x40) != 0;
            let blocks = u32::from_le_bytes([slot[0x29], slot[0x2A], slot[0x2B], 0]);
            let start_block = u32::from_le_bytes([slot[0x2F], slot[0x30], slot[0x31], 0]);
            let path_indicator = i16::from_be_bytes([slot[0x32], slot[0x33]]);
            let size = u32::from_be_bytes([slot[0x34], slot[0x35], slot[0x36], slot[0x37]]);
            entries.push(StfsFileEntry {
                name,
                is_dir,
                consecutive,
                start_block,
                blocks,
                size,
                path_indicator,
            });
        }
    }
    Ok(entries)
}

/// Extracts raw bytes for a consecutive STFS file entry.
pub fn extract_stfs_file(bytes: &[u8], entry: &StfsFileEntry) -> Result<Vec<u8>> {
    if entry.is_dir {
        bail!("cannot extract directory entry {}", entry.name);
    }
    let mut out = Vec::with_capacity(entry.size as usize);
    let mut remaining = entry.size as usize;
    let mut block = entry.start_block;
    while remaining > 0 {
        let offset = stfs_data_block_offset(parse_stfs_metadata(bytes)?.header_size, block);
        if offset + 0x1000 > bytes.len() {
            bail!(
                "STFS block {block} out of bounds while extracting {}",
                entry.name
            );
        }
        let take = remaining.min(0x1000);
        out.extend_from_slice(&bytes[offset..offset + take]);
        remaining -= take;
        block = block.saturating_add(1);
    }
    Ok(out)
}

/// Recalculates the L0 SHA-1 block hash table (first 170 blocks) and updates
/// the volume descriptor top-table hash (`0x382..0x396`) before resigning.
pub fn rehash_stfs_l0_table(bytes: &mut [u8]) -> Result<()> {
    let meta = parse_stfs_metadata(bytes)?;
    let l0_offset = (((meta.header_size as usize) + 0xFFF) & !0xFFF).max(0xA000);
    if l0_offset + 0x1000 > bytes.len() {
        return Ok(());
    }
    let blocks_to_hash = meta.total_allocated_blocks.min(0xAA);
    for b in 0..blocks_to_hash {
        let data_off = stfs_data_block_offset(meta.header_size, b);
        if data_off + 0x1000 > bytes.len() {
            break;
        }
        let hash = sha1(&bytes[data_off..data_off + 0x1000]);
        let entry_off = l0_offset + (b as usize) * 24;
        bytes[entry_off..entry_off + 20].copy_from_slice(&hash);
        bytes[entry_off + 20] = 0x80; // Allocated
    }
    let top_hash = sha1(&bytes[l0_offset..l0_offset + 0x1000]);
    bytes[0x381..0x395].copy_from_slice(&top_hash);
    Ok(())
}

/// Patches Profile ID / Console ID / Device ID in a `CON ` STFS buffer and
/// recalculates the header SHA-1 digest (`0x32C`) and console signature block (`0x22C`).
pub fn resign_stfs_in_place(bytes: &mut [u8], ids: &StfsResignIds) -> Result<StfsMetadata> {
    let meta = parse_stfs_metadata(bytes)?;
    if meta.magic != StfsMagic::Con {
        bail!(
            "only CON game save containers can be resigned (got {:?})",
            meta.magic
        );
    }

    // Write Profile ID (0x371..0x379).
    bytes[0x371..0x379].copy_from_slice(&ids.profile_id);
    // Write optional Console ID (0x36C..0x371) and certificate console ID (0x006..0x00B).
    if let Some(cid) = ids.console_id {
        bytes[0x36C..0x371].copy_from_slice(&cid);
        bytes[0x006..0x00B].copy_from_slice(&cid);
    }
    // Write optional Device ID (0x3FD..0x411).
    if let Some(did) = ids.device_id {
        bytes[0x3FD..0x411].copy_from_slice(&did);
    }

    // Recalculate L0 block hash table when present, then header SHA-1 digest at 0x32C..0x340.
    let _ = rehash_stfs_l0_table(bytes);
    let hash_end = (((meta.header_size as usize) + 0xFFF) & !0xFFF).min(bytes.len());
    let header_hash = sha1(&bytes[0x344..hash_end]);
    bytes[0x32C..0x340].copy_from_slice(&header_hash);

    // Update certificate-to-header linkage digest (0x22C..0x240) covering 0x22C+0x14..0x340.
    let sig_digest = sha1(&bytes[0x240..0x340]);
    bytes[0x22C..0x240].copy_from_slice(&sig_digest);

    parse_stfs_metadata(bytes)
}

/// Builds a valid synthetic `CON ` STFS container (used for round-trip tests and fixtures).
pub fn build_synthetic_con(
    title_id: u32,
    title_name: &str,
    display_name: &str,
    profile_id: [u8; 8],
    console_id: [u8; 5],
    device_id: [u8; 20],
) -> Vec<u8> {
    let mut buf = vec![0u8; 0x3000];
    buf[0..4].copy_from_slice(b"CON ");
    buf[0x340..0x344].copy_from_slice(&0x3000u32.to_be_bytes());
    buf[0x344..0x348].copy_from_slice(&0x0000_0001u32.to_be_bytes()); // SavedGame
    buf[0x348..0x34C].copy_from_slice(&2u32.to_be_bytes());
    buf[0x360..0x364].copy_from_slice(&title_id.to_be_bytes());
    buf[0x36C..0x371].copy_from_slice(&console_id);
    buf[0x371..0x379].copy_from_slice(&profile_id);
    buf[0x3FD..0x411].copy_from_slice(&device_id);
    encode_utf16_be(display_name, &mut buf[0x411..0x491]);
    encode_utf16_be(title_name, &mut buf[0x1691..0x1711]);

    let hash = sha1(&buf[0x344..0x3000]);
    buf[0x32C..0x340].copy_from_slice(&hash);
    buf
}

fn decode_utf16_be(slice: &[u8]) -> String {
    let mut units = Vec::with_capacity(slice.len() / 2);
    for pair in slice.as_chunks::<2>().0 {
        let u = u16::from_be_bytes(*pair);
        if u == 0 {
            break;
        }
        units.push(u);
    }
    String::from_utf16_lossy(&units)
}

fn encode_utf16_be(text: &str, dest: &mut [u8]) {
    dest.fill(0);
    let mut pos = 0;
    for unit in text.encode_utf16() {
        if pos + 2 > dest.len() {
            break;
        }
        dest[pos..pos + 2].copy_from_slice(&unit.to_be_bytes());
        pos += 2;
    }
}

fn to_hex_upper(bytes: &[u8]) -> String {
    bytes.iter().map(|b| format!("{b:02X}")).collect()
}

fn parse_hex_exact<const N: usize>(label: &str, raw: &str) -> Result<[u8; N]> {
    let clean: String = raw
        .chars()
        .filter(|c| !c.is_whitespace() && *c != '-' && *c != ':')
        .collect();
    if clean.len() != N * 2 || !clean.chars().all(|c| c.is_ascii_hexdigit()) {
        bail!(
            "{label} must be {} hexadecimal characters (got {})",
            N * 2,
            clean.len()
        );
    }
    let mut out = [0u8; N];
    for (dst, chunk) in out.iter_mut().zip(clean.as_bytes().as_chunks::<2>().0) {
        *dst = u8::from_str_radix(std::str::from_utf8(chunk)?, 16)?;
    }
    Ok(out)
}

/// Pure-Rust FIPS 180-4 SHA-1 (used exclusively for Xbox 360 STFS integrity hashes).
pub fn sha1(data: &[u8]) -> [u8; 20] {
    let mut h0: u32 = 0x6745_2301;
    let mut h1: u32 = 0xEFCD_AB89;
    let mut h2: u32 = 0x98BA_DCFE;
    let mut h3: u32 = 0x1032_5476;
    let mut h4: u32 = 0xC3D2_E1F0;

    let bit_len = (data.len() as u64).wrapping_mul(8);
    let mut msg = data.to_vec();
    msg.push(0x80);
    while msg.len() % 64 != 56 {
        msg.push(0);
    }
    msg.extend_from_slice(&bit_len.to_be_bytes());

    for block in msg.as_chunks::<64>().0 {
        let mut w = [0u32; 80];
        for (i, word) in block.as_chunks::<4>().0.iter().enumerate() {
            w[i] = u32::from_be_bytes(*word);
        }
        for i in 16..80 {
            w[i] = (w[i - 3] ^ w[i - 8] ^ w[i - 14] ^ w[i - 16]).rotate_left(1);
        }

        let (mut a, mut b, mut c, mut d, mut e) = (h0, h1, h2, h3, h4);
        for (i, &wi) in w.iter().enumerate() {
            let (f, k) = match i {
                0..=19 => ((b & c) | ((!b) & d), 0x5A82_7999),
                20..=39 => (b ^ c ^ d, 0x6ED9_EBA1),
                40..=59 => ((b & c) | (b & d) | (c & d), 0x8F1B_BCDC),
                _ => (b ^ c ^ d, 0xCA62_C1D6),
            };
            let temp = a
                .rotate_left(5)
                .wrapping_add(f)
                .wrapping_add(e)
                .wrapping_add(k)
                .wrapping_add(wi);
            e = d;
            d = c;
            c = b.rotate_left(30);
            b = a;
            a = temp;
        }

        h0 = h0.wrapping_add(a);
        h1 = h1.wrapping_add(b);
        h2 = h2.wrapping_add(c);
        h3 = h3.wrapping_add(d);
        h4 = h4.wrapping_add(e);
    }

    let mut out = [0u8; 20];
    out[0..4].copy_from_slice(&h0.to_be_bytes());
    out[4..8].copy_from_slice(&h1.to_be_bytes());
    out[8..12].copy_from_slice(&h2.to_be_bytes());
    out[12..16].copy_from_slice(&h3.to_be_bytes());
    out[16..20].copy_from_slice(&h4.to_be_bytes());
    out
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn sha1_matches_rfc3174_test_vector() {
        assert_eq!(
            to_hex_upper(&sha1(b"abc")),
            "A9993E364706816ABA3E25717850C26C9CD0D89D"
        );
    }

    #[test]
    fn parses_and_resigns_con_save_cleanly() {
        let mut con = build_synthetic_con(
            0x4156_0817,
            "Modern Warfare 2",
            "Campaign Save 1",
            [0xE0, 0x00, 0x01, 0x23, 0x45, 0x67, 0x89, 0xAB],
            [0x01, 0x02, 0x03, 0x04, 0x05],
            [0xAA; 20],
        );

        let meta = parse_stfs_metadata(&con).unwrap();
        assert_eq!(meta.magic, StfsMagic::Con);
        assert!(meta.header_hash_valid());
        assert_eq!(meta.title_id_hex(), "41560817");
        assert_eq!(meta.title_name, "Modern Warfare 2");
        assert_eq!(meta.display_name, "Campaign Save 1");
        assert_eq!(meta.profile_id_hex(), "E0000123456789AB");

        let new_ids = StfsResignIds::from_hex(
            "E000998877665544",
            Some("1122334455"),
            Some("00112233445566778899AABBCCDDEEFF00112233"),
        )
        .unwrap();
        let resigned = resign_stfs_in_place(&mut con, &new_ids).unwrap();
        assert!(resigned.header_hash_valid());
        assert_eq!(resigned.profile_id_hex(), "E000998877665544");
        assert_eq!(resigned.console_id_hex(), "1122334455");
        assert_eq!(
            resigned.device_id_hex(),
            "00112233445566778899AABBCCDDEEFF00112233"
        );
    }

    #[test]
    fn detects_corrupted_header_and_rejects_non_con_resign() {
        let mut con =
            build_synthetic_con(0x4D53_085B, "Halo 3", "Checkpoint", [1; 8], [2; 5], [3; 20]);
        con[0x420] ^= 0xFF;
        assert!(!parse_stfs_metadata(&con).unwrap().header_hash_valid());

        // PIRS cannot be resigned as CON.
        con[0..4].copy_from_slice(b"PIRS");
        let ids = StfsResignIds::from_hex("E000112233445566", None, None).unwrap();
        assert!(resign_stfs_in_place(&mut con, &ids).is_err());
    }
}
