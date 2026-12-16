//! RFC 959 FTP session wrapper for PS3 (webMAN MOD / multiMAN) and PS4 consoles
//! (PLAN.md §9.1 — parity with `FtpService.cs`, `Ps3FtpSession.cs`,
//! `FtpConsoleFileService.cs`).
//!
//! Uses direct TCP control + PASV/EPSV data sockets with strict timeouts,
//! binary (`TYPE I`) transfers, chunked progress reporting, atomic cancellation,
//! and `moddeck_core::console_paths` path guards.

use std::fs::File;
use std::io::{BufRead, BufReader, Read, Write};
use std::net::{IpAddr, SocketAddr, TcpStream, ToSocketAddrs};
use std::path::Path;
use std::sync::atomic::{AtomicBool, Ordering};
use std::time::Duration;

use anyhow::{Context, Result, anyhow, bail};
use moddeck_core::console_service::{ByteProgress, ConsoleFileService, RemoteEntry};

/// Upper bound for a single control-connection reply line, so a hostile server
/// streaming bytes without a newline cannot grow memory unbounded.
const FTP_MAX_LINE_BYTES: usize = 16 * 1024;

/// Connection parameters for an FTP console session.
#[derive(Debug, Clone)]
pub struct FtpConfig {
    pub host: String,
    pub port: u16,
    pub username: String,
    pub password: String,
    pub timeout: Duration,
    pub label_prefix: String,
}

impl FtpConfig {
    pub fn ps3(host: impl Into<String>, port: u16, username: &str, password: &str) -> Self {
        Self {
            host: host.into(),
            port: if port == 0 { 21 } else { port },
            username: if username.trim().is_empty() {
                "anonymous".to_string()
            } else {
                username.to_string()
            },
            password: if password.is_empty() {
                "anonymous".to_string()
            } else {
                password.to_string()
            },
            timeout: Duration::from_secs(15),
            label_prefix: "PS3 FTP".to_string(),
        }
    }

    pub fn ps4(host: impl Into<String>, port: u16, username: &str, password: &str) -> Self {
        let mut cfg = Self::ps3(
            host,
            if port == 0 { 2121 } else { port },
            username,
            password,
        );
        cfg.label_prefix = "PS4 FTP".to_string();
        cfg
    }
}

/// Active FTP console session implementing [`ConsoleFileService`].
pub struct ConsoleFtpSession {
    config: FtpConfig,
    reader: BufReader<TcpStream>,
    peer_ip: IpAddr,
}

impl ConsoleFtpSession {
    /// Connects, authenticates (`USER`/`PASS`), and switches to binary mode (`TYPE I`).
    pub fn connect(config: FtpConfig) -> Result<Self> {
        let addr = resolve_first(&config.host, config.port)?;
        let stream = TcpStream::connect_timeout(&addr, config.timeout)
            .with_context(|| format!("connecting to FTP {}:{}", config.host, config.port))?;
        stream.set_read_timeout(Some(config.timeout))?;
        stream.set_write_timeout(Some(config.timeout))?;
        let peer_ip = stream.peer_addr()?.ip();

        let mut session = Self {
            config,
            reader: BufReader::new(stream),
            peer_ip,
        };

        let (code, msg) = session.read_reply()?;
        if code != 220 {
            bail!("unexpected FTP greeting {code}: {msg}");
        }

        let user = session.config.username.clone();
        let (code, msg) = session.command(&format!("USER {user}"))?;
        if code == 331 {
            let pass = session.config.password.clone();
            let (pcode, pmsg) = session.command(&format!("PASS {pass}"))?;
            if pcode != 230 && pcode != 202 {
                bail!("FTP login rejected ({pcode}): {pmsg}");
            }
        } else if code != 230 && code != 202 {
            bail!("FTP USER rejected ({code}): {msg}");
        }

        let (tcode, tmsg) = session.command("TYPE I")?;
        if tcode != 200 {
            bail!("FTP TYPE I failed ({tcode}): {tmsg}");
        }

        Ok(session)
    }

