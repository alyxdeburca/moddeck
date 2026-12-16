//! Xbox 360 XBDM (Xbox Debug Monitor) TCP client — port 730 (PLAN.md §9.2).
//!
//! Unlocks TODO.MD §1–§2:
//! - Console connection, Neighborhood name (`dbgname`), and console info
//! - File Manager & TransferDialog via [`ConsoleFileService`] (`dirlist`, `getfile`, `sendfile`, `mkdir`, `delete`, `rename`)
//! - Memory read/write (`getmem`, `setmem`)
//! - Screenshot capture (`screenshot`), power/reboot (`magicboot` / `reboot`)

use std::fs::File;
use std::io::{BufRead, BufReader, Read, Write};
use std::net::{Shutdown, SocketAddr, TcpStream, ToSocketAddrs};
use std::path::Path;
use std::sync::atomic::{AtomicBool, Ordering};
use std::time::Duration;

use anyhow::{Context, Result, anyhow, bail};
use moddeck_core::console_service::{
    ByteProgress, ConsoleFileService, ConsolePowerAction, RemoteEntry,
};

pub const DEFAULT_XBDM_PORT: u16 = 730;

/// Upper bound for a single XBDM reply line, so a hostile peer streaming bytes
/// without a newline cannot grow memory unbounded.
const XBDM_MAX_LINE_BYTES: usize = 16 * 1024;

/// One loaded Xbox 360 `.xex` module returned by XBDM `modules`.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct XboxModuleEntry {
    pub name: String,
    pub base_address: u32,
    pub size: u32,
}

/// Configuration for connecting to an RGH/JTAG Xbox 360 running XBDM.
#[derive(Debug, Clone)]
pub struct XbdmConfig {
    pub host: String,
    pub port: u16,
    pub timeout: Duration,
}

impl XbdmConfig {
    pub fn new(host: impl Into<String>, port: u16) -> Self {
        Self {
            host: host.into(),
            port: if port == 0 { DEFAULT_XBDM_PORT } else { port },
            timeout: Duration::from_secs(12),
        }
    }
}

/// Live XBDM TCP session implementing [`ConsoleFileService`].
pub struct XbdmClient {
    config: XbdmConfig,
    reader: BufReader<TcpStream>,
    cached_drives: Option<Vec<String>>,
}

impl XbdmClient {
    pub fn connect(config: XbdmConfig) -> Result<Self> {
        let addr: SocketAddr = (config.host.as_str(), config.port)
            .to_socket_addrs()
            .with_context(|| format!("resolving XBDM {}:{}", config.host, config.port))?
            .next()
            .ok_or_else(|| anyhow!("no address for XBDM {}:{}", config.host, config.port))?;
        let stream = TcpStream::connect_timeout(&addr, config.timeout)
            .with_context(|| format!("connecting to XBDM {addr}"))?;
        stream.set_read_timeout(Some(config.timeout))?;
        stream.set_write_timeout(Some(config.timeout))?;

        let mut client = Self {
            config,
            reader: BufReader::new(stream),
            cached_drives: None,
        };
        let (code, msg) = client.read_status_line()?;
        if code != 201 {
            bail!("unexpected XBDM greeting ({code}): {msg}");
        }
        Ok(client)
    }

    pub fn send_command(&mut self, cmd: &str) -> Result<(u16, String)> {
        if cmd.contains('\r') || cmd.contains('\n') {
            bail!("XBDM command contains CR/LF characters");
        }
        {
            let stream = self.reader.get_mut();
            write!(stream, "{cmd}\r\n")?;
            stream.flush()?;
        }
        self.read_status_line()
    }

    pub fn send_multiline(&mut self, cmd: &str) -> Result<Vec<String>> {
        let (code, msg) = self.send_command(cmd)?;
        if code != 202 {
            bail!("XBDM expected 202 multiline response for `{cmd}`, got {code}: {msg}");
        }
        let mut lines = Vec::new();
        loop {
            let mut line = String::new();
            let n = self
                .reader
                .by_ref()
                .take(XBDM_MAX_LINE_BYTES as u64)
                .read_line(&mut line)?;
            if n == 0 {
                bail!("XBDM closed connection mid-multiline response");
            }
            let trimmed = line.trim_end_matches(['\r', '\n']);
            if trimmed == "." {
                break;
            }
            lines.push(trimmed.to_string());
        }
        Ok(lines)
    }

