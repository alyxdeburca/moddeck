//! PlayStation 4 transports: FTP session, safe USB copy, and Direct Remote
//! Package Installer (`:12800` HTTP JSON API + ephemeral local HTTP range server,
//! unlocking TODO.MD §4).

use std::fs::{self, File};
use std::io::{BufRead, BufReader, Read, Seek, SeekFrom, Write};
use std::net::TcpListener;
use std::path::{Path, PathBuf};
use std::sync::Arc;
use std::sync::atomic::{AtomicBool, AtomicUsize, Ordering};
use std::thread;
use std::time::Duration;

use anyhow::{Context, Result, bail};
use moddeck_core::safe_path;
use serde::{Deserialize, Serialize};
use serde_json::json;

pub use crate::ps3::ftp::{ConsoleFtpSession as Ps4FtpSession, FtpConfig};

pub const DEFAULT_PS4_RPI_PORT: u16 = 12800;

/// Maximum accepted request-line + header bytes for the local PKG server.
const MAX_PKG_HEADER_BYTES: usize = 8 * 1024;
/// Maximum accepted header line count.
const MAX_PKG_HEADER_LINES: usize = 100;
/// Whole-header-phase deadline (each individual read also gets a 10s timeout).
const PKG_HEADER_DEADLINE: Duration = Duration::from_secs(15);
/// Bound on concurrently served connections (thread-per-connection otherwise).
const MAX_PKG_CONNECTIONS: usize = 16;

/// Progress snapshot from PS4 Remote Package Installer (`POST /api/get_task_progress`).
#[derive(Debug, Clone, Default, PartialEq, Eq, Serialize, Deserialize)]
pub struct Ps4TaskProgress {
    #[serde(default)]
    pub status: String,
    #[serde(default)]
    pub bits: u64,
    #[serde(default)]
    pub error: i64,
    #[serde(default)]
    pub length: u64,
    #[serde(default)]
    pub transferred: u64,
    #[serde(default)]
    pub length_total: u64,
    #[serde(default)]
    pub transferred_total: u64,
    #[serde(default)]
    pub rest_sec: u64,
}

/// Response from PS4 `POST /api/install`.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
pub struct Ps4InstallResponse {
    #[serde(default)]
    pub status: String,
    #[serde(default)]
    pub task_id: i64,
    #[serde(default)]
    pub title: Option<String>,
    #[serde(default)]
    pub error: Option<String>,
}

/// Client for the PS4 Remote Package Installer / GoldHEN Package Installer HTTP API.
#[derive(Clone)]
pub struct Ps4RemotePkgClient {
    base_url: String,
    http: reqwest::blocking::Client,
}

impl Ps4RemotePkgClient {
    pub fn new(host: &str, port: u16) -> Result<Self> {
        let host = host.trim();
        if host.is_empty() {
            bail!("PS4 host is empty");
        }
        let port = if port == 0 {
            DEFAULT_PS4_RPI_PORT
        } else {
            port
        };
        let base_url = if host.starts_with("http://") || host.starts_with("https://") {
            host.trim_end_matches('/').to_string()
        } else {
            format!("http://{host}:{port}")
        };
        let http = reqwest::blocking::Client::builder()
            .timeout(Duration::from_secs(20))
            .user_agent("ModDeck-PS4-RPI")
            .build()?;
        Ok(Self { base_url, http })
    }

    pub fn base_url(&self) -> &str {
        &self.base_url
    }

    fn post_json<T: serde::de::DeserializeOwned>(
        &self,
        path: &str,
        body: &serde_json::Value,
    ) -> Result<T> {
        let url = format!("{}{path}", self.base_url);
        let resp = self
            .http
            .post(&url)
            .json(body)
            .send()
            .with_context(|| format!("POST {url}"))?
            .error_for_status()
            .with_context(|| format!("PS4 RPI error from {url}"))?;
        let text = resp.text()?;
        serde_json::from_str(&text).with_context(|| format!("parsing PS4 RPI reply: {text}"))
    }