    /// Sends a raw FTP command line and reads the reply `(status_code, message)`.
    pub fn command(&mut self, cmd: &str) -> Result<(u16, String)> {
        if cmd.contains('\r') || cmd.contains('\n') {
            bail!("FTP command contains CR/LF control characters");
        }
        {
            let stream = self.reader.get_mut();
            write!(stream, "{cmd}\r\n")?;
            stream.flush()?;
        }
        self.read_reply()
    }

    fn read_reply(&mut self) -> Result<(u16, String)> {
        let mut first = String::new();
        let n = self
            .reader
            .by_ref()
            .take(FTP_MAX_LINE_BYTES as u64)
            .read_line(&mut first)?;
        if n == 0 {
            bail!("FTP server closed connection unexpectedly");
        }
        let first_trimmed = first.trim_end_matches(['\r', '\n']);
        let first_bytes = first_trimmed.as_bytes();
        // Byte-based parse: the first three bytes must be ASCII digits, and the
        // remainder is sliced only after that guarantee (a `&str[..3]` slice on
        // a multi-byte prefix would panic).
        if first_bytes.len() < 3 || !first_bytes[..3].iter().all(u8::is_ascii_digit) {
            bail!("malformed FTP reply: {first_trimmed:?}");
        }
        let code = u16::from(first_bytes[0] - b'0') * 100
            + u16::from(first_bytes[1] - b'0') * 10
            + u16::from(first_bytes[2] - b'0');

        let mut body = first_trimmed[3..]
            .trim_start_matches([' ', '-'])
            .to_string();
        if first_bytes.get(3) == Some(&b'-') {
            let end_prefix = format!("{code:03} ");
            loop {
                let mut line = String::new();
                let read = self
                    .reader
                    .by_ref()
                    .take(FTP_MAX_LINE_BYTES as u64)
                    .read_line(&mut line)?;
                if read == 0 {
                    bail!("FTP connection closed mid-multiline reply");
                }
                let trimmed = line.trim_end_matches(['\r', '\n']);
                body.push('\n');
                body.push_str(trimmed);
                if trimmed.starts_with(&end_prefix) {
                    break;
                }
            }
        }

        Ok((code, body))
    }

    /// Opens a passive data connection via `PASV` (falling back to `EPSV`).
    fn open_data_connection(&mut self) -> Result<TcpStream> {
        let (code, msg) = self.command("PASV")?;
        let data_addr = if code == 227 {
            parse_pasv_addr(&msg, self.peer_ip)?
        } else {
            let (ecode, emsg) = self.command("EPSV")?;
            if ecode != 229 {
                bail!("FTP PASV ({code}: {msg}) and EPSV ({ecode}: {emsg}) both failed");
            }
            let port = parse_epsv_port(&emsg)?;
            SocketAddr::new(self.peer_ip, port)
        };

        let stream = TcpStream::connect_timeout(&data_addr, self.config.timeout)
            .with_context(|| format!("connecting FTP data socket {data_addr}"))?;
        stream.set_read_timeout(Some(self.config.timeout))?;
        stream.set_write_timeout(Some(self.config.timeout))?;
        Ok(stream)
    }

    /// Aborts an in-flight transfer: closes the data socket, sends `ABOR`, and
    /// drains the pending reply pair (`426` then `226`) so the control stream
    /// stays synchronized for further commands.
    fn abort_transfer(&mut self) {
        let _ = self.command("ABOR");
        if let Ok((426, _)) = self.read_reply() {
            let _ = self.read_reply();
        }
    }