    fn read_status_line(&mut self) -> Result<(u16, String)> {
        let mut line = String::new();
        let n = self
            .reader
            .by_ref()
            .take(XBDM_MAX_LINE_BYTES as u64)
            .read_line(&mut line)?;
        if n == 0 {
            bail!("XBDM closed connection");
        }
        let trimmed = line.trim_end_matches(['\r', '\n']);
        let bytes = trimmed.as_bytes();
        // Byte-based parse: the first three bytes must be ASCII digits, and the
        // remainder is sliced only after that guarantee (a `&str[..3]` slice on
        // a multi-byte prefix would panic).
        if bytes.len() < 3 || !bytes[..3].iter().all(u8::is_ascii_digit) {
            bail!("malformed XBDM status line: {trimmed:?}");
        }
        let code = u16::from(bytes[0] - b'0') * 100
            + u16::from(bytes[1] - b'0') * 10
            + u16::from(bytes[2] - b'0');
        let rest = trimmed[3..].trim_start_matches(['-', ' ']).to_string();
        Ok((code, rest))
    }

    /// Closes the underlying TCP connection after a framing violation: leftover
    /// payload bytes or a partially consumed reply mean the session can no
    /// longer be trusted for further commands.
    fn poison(&mut self) {
        let _ = self.reader.get_mut().shutdown(Shutdown::Both);
    }

    /// Reads the Xbox Neighborhood console name (`dbgname`).
    pub fn get_console_name(&mut self) -> Result<String> {
        let (code, msg) = self.send_command("dbgname")?;
        if code != 200 {
            bail!("XBDM dbgname failed ({code}): {msg}");
        }
        Ok(msg)
    }

    /// Updates the Xbox Neighborhood console name (`dbgname name="..."`).
    pub fn set_console_name(&mut self, name: &str) -> Result<()> {
        let safe = sanitize_xbdm_arg(name)?;
        let (code, msg) = self.send_command(&format!("dbgname name=\"{safe}\""))?;
        if code != 200 {
            bail!("XBDM set dbgname failed ({code}): {msg}");
        }
        Ok(())
    }

    /// Lists available Xbox drives (`drivelist`), e.g. `HDD:\`, `USB0:\`, `Flash:\`.
    pub fn list_drives(&mut self) -> Result<Vec<String>> {
        let lines = self.send_multiline("drivelist")?;
        let mut drives = Vec::new();
        for line in lines {
            if let Some(name) = extract_quoted_field(&line, "drivename=") {
                drives.push(format!("{name}:\\"));
            }
        }
        self.cached_drives = Some(drives.clone());
        Ok(drives)
    }

    /// Normalizes an Xbox path and adapts its drive root (`Hdd1:\` ↔ `HDD:\`,
    /// `Usb0:\` ↔ `USB0:\`, etc.) to match the console's live `drivelist`.
    pub fn resolve_console_path(&mut self, raw: &str) -> Result<String> {
        let normalized = normalize_xbox_path(raw)?;
        let Some((drive_part, rest)) = normalized.split_once(':') else {
            return Ok(normalized);
        };
        if self.cached_drives.is_none() {
            // Drive-list aliasing is best-effort, but a read/parse failure
            // mid-response can leave only part of the reply consumed — the
            // stream is then desynchronized, so the connection is poisoned.
            if let Err(e) = self.list_drives() {
                self.poison();
                return Err(e.context("listing XBDM drives to resolve console path"));
            }
        }
        let Some(drives) = self.cached_drives.as_deref() else {
            return Ok(normalized);
        };
        // Exact case-insensitive match against reported drives (e.g. `Usb0` -> `USB0`).
        for d in drives {
            let d_name = d.trim_end_matches(['\\', ':']);
            if d_name.eq_ignore_ascii_case(drive_part) {
                // Re-validate: drive names come from console output.
                return normalize_xbox_path(&format!("{d_name}:{rest}"));
            }
        }
        // Common Dashlaunch ↔ XBDM HDD alias (`Hdd1` / `Hdd0` <-> `HDD`).
        let drive_lc = drive_part.to_ascii_lowercase();
        if matches!(drive_lc.as_str(), "hdd1" | "hdd0" | "hdd") {
            for candidate in ["HDD", "Hdd1", "Hdd0"] {
                if let Some(found) = drives.iter().find(|d| {
                    d.trim_end_matches(['\\', ':'])
                        .eq_ignore_ascii_case(candidate)
                }) {
                    let d_name = found.trim_end_matches(['\\', ':']);
                    return normalize_xbox_path(&format!("{d_name}:{rest}"));
                }
            }
        }
        Ok(normalized)
    }

