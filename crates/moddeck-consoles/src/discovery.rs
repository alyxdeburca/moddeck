//! LAN console auto-discovery scanner (TODO.MD §1).
//!
//! Probes a local IPv4 `/24` subnet (or explicit candidate list) using bounded
//! worker threads for:
//! - Xbox 360 XBDM (`:730` primary, `:731` legacy fallback → `201-` banner + `dbgname`)
//! - PlayStation 3 webMAN MOD (`:80` → `/cpursx.ps3`) & FTP (`:21`)
//! - PlayStation 4 GoldHEN FTP (`:2121`) & Remote Package Installer (`:12800`)

use std::io::{BufRead, BufReader, Read, Write};
use std::net::{IpAddr, Ipv4Addr, SocketAddr, TcpStream, UdpSocket};
use std::sync::{Arc, Mutex};
use std::thread;
use std::time::Duration;

use moddeck_core::enums::Platform;
use serde::{Deserialize, Serialize};

/// One console discovered on the local network.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
pub struct DiscoveredConsole {
    pub platform: Platform,
    pub name: String,
    pub host: String,
    pub port: u16,
    pub service: String,
    pub goldhen: bool,
}

/// Optional target filter for [`scan_hosts`].
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ScanTarget {
    All,
    Ps3Only,
    Ps4Only,
    Xbox360Only,
}

/// Detects the machine's primary local IPv4 address via a non-sending UDP bind/connect.
pub fn detect_local_ipv4() -> Option<Ipv4Addr> {
    let sock = UdpSocket::bind("0.0.0.0:0").ok()?;
    sock.connect("1.1.1.1:80").ok()?;
    match sock.local_addr().ok()?.ip() {
        IpAddr::V4(v4) if !v4.is_loopback() => Some(v4),
        _ => None,
    }
}

/// Returns the `/24` prefix (e.g., `"192.168.1"`) for the local LAN.
pub fn detect_lan_prefix() -> String {
    if let Some(ip) = detect_local_ipv4() {
        let o = ip.octets();
        return format!("{}.{}.{}", o[0], o[1], o[2]);
    }
    "192.168.1".to_string()
}

/// Scans all 254 host addresses on `<prefix>.1..=254` (e.g. `"192.168.1"`) for
/// consoles matching `target`. Uses a 32-thread pool with a 250ms per-port timeout
/// so a full `/24` completes in ~2–3 seconds.
pub fn scan_lan_subnet(prefix: &str, target: ScanTarget) -> Vec<DiscoveredConsole> {
    let hosts: Vec<String> = (1u8..=254).map(|last| format!("{prefix}.{last}")).collect();
    scan_hosts(&hosts, target, Duration::from_millis(250))
}

/// Probes an explicit list of hostnames/IPs (also used by unit tests with loopback).
pub fn scan_hosts(
    hosts: &[String],
    target: ScanTarget,
    timeout: Duration,
) -> Vec<DiscoveredConsole> {
    let mut probe_specs: Vec<(String, u16, ProbeKind)> = Vec::new();
    for host in hosts {
        if matches!(target, ScanTarget::All | ScanTarget::Xbox360Only) {
            probe_specs.push((host.clone(), 730, ProbeKind::XboxXbdm));
            probe_specs.push((host.clone(), 731, ProbeKind::XboxXbdm));
        }
        if matches!(target, ScanTarget::All | ScanTarget::Ps3Only) {
            probe_specs.push((host.clone(), 80, ProbeKind::Ps3WebMan));
        }
        if matches!(target, ScanTarget::All | ScanTarget::Ps4Only) {
            probe_specs.push((host.clone(), 2121, ProbeKind::Ps4Ftp));
            probe_specs.push((host.clone(), 12800, ProbeKind::Ps4Rpi));
        }
    }
    scan_custom_endpoints(&probe_specs, timeout)
}

#[derive(Debug, Clone, Copy)]
pub enum ProbeKind {
    XboxXbdm,
    Ps3WebMan,
    Ps3Ftp,
    Ps4Ftp,
    Ps4Rpi,
}

/// Probes explicit `(host, port, ProbeKind)` tuples in parallel.
pub fn scan_custom_endpoints(
    specs: &[(String, u16, ProbeKind)],
    timeout: Duration,
) -> Vec<DiscoveredConsole> {
    if specs.is_empty() {
        return Vec::new();
    }
    let queue = Arc::new(Mutex::new(specs.to_vec()));
    let found = Arc::new(Mutex::new(Vec::<DiscoveredConsole>::new()));
    let workers = specs.len().min(32);

    let mut handles = Vec::with_capacity(workers);
    for _ in 0..workers {
        let q = Arc::clone(&queue);
        let f = Arc::clone(&found);
        handles.push(thread::spawn(move || {
            loop {
                let next = { q.lock().unwrap().pop() };
                let Some((host, port, kind)) = next else {
                    break;
                };
                if let Some(console) = probe_one(&host, port, kind, timeout) {
                    f.lock().unwrap().push(console);
                }
            }
        }));
    }
    for h in handles {
        let _ = h.join();
    }

    let mut results = found.lock().unwrap().clone();
    results.sort_by(|a, b| a.host.cmp(&b.host).then(a.port.cmp(&b.port)));
    results
}