    /// Performs the `RETR` transfer into `out_path` (no finalization/cleanup).
    fn download_into(
        &mut self,
        remote: &str,
        out_path: &Path,
        total: Option<u64>,
        cancel: &AtomicBool,
        on_progress: &mut dyn FnMut(ByteProgress),
    ) -> Result<u64> {
        let mut data = self.open_data_connection()?;
        let (code, msg) = self.command(&format!("RETR {remote}"))?;
        if code != 150 && code != 125 {
            bail!("FTP RETR {remote} failed ({code}): {msg}");
        }

        let mut out = File::create(out_path)
            .with_context(|| format!("creating temp file {}", out_path.display()))?;
        let mut buf = [0u8; 32 * 1024];
        let mut got: u64 = 0;
        loop {
            if cancel.load(Ordering::Relaxed) {
                drop(data);
                self.abort_transfer();
                bail!("FTP download cancelled");
            }
            let n = match data.read(&mut buf) {
                Ok(n) if n > 0 => n,
                Ok(_) => break,
                Err(e) => {
                    drop(data);
                    self.abort_transfer();
                    return Err(e).context("reading FTP download data");
                }
            };
            if let Err(e) = out.write_all(&buf[..n]) {
                drop(data);
                self.abort_transfer();
                return Err(e).context("writing FTP download data");
            }
            got += n as u64;
            on_progress(ByteProgress {
                bytes_done: got,
                bytes_total: total,
                label: remote.to_string(),
            });
        }
        out.flush()?;
        drop(data);

        let (done_code, done_msg) = self.read_reply()?;
        if done_code != 226 && done_code != 250 {
            bail!("FTP RETR completion failed ({done_code}): {done_msg}");
        }
        Ok(got)
    }

    /// Sends `QUIT` gracefully.
    pub fn quit(&mut self) {
        let _ = self.command("QUIT");
    }
}

impl ConsoleFileService for ConsoleFtpSession {
    fn endpoint_label(&self) -> String {
        format!(
            "{} {}:{}",
            self.config.label_prefix, self.config.host, self.config.port
        )
    }

    fn ping(&mut self) -> Result<()> {
        let (code, msg) = self.command("NOOP")?;
        if (200..300).contains(&code) {
            Ok(())
        } else {
            bail!("FTP NOOP failed ({code}): {msg}")
        }
    }

    fn list_dir(&mut self, remote_dir: &str) -> Result<Vec<RemoteEntry>> {
        let dir = normalize_ftp_path(remote_dir)?;
        let mut data = self.open_data_connection()?;
        let (code, msg) = self.command(&format!("LIST {dir}"))?;
        if code != 150 && code != 125 {
            bail!("FTP LIST {dir} failed ({code}): {msg}");
        }

        let mut listing_bytes = Vec::new();
        let read_result = data.read_to_end(&mut listing_bytes);
        drop(data);

        // Always consume the transfer-completion reply, even when the data read
        // failed, so the control connection does not desynchronize.
        let (done_code, done_msg) = self.read_reply()?;
        read_result.with_context(|| format!("reading FTP LIST data for {dir}"))?;
        if done_code != 226 && done_code != 250 {
            bail!("FTP LIST completion error ({done_code}): {done_msg}");
        }

        // Lossy decode: console listings may contain non-UTF-8 filename bytes.
        Ok(parse_unix_listing(
            &dir,
            &String::from_utf8_lossy(&listing_bytes),
        ))
    }

    fn file_exists(&mut self, remote_path: &str) -> Result<bool> {
        let path = normalize_ftp_path(remote_path)?;
        let (code, _) = self.command(&format!("SIZE {path}"))?;
        if code == 213 {
            return Ok(true);
        }
        // Fallback: inspect parent listing for servers that omit SIZE.
        let parent = path
            .rsplit_once('/')
            .map(|(p, _)| if p.is_empty() { "/" } else { p })
            .unwrap_or("/");
        let target_name = path.rsplit('/').next().unwrap_or("");
        if target_name.is_empty() {
            return Ok(true);
        }
        match self.list_dir(parent) {
            Ok(entries) => Ok(entries.iter().any(|e| e.name == target_name)),
            Err(_) => Ok(false),
        }
    }