    /// Lists configured Xbox 360 `.xex` plugins safely from `launch.ini`.
    ///
    /// NOTE: Raw XBDM `modules` is intentionally NOT sent because it hangs/crashes
    /// retail-patched RGH/JTAG `xbdm.xex` builds.
    pub fn list_modules(&mut self) -> Result<Vec<XboxModuleEntry>> {
        let ini = super::dashlaunch::LaunchIni::read_from_console(
            self,
            super::dashlaunch::DEFAULT_LAUNCH_INI_PATH,
        )?;
        let mut out = Vec::new();
        for (_key, val) in ini.plugins() {
            let trimmed = val.trim();
            if !trimmed.is_empty() {
                out.push(XboxModuleEntry {
                    name: trimmed.to_string(),
                    base_address: 0,
                    size: 0,
                });
            }
        }
        Ok(out)
    }

    /// Scans `HDD:\Content\` (or `Hdd1:\Content\`) for 16-hex-character Xbox 360
    /// Profile IDs (excluding `0000000000000000`).
    pub fn list_profiles(&mut self) -> Result<Vec<String>> {
        let entries = self.list_dir(r"HDD:\Content\")?;
        let mut ids: Vec<String> = entries
            .into_iter()
            .filter(|e| {
                e.is_dir
                    && e.name.len() == 16
                    && e.name.chars().all(|c| c.is_ascii_hexdigit())
                    && !e.name.chars().all(|c| c == '0')
            })
            .map(|e| e.name.to_ascii_uppercase())
            .collect();
        ids.sort();
        Ok(ids)
    }

    /// Reads raw bytes from Xbox 360 memory (`getmem addr=0x... length=0x...`).
    pub fn get_memory(&mut self, address: u32, length: usize) -> Result<Vec<u8>> {
        if length == 0 || length > 64 * 1024 {
            bail!("XBDM getmem length out of range: {length}");
        }
        let end = (address as u64)
            .checked_add(length as u64)
            .ok_or_else(|| anyhow!("XBDM getmem address range overflow"))?;
        if end > u64::from(u32::MAX) + 1 {
            bail!("XBDM getmem range wraps past the end of the 4 GiB address space");
        }
        let lines =
            self.send_multiline(&format!("getmem addr=0x{address:08X} length=0x{length:X}"))?;
        let hex: String = lines
            .join("")
            .chars()
            .filter(|c| c.is_ascii_hexdigit())
            .collect();
        let mut out = Vec::with_capacity(length);
        for chunk in hex.as_bytes().as_chunks::<2>().0 {
            if out.len() >= length {
                break;
            }
            let s = std::str::from_utf8(chunk)?;
            out.push(u8::from_str_radix(s, 16)?);
        }
        if out.len() != length {
            // A short read silently corrupts trainers/cheat engines downstream.
            bail!(
                "XBDM getmem returned {} of {} requested bytes",
                out.len(),
                length
            );
        }
        Ok(out)
    }

    /// Writes bytes to Xbox 360 memory (`setmem addr=0x... data=...`).
    pub fn set_memory(&mut self, address: u32, data: &[u8]) -> Result<()> {
        if data.is_empty() {
            bail!("XBDM setmem payload is empty");
        }
        // Mirror the getmem bound: the hex payload doubles in the command line
        // and console command buffers are finite.
        if data.len() > 64 * 1024 {
            bail!(
                "XBDM setmem payload too large (max 65536 bytes): {}",
                data.len()
            );
        }
        let end = (address as u64)
            .checked_add(data.len() as u64)
            .ok_or_else(|| anyhow!("XBDM setmem address range overflow"))?;
        if end > u64::from(u32::MAX) + 1 {
            bail!("XBDM setmem range wraps past the end of the 4 GiB address space");
        }
        let hex: String = data.iter().map(|b| format!("{b:02X}")).collect();
        let (code, msg) = self.send_command(&format!("setmem addr=0x{address:08X} data={hex}"))?;
        if code != 200 {
            bail!("XBDM setmem failed ({code}): {msg}");
        }
        Ok(())
    }

    /// Launches a `.xex` executable (`magicboot title="..." directory="..."`).
    pub fn launch_xex(&mut self, title_xex: &str, directory: &str) -> Result<()> {
        let title = normalize_xbox_path(title_xex)?;
        let dir = normalize_xbox_path(directory)?;
        let (code, msg) =
            self.send_command(&format!("magicboot title=\"{title}\" directory=\"{dir}\""))?;
        if code != 200 {
            bail!("XBDM magicboot failed ({code}): {msg}");
        }
        Ok(())
    }

    /// Sends a reboot/shutdown command (`magicboot COLD` / `reboot`).
    pub fn power(&mut self, action: ConsolePowerAction) -> Result<()> {
        let cmd = match action {
            ConsolePowerAction::SoftReboot => "magicboot",
            ConsolePowerAction::HardReboot => "magicboot COLD",
            ConsolePowerAction::Shutdown => "shutdown",
        };
        let (code, msg) = self.send_command(cmd)?;
        if code != 200 {
            bail!("XBDM power `{cmd}` failed ({code}): {msg}");
        }
        Ok(())
    }

    /// Captures framebuffer bytes via `screenshot` (`203- binary response`).
    pub fn capture_screenshot(&mut self) -> Result<Vec<u8>> {
        let (code, msg) = self.send_command("screenshot")?;
        if code != 203 {
            bail!("XBDM screenshot failed ({code}): {msg}");
        }
        // Binary payload preceded by a 4-byte little-endian length (no header line).
        let mut len_buf = [0u8; 4];
        self.reader.read_exact(&mut len_buf)?;
        let size = u32::from_le_bytes(len_buf) as usize;
        if size == 0 || size > 32 * 1024 * 1024 {
            bail!("XBDM screenshot returned invalid size {size}");
        }
        let mut data = vec![0u8; size];
        self.reader.read_exact(&mut data)?;
        Ok(data)
    }

    pub fn bye(&mut self) {
        let _ = self.send_command("bye");
    }
}

impl ConsoleFileService for XbdmClient {
    fn endpoint_label(&self) -> String {
        format!("Xbox 360 XBDM {}:{}", self.config.host, self.config.port)
    }