    /// Checks whether a title (`CUSAxxxxx`) is installed on the PS4 (`POST /api/is_exists`).
    pub fn is_exists(&self, title_id: &str) -> Result<bool> {
        let val: serde_json::Value =
            self.post_json("/api/is_exists", &json!({ "title_id": title_id }))?;
        Ok(val
            .get("exists")
            .and_then(|v| v.as_str().map(|s| s == "true").or_else(|| v.as_bool()))
            .unwrap_or(false))
    }

    /// Instructs the PS4 to install one or more remote HTTP `.pkg` URLs directly.
    pub fn install_from_urls(&self, pkg_urls: &[String]) -> Result<Ps4InstallResponse> {
        if pkg_urls.is_empty() {
            bail!("no package URLs provided");
        }
        let resp: Ps4InstallResponse = self.post_json(
            "/api/install",
            &json!({
                "type": "direct",
                "packages": pkg_urls,
            }),
        )?;
        if resp.status.eq_ignore_ascii_case("fail") {
            bail!(
                "PS4 rejected package install: {}",
                resp.error.unwrap_or_else(|| "unknown error".into())
            );
        }
        Ok(resp)
    }

    /// Starts an ephemeral local HTTP range server for `local_pkg` and sends its
    /// LAN URL to the PS4 Remote Package Installer. Keep the returned
    /// [`LocalPkgServer`] alive until the PS4 finishes downloading.
    pub fn install_local_pkg(
        &self,
        local_pkg: &Path,
        advertise_host: Option<&str>,
    ) -> Result<(Ps4InstallResponse, LocalPkgServer)> {
        let server = LocalPkgServer::start(local_pkg, advertise_host)?;
        let resp = self.install_from_urls(std::slice::from_ref(&server.url))?;
        Ok((resp, server))
    }

    /// Queries progress of an active PS4 install task (`POST /api/get_task_progress`).
    pub fn get_task_progress(&self, task_id: i64) -> Result<Ps4TaskProgress> {
        self.post_json("/api/get_task_progress", &json!({ "task_id": task_id }))
    }

    /// Uninstalls a PS4 game by Title ID (`POST /api/uninstall_game`).
    pub fn uninstall_game(&self, title_id: &str) -> Result<()> {
        let val: serde_json::Value =
            self.post_json("/api/uninstall_game", &json!({ "title_id": title_id }))?;
        if val.get("status").and_then(|v| v.as_str()) == Some("fail") {
            bail!("PS4 uninstall_game failed: {val}");
        }
        Ok(())
    }

    /// Uninstalls a PS4 game patch (`POST /api/uninstall_patch`).
    pub fn uninstall_patch(&self, title_id: &str) -> Result<()> {
        let val: serde_json::Value =
            self.post_json("/api/uninstall_patch", &json!({ "title_id": title_id }))?;
        if val.get("status").and_then(|v| v.as_str()) == Some("fail") {
            bail!("PS4 uninstall_patch failed: {val}");
        }
        Ok(())
    }

    /// Uninstalls a PS4 DLC by Content ID (`POST /api/uninstall_dlc`).
    pub fn uninstall_dlc(&self, content_id: &str) -> Result<()> {
        let val: serde_json::Value =
            self.post_json("/api/uninstall_dlc", &json!({ "content_id": content_id }))?;
        if val.get("status").and_then(|v| v.as_str()) == Some("fail") {
            bail!("PS4 uninstall_dlc failed: {val}");
        }
        Ok(())
    }
}

/// Ephemeral single-file HTTP/1.1 server supporting `HEAD` and `Range: bytes=…`
/// (`206 Partial Content`) so PS4 Remote Package Installer can stream local `.pkg`
/// files directly from this machine over the LAN.
pub struct LocalPkgServer {
    pub url: String,
    stop: Arc<AtomicBool>,
}