    fn create_dir_all(&mut self, remote_dir: &str) -> Result<()> {
        let dir = normalize_ftp_path(remote_dir)?;
        let mut current = String::new();
        for seg in dir.split('/').filter(|s| !s.is_empty()) {
            current.push('/');
            current.push_str(seg);
            let (code, msg) = self.command(&format!("MKD {current}"))?;
            // 257 = created; 521 = already exists on most console FTP servers.
            if code == 257 || code == 521 {
                continue;
            }
            if code == 550 {
                // 550 is a generic FTP failure that can also mean "already
                // exists"; disambiguate by attempting to enter the directory.
                let (cwd_code, cwd_msg) = self.command(&format!("CWD {current}"))?;
                if (200..300).contains(&cwd_code) {
                    let _ = self.command("CDUP")?;
                    continue;
                }
                bail!(
                    "FTP MKD {current} failed ({code}): {msg} (CWD probe failed {cwd_code}: {cwd_msg})"
                );
            }
            bail!("FTP MKD {current} failed ({code}): {msg}");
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
        let remote = normalize_ftp_path(remote_path)?;
        if let Some((parent, _)) = remote.rsplit_once('/')
            && !parent.is_empty()
        {
            self.create_dir_all(parent)?;
        }

        let mut file = File::open(local_path)
            .with_context(|| format!("opening local file {}", local_path.display()))?;
        let total = file.metadata().ok().map(|m| m.len());

        let mut data = self.open_data_connection()?;
        let (code, msg) = self.command(&format!("STOR {remote}"))?;
        if code != 150 && code != 125 {
            bail!("FTP STOR {remote} failed ({code}): {msg}");
        }

        let mut buf = [0u8; 32 * 1024];
        let mut sent: u64 = 0;
        loop {
            if cancel.load(Ordering::Relaxed) {
                drop(data);
                self.abort_transfer();
                bail!("FTP upload cancelled");
            }
            let n = file.read(&mut buf)?;
            if n == 0 {
                break;
            }
            if let Err(e) = data.write_all(&buf[..n]) {
                drop(data);
                self.abort_transfer();
                return Err(e).context("sending FTP upload data");
            }
            sent += n as u64;
            on_progress(ByteProgress {
                bytes_done: sent,
                bytes_total: total,
                label: remote.clone(),
            });
        }
        if let Err(e) = data.flush() {
            drop(data);
            self.abort_transfer();
            return Err(e).context("flushing FTP upload data");
        }
        drop(data);

        let (done_code, done_msg) = self.read_reply()?;
        if done_code != 226 && done_code != 250 {
            bail!("FTP STOR completion failed ({done_code}): {done_msg}");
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
        let remote = normalize_ftp_path(remote_path)?;
        let total = match self.command(&format!("SIZE {remote}")) {
            Ok((213, s)) => s.trim().parse::<u64>().ok(),
            Ok(_) => None,
            Err(e) => return Err(e).context(format!("querying FTP SIZE for {remote}")),
        };

        if let Some(parent) = local_path.parent() {
            std::fs::create_dir_all(parent)?;
        }
        // Write to a sibling temp file and rename only after RETR completes, so
        // a rejected/failed/cancelled download never truncates an existing
        // destination.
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

        let result = self.download_into(&remote, &tmp_path, total, cancel, on_progress);
        match result {
            Ok(got) => {
                // fs::rename does not replace an existing file on Windows.
                if local_path.exists() {
                    std::fs::remove_file(local_path).with_context(|| {
                        format!("replacing existing local file {}", local_path.display())
                    })?;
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
        let remote = normalize_ftp_path(remote_path)?;
        let (code, msg) = self.command(&format!("DELE {remote}"))?;
        if code == 250 {
            Ok(())
        } else {
            bail!("FTP DELE {remote} failed ({code}): {msg}")
        }
    }

    fn delete_dir(&mut self, remote_dir: &str) -> Result<()> {
        let remote = normalize_ftp_path(remote_dir)?;
        let (code, msg) = self.command(&format!("RMD {remote}"))?;
        if code == 250 {
            Ok(())
        } else {
            bail!("FTP RMD {remote} failed ({code}): {msg}")
        }
    }

    fn rename(&mut self, from_path: &str, to_path: &str) -> Result<()> {
        let from = normalize_ftp_path(from_path)?;
        let to = normalize_ftp_path(to_path)?;
        let (c1, m1) = self.command(&format!("RNFR {from}"))?;
        if c1 != 350 {
            bail!("FTP RNFR {from} failed ({c1}): {m1}");
        }
        let (c2, m2) = self.command(&format!("RNTO {to}"))?;
        if c2 != 250 {
            bail!("FTP RNTO {to} failed ({c2}): {m2}");
        }
        Ok(())
    }
}

fn resolve_first(host: &str, port: u16) -> Result<SocketAddr> {
    (host, port)
        .to_socket_addrs()
        .with_context(|| format!("resolving {host}:{port}"))?
        .next()
        .ok_or_else(|| anyhow!("no addresses returned for {host}:{port}"))
}

/// Validates and normalizes a POSIX console FTP path (`ConsolePathGuard` parity).
pub fn normalize_ftp_path(raw: &str) -> Result<String> {
    if raw.contains('\r') || raw.contains('\n') || raw.contains('\0') {
        bail!("FTP path contains disallowed control characters");
    }
    let replaced = raw.replace('\\', "/");
    let mut parts: Vec<&str> = Vec::new();
    for seg in replaced.split('/') {
        if seg.is_empty() || seg == "." {
            continue;
        }
        if seg == ".." {
            bail!("FTP path traversal (`..`) is forbidden: {raw}");
        }
        parts.push(seg);
    }
    if parts.is_empty() {
        Ok("/".to_string())
    } else {
        Ok(format!("/{}", parts.join("/")))
    }
}

/// Parses a `227 Entering Passive Mode (h1,h2,h3,h4,p1,p2)` reply.
pub fn parse_pasv_addr(reply: &str, fallback_ip: IpAddr) -> Result<SocketAddr> {
    let start = reply
        .find('(')
        .ok_or_else(|| anyhow!("PASV reply missing '(': {reply}"))?;
    let end = reply[start..]
        .find(')')
        .ok_or_else(|| anyhow!("PASV reply missing ')': {reply}"))?
        + start;
    let nums: Vec<u16> = reply[start + 1..end]
        .split(',')
        .map(|s| s.trim().parse::<u16>())
        .collect::<std::result::Result<_, _>>()
        .with_context(|| format!("parsing PASV tuple from {reply}"))?;
    if nums.len() != 6 {
        bail!("PASV reply expected 6 numbers, got {}: {reply}", nums.len());
    }
    if nums[..4].iter().any(|&n| n > 255) || nums[4] > 255 || nums[5] > 255 {
        bail!("PASV reply contains an out-of-range byte value: {reply}");
    }
    let port = (nums[4] << 8) | nums[5];
    if port == 0 {
        bail!("PASV reply advertises port 0: {reply}");
    }
    // Console FTP servers behind NAT or loopback occasionally return 0.0.0.0 —
    // fall back to the control peer IP in that case. Otherwise the data peer
    // must be the control connection's peer: connecting to a server-supplied
    // foreign address would allow FTP bounce / SSRF against arbitrary hosts.
    let ip = if nums[0] == 0 && nums[1] == 0 && nums[2] == 0 && nums[3] == 0 {
        fallback_ip
    } else {
        let server_ip = IpAddr::from([nums[0] as u8, nums[1] as u8, nums[2] as u8, nums[3] as u8]);
        if server_ip != fallback_ip {
            bail!(
                "PASV data address {server_ip} does not match control peer {fallback_ip}: {reply}"
            );
        }
        server_ip
    };
    Ok(SocketAddr::new(ip, port))
}

/// Parses a `229 Entering Extended Passive Mode (|||port|)` reply.
pub fn parse_epsv_port(reply: &str) -> Result<u16> {
    let start = reply
        .find('(')
        .ok_or_else(|| anyhow!("EPSV reply missing '(': {reply}"))?;
    let end = reply[start..]
        .find(')')
        .ok_or_else(|| anyhow!("EPSV reply missing ')': {reply}"))?
        + start;
    let inner = &reply[start + 1..end];
    let parts: Vec<&str> = inner.split('|').collect();
    if parts.len() < 4 {
        bail!("malformed EPSV reply: {reply}");
    }
    parts[3]
        .parse::<u16>()
        .with_context(|| format!("parsing EPSV port from {reply}"))
}

/// Parses Unix-style `LIST` output returned by PS3 webMAN MOD / multiMAN / PS4 FTP.
pub fn parse_unix_listing(parent_dir: &str, listing: &str) -> Vec<RemoteEntry> {
    let base = parent_dir.trim_end_matches('/');
    let mut entries = Vec::new();
    for raw in listing.lines() {
        let line = raw.trim();
        if line.is_empty() || line.starts_with("total ") {
            continue;
        }
        // Standard Unix listing: `drwxr-xr-x 2 root root 4096 Jan 01 00:00 game`
        let tokens: Vec<&str> = line.split_whitespace().collect();
        if tokens.len() < 9 {
            continue;
        }
        let perms = tokens[0];
        let is_dir = perms.starts_with('d') || perms.starts_with('l');
        let size = tokens[4].parse::<u64>().unwrap_or(0);
        let modified = format!("{} {} {}", tokens[5], tokens[6], tokens[7]);

        // Reconstruct filename preserving spaces after the 8th whitespace-delimited field.
        let mut remainder = line;
        for _ in 0..8 {
            remainder = remainder.trim_start();
            if let Some(idx) = remainder.find(char::is_whitespace) {
                remainder = &remainder[idx..];
            }
        }
        let mut name = remainder.trim_start().to_string();
        if let Some((link_name, _)) = name.split_once(" -> ") {
            name = link_name.to_string();
        }
        if name.is_empty() || name == "." || name == ".." {
            continue;
        }
        let full_path = if base.is_empty() {
            format!("/{name}")
        } else {
            format!("{base}/{name}")
        };
        entries.push(RemoteEntry {
            name,
            full_path,
            is_dir,
            size,
            modified: Some(modified),
        });
    }
    entries
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Builds a session whose peer sends `greeting` and then closes.
    fn session_with_greeting(greeting: &'static str) -> Result<ConsoleFtpSession> {
        let listener = std::net::TcpListener::bind("127.0.0.1:0").unwrap();
        let addr = listener.local_addr().unwrap();
        std::thread::spawn(move || {
            if let Ok((mut s, _)) = listener.accept() {
                let _ = s.write_all(greeting.as_bytes());
                let _ = s.flush();
            }
        });
        let stream = TcpStream::connect_timeout(&addr, Duration::from_secs(2))?;
        stream.set_read_timeout(Some(Duration::from_secs(2)))?;
        Ok(ConsoleFtpSession {
            config: FtpConfig::ps3("127.0.0.1", addr.port(), "a", "b"),
            reader: BufReader::new(stream),
            peer_ip: addr.ip(),
        })
    }

    #[test]
    fn read_reply_rejects_multibyte_prefix_without_panicking() {
        // 9-byte reply whose char boundaries do not fall at byte 3.
        let mut s = session_with_greeting("12é…\r\n").unwrap();
        assert!(s.read_reply().is_err());
    }

    #[test]
    fn read_reply_parses_multiline_replies() {
        let mut s = session_with_greeting("230- welcome\r\nmore\r\n230 OK\r\n").unwrap();
        let (code, body) = s.read_reply().unwrap();
        assert_eq!(code, 230);
        assert!(body.contains("welcome"));
        assert!(body.contains("more"));
    }

    #[test]
    fn pasv_rejects_foreign_and_malformed_addresses() {
        let peer: IpAddr = "192.168.1.5".parse().unwrap();
        assert!(parse_pasv_addr("Entering Passive Mode (192,168,1,5,8,1)", peer).is_ok());
        // 0.0.0.0 falls back to the control peer.
        assert!(parse_pasv_addr("Entering Passive Mode (0,0,0,0,8,1)", peer).is_ok());
        // Server-supplied foreign IP must be refused (FTP bounce / SSRF).
        assert!(parse_pasv_addr("Entering Passive Mode (10,0,0,1,8,1)", peer).is_err());
        assert!(parse_pasv_addr("Entering Passive Mode (256,168,1,5,8,1)", peer).is_err());
        assert!(parse_pasv_addr("Entering Passive Mode (192,168,1,5,0,0)", peer).is_err());
    }
}