    fn ping(&mut self) -> Result<()> {
        let _ = self.get_console_name()?;
        Ok(())
    }

    fn list_dir(&mut self, remote_dir: &str) -> Result<Vec<RemoteEntry>> {
        let dir = self.resolve_console_path(remote_dir)?;
        let lines = self.send_multiline(&format!("dirlist name=\"{dir}\""))?;
        let base = dir.trim_end_matches('\\');
        let mut out = Vec::new();
        for line in lines {
            let Some(name) = extract_quoted_field(&line, "name=") else {
                continue;
            };
            if name == "." || name == ".." {
                continue;
            }
            // Classify using attributes outside the quoted `name="..."` value:
            // a filename like `foo directory bar` produces a standalone
            // `directory` token when whitespace-split.
            let attr_portion = match extract_quoted_field(&line, "name=") {
                Some(name) => line.replacen(&format!("name=\"{name}\""), "", 1),
                None => line.clone(),
            };
            let is_dir = attr_portion.split_whitespace().any(|t| t == "directory");
            let size_hi = extract_hex_u64(&line, "sizehi=").unwrap_or(0);
            let size_lo = extract_hex_u64(&line, "sizelo=").unwrap_or(0);
            let size = (size_hi << 32) | size_lo;
            out.push(RemoteEntry {
                full_path: format!("{base}\\{name}"),
                name,
                is_dir,
                size,
                modified: None,
            });
        }
        Ok(out)
    }

    fn file_exists(&mut self, remote_path: &str) -> Result<bool> {
        let path = self.resolve_console_path(remote_path)?;
        let (code, _) = self.send_command(&format!("getfileattributes name=\"{path}\""))?;
        if code == 202 {
            // Drain multiline body up to "." so the TCP stream stays synchronized.
            loop {
                let mut line = String::new();
                let n = self
                    .reader
                    .by_ref()
                    .take(XBDM_MAX_LINE_BYTES as u64)
                    .read_line(&mut line)?;
                if n == 0 {
                    bail!("XBDM connection closed during getfileattributes body");
                }
                if line.trim_end_matches(['\r', '\n']) == "." {
                    break;
                }
            }
            return Ok(true);
        }
        Ok(code == 200)
    }