impl LocalPkgServer {
    pub fn start(local_pkg: &Path, advertise_host: Option<&str>) -> Result<Self> {
        if !local_pkg.is_file() {
            bail!("local package does not exist: {}", local_pkg.display());
        }
        let listener = TcpListener::bind("0.0.0.0:0").context("binding local PKG HTTP server")?;
        let port = listener.local_addr()?.port();
        listener.set_nonblocking(true)?;

        let host = advertise_host
            .map(str::to_string)
            .or_else(|| crate::discovery::detect_local_ipv4().map(|ip| ip.to_string()))
            .unwrap_or_else(|| "127.0.0.1".to_string());
        let fname = local_pkg
            .file_name()
            .and_then(|n| n.to_str())
            .map(|n| safe_path::clean_segment(Some(n)))
            .filter(|s| !s.is_empty())
            .unwrap_or_else(|| "package.pkg".to_string());
        let url = format!("http://{host}:{port}/{fname}");

        let path = local_pkg.to_path_buf();
        let stop = Arc::new(AtomicBool::new(false));
        let stop_bg = Arc::clone(&stop);
        let active = Arc::new(AtomicUsize::new(0));

        thread::spawn(move || {
            while !stop_bg.load(Ordering::Relaxed) {
                match listener.accept() {
                    Ok((mut stream, _)) => {
                        // Shed excess load instead of spawning unbounded threads.
                        if active.load(Ordering::Relaxed) >= MAX_PKG_CONNECTIONS {
                            let _ = stream.set_nonblocking(false);
                            let _ = stream.set_write_timeout(Some(Duration::from_secs(5)));
                            let _ = write_simple_response(&mut stream, "503 Service Unavailable");
                            continue;
                        }
                        active.fetch_add(1, Ordering::Relaxed);
                        let p = path.clone();
                        let count = Arc::clone(&active);
                        thread::spawn(move || {
                            let _ = serve_pkg_request(stream, &p);
                            count.fetch_sub(1, Ordering::Relaxed);
                        });
                    }
                    Err(e) if e.kind() == std::io::ErrorKind::WouldBlock => {
                        thread::sleep(Duration::from_millis(10));
                    }
                    Err(_) => break,
                }
            }
        });

        Ok(Self { url, stop })
    }
}

impl Drop for LocalPkgServer {
    fn drop(&mut self) {
        self.stop.store(true, Ordering::Relaxed);
    }
}

fn write_simple_response(stream: &mut std::net::TcpStream, status_line: &str) -> Result<()> {
    write!(
        stream,
        "HTTP/1.1 {status_line}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"
    )?;
    stream.flush()?;
    Ok(())
}

fn serve_pkg_request(mut stream: std::net::TcpStream, pkg_path: &Path) -> Result<()> {
    let _ = stream.set_nonblocking(false);
    let _ = stream.set_read_timeout(Some(Duration::from_secs(10)));
    let _ = stream.set_write_timeout(Some(Duration::from_secs(10)));
    let mut reader = BufReader::new(stream.try_clone()?);
    let started = std::time::Instant::now();
    // Bound the whole request-line + header phase: bytes, line count, deadline.
    let mut limited = reader.by_ref().take(MAX_PKG_HEADER_BYTES as u64);

    let mut req_line = String::new();
    if limited.read_line(&mut req_line)? == 0 {
        return Ok(());
    }
    let method = req_line.split_whitespace().next().unwrap_or("GET");

    let mut range_header = None;
    let mut header_lines = 0usize;
    loop {
        if started.elapsed() > PKG_HEADER_DEADLINE {
            let _ = write_simple_response(&mut stream, "408 Request Timeout");
            bail!("local PKG server header phase timed out");
        }
        let mut h = String::new();
        let n = limited.read_line(&mut h)?;
        if n == 0 || h == "\r\n" || h == "\n" {
            break;
        }
        header_lines += 1;
        if header_lines > MAX_PKG_HEADER_LINES {
            let _ = write_simple_response(&mut stream, "431 Request Header Fields Too Large");
            bail!("local PKG server received too many header lines");
        }
        if let Some((k, v)) = h.split_once(':')
            && k.trim().eq_ignore_ascii_case("Range")
        {
            range_header = Some(v.trim().to_string());
        }
    }
    // A request line that filled the byte cap without a newline was truncated.
    if !req_line.ends_with('\n') {
        write_simple_response(&mut stream, "400 Bad Request")?;
        bail!("local PKG server received an oversized/truncated request line");
    }

    let mut file = File::open(pkg_path)?;
    let total = file.metadata()?.len();
    let (start, end, partial) = match range_header.and_then(|r| parse_byte_range(&r, total)) {
        Some((s, e)) => (s, e, true),
        None => (0, total.saturating_sub(1), false),
    };
    let len = if total == 0 { 0 } else { end - start + 1 };

    if partial {
        write!(
            stream,
            "HTTP/1.1 206 Partial Content\r\nContent-Type: application/octet-stream\r\nAccept-Ranges: bytes\r\nContent-Range: bytes {start}-{end}/{total}\r\nContent-Length: {len}\r\nConnection: close\r\n\r\n"
        )?;
    } else {
        write!(
            stream,
            "HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nAccept-Ranges: bytes\r\nContent-Length: {len}\r\nConnection: close\r\n\r\n"
        )?;
    }

    if !method.eq_ignore_ascii_case("HEAD") && len > 0 {
        file.seek(SeekFrom::Start(start))?;
        let mut limited = file.take(len);
        std::io::copy(&mut limited, &mut stream)?;
    }
    stream.flush()?;
    Ok(())
}