fn probe_one(
    host: &str,
    port: u16,
    kind: ProbeKind,
    timeout: Duration,
) -> Option<DiscoveredConsole> {
    let ip: IpAddr = host.parse().ok()?;
    let addr = SocketAddr::new(ip, port);
    let mut stream = TcpStream::connect_timeout(&addr, timeout).ok()?;
    let _ = stream.set_read_timeout(Some(timeout));
    let _ = stream.set_write_timeout(Some(timeout));

    match kind {
        ProbeKind::XboxXbdm => {
            let mut reader = BufReader::new(stream.try_clone().ok()?);
            let mut banner = String::new();
            reader.read_line(&mut banner).ok()?;
            if !banner.starts_with("201") {
                return None;
            }
            let _ = write!(stream, "dbgname\r\n");
            let _ = stream.flush();
            let mut name_line = String::new();
            let name = if reader.read_line(&mut name_line).is_ok() && name_line.starts_with("200") {
                let n = name_line[3..].trim_start_matches(['-', ' ']).trim();
                if n.is_empty() {
                    format!("Xbox 360 ({host})")
                } else {
                    n.to_string()
                }
            } else {
                format!("Xbox 360 ({host})")
            };
            let _ = write!(stream, "bye\r\n");
            Some(DiscoveredConsole {
                platform: Platform::Xbox360,
                name,
                host: host.to_string(),
                port,
                service: "XBDM".into(),
                goldhen: false,
            })
        }
        ProbeKind::Ps3WebMan => {
            let req = format!(
                "GET /cpursx.ps3 HTTP/1.0\r\nHost: {host}\r\nUser-Agent: ModDeck-Scan\r\n\r\n"
            );
            stream.write_all(req.as_bytes()).ok()?;
            stream.flush().ok()?;
            let mut buf = vec![0u8; 1024];
            let n = stream.read(&mut buf).ok()?;
            let text = String::from_utf8_lossy(&buf[..n]);
            if text.contains("CPU:")
                || text.contains("RSX:")
                || text.to_ascii_lowercase().contains("webman")
            {
                Some(DiscoveredConsole {
                    platform: Platform::Ps3,
                    name: format!("PS3 webMAN ({host})"),
                    host: host.to_string(),
                    port: 21,
                    service: "webMAN + FTP".into(),
                    goldhen: false,
                })
            } else {
                None
            }
        }
        ProbeKind::Ps3Ftp => {
            let mut reader = BufReader::new(stream);
            let mut banner = String::new();
            reader.read_line(&mut banner).ok()?;
            if banner.starts_with("220") {
                Some(DiscoveredConsole {
                    platform: Platform::Ps3,
                    name: format!("PS3 FTP ({host})"),
                    host: host.to_string(),
                    port,
                    service: "FTP".into(),
                    goldhen: false,
                })
            } else {
                None
            }
        }
        ProbeKind::Ps4Ftp => {
            let mut reader = BufReader::new(stream);
            let mut banner = String::new();
            reader.read_line(&mut banner).ok()?;
            if banner.starts_with("220") {
                let goldhen = banner.to_ascii_lowercase().contains("goldhen") || port == 2121;
                Some(DiscoveredConsole {
                    platform: Platform::Ps4,
                    name: format!("PS4 ({host})"),
                    host: host.to_string(),
                    port,
                    service: if goldhen {
                        "GoldHEN FTP".into()
                    } else {
                        "PS4 FTP".into()
                    },
                    goldhen,
                })
            } else {
                None
            }
        }
        ProbeKind::Ps4Rpi => {
            let req = format!(
                "POST /api/is_exists HTTP/1.0\r\nHost: {host}\r\nContent-Type: application/json\r\nContent-Length: 2\r\n\r\n{{}}"
            );
            stream.write_all(req.as_bytes()).ok()?;
            stream.flush().ok()?;
            let mut buf = vec![0u8; 512];
            let n = stream.read(&mut buf).ok()?;
            let text = String::from_utf8_lossy(&buf[..n]);
            if text.starts_with("HTTP/1.")
                && (text.contains("status") || text.contains("200") || text.contains("400"))
            {
                Some(DiscoveredConsole {
                    platform: Platform::Ps4,
                    name: format!("PS4 Remote PKG ({host})"),
                    host: host.to_string(),
                    port: 2121,
                    service: "PS4 RPI (:12800)".into(),
                    goldhen: true,
                })
            } else {
                None
            }
        }
    }
}