    fn create_dir_all(&mut self, remote_dir: &str) -> Result<()> {
        let dir = self.resolve_console_path(remote_dir)?;
        let mut parts = dir.split('\\').filter(|s| !s.is_empty());
        let Some(drive) = parts.next() else {
            return Ok(());
        };
        let mut current = drive.to_string();
        for seg in parts {
            current.push('\\');
            current.push_str(seg);
            let (code, msg) = self.send_command(&format!("mkdir name=\"{current}\""))?;
            // 200 = created, 410 = already exists.
            if code != 200 && code != 410 {
                bail!("XBDM mkdir `{current}` failed ({code}): {msg}");
            }
        }
        Ok(())
    }

    fn upload_file(
        &mut self,
        local_path: &Path,
        remote_path: &str,
        cancel: &AtomicBool,
        on_progress: &mut dyn FnMut(ByteProgress),
    ) -> Result<u64> {
        let remote = self.resolve_console_path(remote_path)?;
        if let Some((parent, _)) = remote.rsplit_once('\\')
            && parent.contains('\\')
        {
            let _ = self.create_dir_all(parent);
        }
        let mut file = File::open(local_path)
            .with_context(|| format!("opening local file {}", local_path.display()))?;
        let total = file.metadata()?.len();

        let (code, msg) =
            self.send_command(&format!("sendfile name=\"{remote}\" length=0x{total:X}"))?;
        if code != 204 {
            bail!("XBDM sendfile rejected ({code}): {msg}");
        }

        // Send exactly the declared length: extra bytes would be parsed as the
        // next command on the stream, and missing bytes leave the console
        // waiting for the remainder forever. Any framing violation poisons the
        // connection so it cannot be silently reused.
        let mut buf = [0u8; 32 * 1024];
        let mut sent = 0u64;
        while sent < total {
            if cancel.load(Ordering::Relaxed) {
                self.poison();
                bail!("XBDM upload cancelled");
            }
            let to_read = (total - sent).min(buf.len() as u64) as usize;
            let n = match file.read(&mut buf[..to_read]) {
                Ok(n) if n > 0 => n,
                Ok(_) => {
                    self.poison();
                    bail!(
                        "local file shrank during XBDM upload (sent {sent} of {total} declared bytes)"
                    );
                }
                Err(e) => {
                    self.poison();
                    return Err(e).context("reading local file for XBDM upload");
                }
            };
            if let Err(e) = self.reader.get_mut().write_all(&buf[..n]) {
                self.poison();
                return Err(e).context("sending XBDM upload payload");
            }
            sent += n as u64;
            on_progress(ByteProgress {
                bytes_done: sent,
                bytes_total: Some(total),
                label: remote.clone(),
            });
        }
        if let Err(e) = self.reader.get_mut().flush() {
            self.poison();
            return Err(e).context("flushing XBDM upload payload");
        }

        let (done_code, done_msg) = self.read_status_line()?;
        if done_code != 200 {
            bail!("XBDM sendfile completion error ({done_code}): {done_msg}");
        }
        Ok(sent)
    }