fn parse_byte_range(header: &str, total: u64) -> Option<(u64, u64)> {
    let spec = header.strip_prefix("bytes=")?;
    let (s, e) = spec.split_once('-')?;
    let start: u64 = s.trim().parse().ok()?;
    let end: u64 = if e.trim().is_empty() {
        total.saturating_sub(1)
    } else {
        e.trim().parse::<u64>().ok()?.min(total.saturating_sub(1))
    };
    if start <= end && start < total {
        Some((start, end))
    } else {
        None
    }
}

/// Copies a local PS4 `.pkg` or homebrew file safely onto a mounted USB drive
/// (`Ps4UsbCopy` parity), guarding against path traversal and blank filenames.
pub fn copy_to_usb(
    local_file: &Path,
    usb_mount_root: &Path,
    subdir: Option<&str>,
) -> Result<PathBuf> {
    if !local_file.is_file() {
        bail!("source file does not exist: {}", local_file.display());
    }
    if !usb_mount_root.is_dir() {
        bail!(
            "USB mount root is not an accessible directory: {}",
            usb_mount_root.display()
        );
    }

    let file_name = local_file
        .file_name()
        .and_then(|n| n.to_str())
        .ok_or_else(|| anyhow::anyhow!("source file has no valid UTF-8 filename"))?;
    let safe_name = safe_path::clean_segment(Some(file_name));
    if safe_name.trim().is_empty() {
        bail!("sanitized filename is empty for {}", local_file.display());
    }

    let target_dir = match subdir {
        Some(sub) if !sub.trim().is_empty() => {
            let mut d = usb_mount_root.to_path_buf();
            for seg in sub.replace('\\', "/").split('/').filter(|s| !s.is_empty()) {
                if seg == "." || seg == ".." {
                    bail!("USB target subdir contains traversal segment: {sub}");
                }
                d.push(seg);
            }
            d
        }
        _ => usb_mount_root.to_path_buf(),
    };

    fs::create_dir_all(&target_dir)
        .with_context(|| format!("creating USB target directory {}", target_dir.display()))?;
    let dest = target_dir.join(&safe_name);
    fs::copy(local_file, &dest).with_context(|| {
        format!(
            "copying {} to USB path {}",
            local_file.display(),
            dest.display()
        )
    })?;
    Ok(dest)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn copies_pkg_to_usb_and_rejects_traversal() {
        let base =
            std::env::temp_dir().join(format!("moddeck-ps4-usb-test-{}", std::process::id()));
        let src_dir = base.join("src");
        let usb_dir = base.join("usb");
        fs::create_dir_all(&src_dir).unwrap();
        fs::create_dir_all(&usb_dir).unwrap();

        let src = src_dir.join("homebrew.pkg");
        fs::write(&src, b"PKG-DATA").unwrap();

        let copied = copy_to_usb(&src, &usb_dir, Some("packages")).unwrap();
        assert_eq!(copied, usb_dir.join("packages/homebrew.pkg"));
        assert_eq!(fs::read(&copied).unwrap(), b"PKG-DATA");

        assert!(copy_to_usb(&src, &usb_dir, Some("../escape")).is_err());
        let _ = fs::remove_dir_all(base);
    }

    #[test]
    fn local_pkg_server_supports_full_and_range_requests() {
        let base = std::env::temp_dir().join(format!("moddeck-ps4-srv-{}", std::process::id()));
        fs::create_dir_all(&base).unwrap();
        let pkg = base.join("test.pkg");
        fs::write(&pkg, b"0123456789ABCDEF").unwrap();

        let srv = LocalPkgServer::start(&pkg, Some("127.0.0.1")).unwrap();
        let client = reqwest::blocking::Client::new();
        let full = client.get(&srv.url).send().unwrap().bytes().unwrap();
        assert_eq!(&full[..], b"0123456789ABCDEF");

        let partial = client
            .get(&srv.url)
            .header("Range", "bytes=4-9")
            .send()
            .unwrap();
        assert_eq!(partial.status().as_u16(), 206);
        assert_eq!(&partial.bytes().unwrap()[..], b"456789");

        // HEAD advertises the length with an empty body (raw wire check:
        // reqwest normalizes HEAD body hints to 0 on the client side).
        let authority = srv
            .url
            .trim_start_matches("http://")
            .split('/')
            .next()
            .unwrap()
            .to_string();
        let mut sock = std::net::TcpStream::connect(&authority).unwrap();
        sock.write_all(b"HEAD /test.pkg HTTP/1.1\r\nHost: x\r\n\r\n")
            .unwrap();
        let mut raw = Vec::new();
        std::io::Read::read_to_end(&mut sock, &mut raw).unwrap();
        let raw = String::from_utf8_lossy(&raw);
        assert!(raw.starts_with("HTTP/1.1 200 OK"), "got: {raw}");
        assert!(raw.contains("Content-Length: 16"), "got: {raw}");
        let head = client.head(&srv.url).send().unwrap();
        assert_eq!(head.status().as_u16(), 200);
        assert!(head.bytes().unwrap().is_empty());

        let _ = fs::remove_dir_all(base);
    }

    #[test]
    fn local_pkg_server_rejects_flooded_and_oversized_requests() {
        let base =
            std::env::temp_dir().join(format!("moddeck-ps4-srv-flood-{}", std::process::id()));
        fs::create_dir_all(&base).unwrap();
        let pkg = base.join("test.pkg");
        fs::write(&pkg, b"PKG").unwrap();

        let srv = LocalPkgServer::start(&pkg, Some("127.0.0.1")).unwrap();
        let authority = srv
            .url
            .trim_start_matches("http://")
            .split('/')
            .next()
            .unwrap()
            .to_string();

        // 12 KiB request line (over the 8 KiB header cap) → 400, not buffering.
        // A rejecting server may reset the connection mid-write before the
        // response is read (macOS is eager with RST), so writes are best-effort
        // and a lost response is retried.
        let oversized = {
            let mut req = vec![b'A'; 12 * 1024];
            req.extend_from_slice(b"Host: x\r\n\r\n");
            req
        };
        expect_response(&authority, &oversized, "HTTP/1.1 400");

        // Header flood over the line-count cap → 431.
        let mut flood = b"GET /test.pkg HTTP/1.1\r\n".to_vec();
        flood.extend_from_slice("X: y\r\n".repeat(MAX_PKG_HEADER_LINES + 10).as_bytes());
        flood.extend_from_slice(b"\r\n");
        expect_response(&authority, &flood, "HTTP/1.1 431");

        let _ = fs::remove_dir_all(base);
    }

    /// Sends one raw request and asserts the status line, retrying when the
    /// server's rejection (connection reset before the response is read) eats
    /// the attempt.
    fn expect_response(authority: &str, request: &[u8], expected: &str) {
        for attempt in 0..3 {
            let Ok(mut sock) = std::net::TcpStream::connect(authority) else {
                std::thread::sleep(Duration::from_millis(50 * (attempt as u64 + 1)));
                continue;
            };
            // ConnectionReset/BrokenPipe here means the server already refused
            // and closed — that is the behavior under test, not a failure.
            let _ = sock.write_all(request);
            let mut line = String::new();
            match BufReader::new(sock).read_line(&mut line) {
                Ok(n) if n > 0 => {
                    assert!(
                        line.starts_with(expected),
                        "attempt {attempt}: expected {expected}, got: {line}"
                    );
                    return;
                }
                _ => std::thread::sleep(Duration::from_millis(50 * (attempt as u64 + 1))),
            }
        }
        panic!("no {expected} response after 3 attempts");
    }
}