    fn download_file(
        &mut self,
        remote_path: &str,
        local_path: &Path,
        cancel: &AtomicBool,
        on_progress: &mut dyn FnMut(ByteProgress),
    ) -> Result<u64> {
        let remote = self.resolve_console_path(remote_path)?;
        let (code, msg) = self.send_command(&format!("getfile name=\"{remote}\""))?;
        if code != 203 {
            bail!("XBDM getfile rejected ({code}): {msg}");
        }

        let mut len_buf = [0u8; 4];
        self.reader.read_exact(&mut len_buf)?;
        let total = u32::from_le_bytes(len_buf) as u64;

        if let Some(parent) = local_path.parent() {
            std::fs::create_dir_all(parent)?;
        }
        // Download to a sibling temp file and rename only on success, so a
        // cancelled/failed transfer never leaves a truncated destination.
        let name = local_path
            .file_name()
            .and_then(|n| n.to_str())
            .ok_or_else(|| anyhow!("invalid local file name {}", local_path.display()))?;
        let nanos = std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .map(|d| d.subsec_nanos())
            .unwrap_or(0);
        let tmp_path = local_path.with_file_name(format!(
            "{name}.moddeck-partial-{}-{nanos}",
            std::process::id()
        ));

        let result = (|| -> Result<u64> {
            let mut out = File::create(&tmp_path)?;
            let mut buf = [0u8; 32 * 1024];
            let mut remaining = total;
            let mut got = 0u64;

            while remaining > 0 {
                if cancel.load(Ordering::Relaxed) {
                    // The remaining payload is still inbound on this socket;
                    // the connection cannot be reused for further commands.
                    self.poison();
                    bail!("XBDM download cancelled");
                }
                let to_read = (remaining as usize).min(buf.len());
                let n = match self.reader.read(&mut buf[..to_read]) {
                    Ok(n) if n > 0 => n,
                    Ok(_) => {
                        self.poison();
                        bail!("XBDM connection closed during getfile");
                    }
                    Err(e) => {
                        self.poison();
                        return Err(e).context("reading XBDM getfile payload");
                    }
                };
                if let Err(e) = out.write_all(&buf[..n]) {
                    self.poison();
                    return Err(e).context("writing XBDM download payload");
                }
                remaining -= n as u64;
                got += n as u64;
                on_progress(ByteProgress {
                    bytes_done: got,
                    bytes_total: Some(total),
                    label: remote.clone(),
                });
            }
            out.flush()?;
            Ok(got)
        })();

        match result {
            Ok(got) => {
                // fs::rename does not replace an existing file on Windows.
                if local_path.exists() {
                    std::fs::remove_file(local_path)
                        .with_context(|| format!("replacing {}", local_path.display()))?;
                }
                std::fs::rename(&tmp_path, local_path)
                    .with_context(|| format!("finalizing download {}", local_path.display()))?;
                Ok(got)
            }
            Err(e) => {
                let _ = std::fs::remove_file(&tmp_path);
                Err(e)
            }
        }
    }

    fn delete_file(&mut self, remote_path: &str) -> Result<()> {
        let remote = self.resolve_console_path(remote_path)?;
        let (code, msg) = self.send_command(&format!("delete name=\"{remote}\""))?;
        if code != 200 {
            bail!("XBDM delete `{remote}` failed ({code}): {msg}");
        }
        Ok(())
    }

    fn delete_dir(&mut self, remote_dir: &str) -> Result<()> {
        let remote = self.resolve_console_path(remote_dir)?;
        let (code, msg) = self.send_command(&format!("delete name=\"{remote}\" dir"))?;
        if code != 200 {
            bail!("XBDM delete dir `{remote}` failed ({code}): {msg}");
        }
        Ok(())
    }

    fn rename(&mut self, from_path: &str, to_path: &str) -> Result<()> {
        let from = self.resolve_console_path(from_path)?;
        let to = self.resolve_console_path(to_path)?;
        let (code, msg) = self.send_command(&format!("rename name=\"{from}\" newname=\"{to}\""))?;
        if code != 200 {
            bail!("XBDM rename failed ({code}): {msg}");
        }
        Ok(())
    }
}

/// Validates and normalizes an Xbox 360 drive path (e.g. `Hdd1:\Content\0000000000000000`).
pub fn normalize_xbox_path(raw: &str) -> Result<String> {
    let trimmed = raw.trim();
    if trimmed.is_empty() {
        bail!("Xbox path is empty");
    }
    if trimmed.contains('\r') || trimmed.contains('\n') || trimmed.contains('"') {
        bail!("Xbox path contains disallowed characters: {raw}");
    }
    let normalized = trimmed.replace('/', "\\");
    for seg in normalized.split('\\') {
        if seg == ".." {
            bail!("Xbox path traversal (`..`) is forbidden: {raw}");
        }
    }
    Ok(normalized)
}

fn sanitize_xbdm_arg(raw: &str) -> Result<String> {
    let trimmed = raw.trim();
    if trimmed.is_empty() || trimmed.contains(['\r', '\n', '"']) {
        bail!("invalid XBDM argument: {raw:?}");
    }
    Ok(trimmed.to_string())
}

fn extract_quoted_field(line: &str, prefix: &str) -> Option<String> {
    let idx = line.find(prefix)?;
    let rest = &line[idx + prefix.len()..];
    let after_open = rest.strip_prefix('"')?;
    let end = after_open.find('"')?;
    Some(after_open[..end].to_string())
}

fn extract_hex_u64(line: &str, prefix: &str) -> Option<u64> {
    let idx = line.find(prefix)?;
    let rest = &line[idx + prefix.len()..];
    let token = rest.split_whitespace().next()?;
    let hex = token
        .strip_prefix("0x")
        .or_else(|| token.strip_prefix("0X"))
        .unwrap_or(token);
    u64::from_str_radix(hex, 16).ok()
}
