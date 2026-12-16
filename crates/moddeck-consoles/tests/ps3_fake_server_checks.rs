//! End-to-end tests for Phase 2 PS3/PS4 transports against in-process fake
//! FTP and HTTP servers (`FakeConsoleServerChecks`, `FakeServerPs3ControlChecks`,
//! `TransferDialogRulesChecks` parity).

use std::collections::HashMap;
use std::io::{BufRead, BufReader, Read, Write};
use std::net::{TcpListener, TcpStream};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::thread;

use moddeck_consoles::ps3::ftp::{ConsoleFtpSession, FtpConfig, normalize_ftp_path};
use moddeck_consoles::ps3::screenshot_upload::upload_screenshot;
use moddeck_consoles::ps3::webman::WebManClient;
use moddeck_consoles::transfers::{
    PlannedFileTransfer, TransferJob, execute_transfer, execute_uninstall,
};
use moddeck_core::console_service::{
    BuzzerMode, ConsoleFileService, ConsolePowerAction, LedColor, LedMode, TransferStage,
};

/// Minimal in-process fake FTP server supporting USER/PASS/TYPE/NOOP/PASV/LIST/SIZE/MKD/STOR/RETR/DELE/RMD/RNFR/RNTO/QUIT.
struct FakeFtpServer {
    port: u16,
    files: Arc<Mutex<HashMap<String, Vec<u8>>>>,
    stop: Arc<AtomicBool>,
}

impl FakeFtpServer {
    fn start(initial: Vec<(&str, Vec<u8>)>) -> Self {
        Self::start_with_pasv_ip(initial, "127,0,0,1")
    }

    /// `pasv_ip` is the comma-separated IP advertised in `227` replies — tests
    /// use a foreign tuple to prove the client refuses server-supplied data
    /// addresses (FTP bounce / SSRF guard).
    fn start_with_pasv_ip(initial: Vec<(&str, Vec<u8>)>, pasv_ip: &str) -> Self {
        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        listener.set_nonblocking(true).unwrap();

        let files: Arc<Mutex<HashMap<String, Vec<u8>>>> = Arc::new(Mutex::new(
            initial
                .into_iter()
                .map(|(k, v)| (k.to_string(), v))
                .collect(),
        ));
        let stop = Arc::new(AtomicBool::new(false));
        let files_bg = Arc::clone(&files);
        let stop_bg = Arc::clone(&stop);
        let pasv_ip = Arc::new(pasv_ip.to_string());

        thread::spawn(move || {
            while !stop_bg.load(Ordering::Relaxed) {
                match listener.accept() {
                    Ok((stream, _)) => {
                        let f = Arc::clone(&files_bg);
                        let ip = Arc::clone(&pasv_ip);
                        thread::spawn(move || handle_ftp_client(stream, f, (*ip).clone()));
                    }
                    Err(e) if e.kind() == std::io::ErrorKind::WouldBlock => {
                        thread::sleep(std::time::Duration::from_millis(5));
                    }
                    Err(_) => break,
                }
            }
        });

        Self { port, files, stop }
    }
}

impl Drop for FakeFtpServer {
    fn drop(&mut self) {
        self.stop.store(true, Ordering::Relaxed);
    }
}

fn handle_ftp_client(
    stream: TcpStream,
    files: Arc<Mutex<HashMap<String, Vec<u8>>>>,
    pasv_ip: String,
) {
    let _ = stream.set_nonblocking(false);
    let mut reader = BufReader::new(stream.try_clone().unwrap());
    let mut writer = stream;
    let _ = write!(writer, "220 FakePS3 FTP ready\r\n");
    let _ = writer.flush();

    let mut pasv_listener: Option<TcpListener> = None;
    let mut rnfr_path: Option<String> = None;

    loop {
        let mut line = String::new();
        match reader.read_line(&mut line) {
            Ok(0) | Err(_) => break,
            Ok(_) => {}
        }
        let trimmed = line.trim();
        let (verb, arg) = match trimmed.split_once(' ') {
            Some((v, a)) => (v.to_ascii_uppercase(), a.trim().to_string()),
            None => (trimmed.to_ascii_uppercase(), String::new()),
        };

        match verb.as_str() {
            "USER" => {
                let _ = write!(writer, "331 Password required\r\n");
            }
            "PASS" => {
                let _ = write!(writer, "230 Logged in\r\n");
            }
            "TYPE" | "NOOP" => {
                let _ = write!(writer, "200 OK\r\n");
            }
            "PASV" => {
                let dl = TcpListener::bind("127.0.0.1:0").unwrap();
                let p = dl.local_addr().unwrap().port();
                let p1 = p >> 8;
                let p2 = p & 0xff;
                pasv_listener = Some(dl);
                let _ = write!(
                    writer,
                    "227 Entering Passive Mode ({pasv_ip},{p1},{p2})\r\n"
                );
            }
            "MKD" => {
                let _ = write!(writer, "257 \"{arg}\" created\r\n");
            }
            "SIZE" => {
                let map = files.lock().unwrap();
                if let Some(data) = map.get(&arg) {
                    let _ = write!(writer, "213 {}\r\n", data.len());
                } else {
                    let _ = write!(writer, "550 Not found\r\n");
                }
            }
            "LIST" => {
                let _ = write!(writer, "150 Opening ASCII mode data connection\r\n");
                let _ = writer.flush();
                if let Some(dl) = pasv_listener.take()
                    && let Ok((mut data_sock, _)) = dl.accept()
                {
                    let prefix = arg.trim_end_matches('/');
                    let map = files.lock().unwrap();
                    for (path, bytes) in map.iter() {
                        if let Some(rest) = path.strip_prefix(&format!("{prefix}/"))
                            && !rest.contains('/')
                        {
                            let _ = write!(
                                data_sock,
                                "-rw-r--r-- 1 root root {} Jan 01 00:00 {rest}\r\n",
                                bytes.len()
                            );
                        }
                    }
                }
                let _ = write!(writer, "226 Transfer complete\r\n");
            }
            "STOR" => {
                let _ = write!(writer, "150 Opening binary mode data connection\r\n");
                let _ = writer.flush();
                if let Some(dl) = pasv_listener.take()
                    && let Ok((mut data_sock, _)) = dl.accept()
                {
                    let mut buf = Vec::new();
                    let _ = data_sock.read_to_end(&mut buf);
                    files.lock().unwrap().insert(arg, buf);
                }
                let _ = write!(writer, "226 Transfer complete\r\n");
            }
            "RETR" => {
                let maybe = files.lock().unwrap().get(&arg).cloned();
                if let Some(payload) = maybe {
                    let _ = write!(writer, "150 Opening binary mode data connection\r\n");
                    let _ = writer.flush();
                    if let Some(dl) = pasv_listener.take()
                        && let Ok((mut data_sock, _)) = dl.accept()
                    {
                        let _ = data_sock.write_all(&payload);
                    }
                    let _ = write!(writer, "226 Transfer complete\r\n");
                } else {
                    let _ = write!(writer, "550 File not found\r\n");
                }
            }
            "DELE" => {
                if files.lock().unwrap().remove(&arg).is_some() {
                    let _ = write!(writer, "250 Deleted\r\n");
                } else {
                    let _ = write!(writer, "550 Not found\r\n");
                }
            }
            "RMD" => {
                let _ = write!(writer, "250 Directory removed\r\n");
            }
            "RNFR" => {
                rnfr_path = Some(arg);
                let _ = write!(writer, "350 Ready for RNTO\r\n");
            }
            "RNTO" => {
                if let Some(from) = rnfr_path.take() {
                    let mut map = files.lock().unwrap();
                    if let Some(v) = map.remove(&from) {
                        map.insert(arg, v);
                        let _ = write!(writer, "250 Renamed\r\n");
                    } else {
                        let _ = write!(writer, "550 Source missing\r\n");
                    }
                } else {
                    let _ = write!(writer, "503 Bad sequence\r\n");
                }
            }
            "QUIT" => {
                let _ = write!(writer, "221 Goodbye\r\n");
                let _ = writer.flush();
                break;
            }
            _ => {
                let _ = write!(writer, "502 Not implemented\r\n");
            }
        }
        let _ = writer.flush();
    }
}

/// Minimal in-process fake HTTP server for webMAN / PS3MAPI / screenshot upload tests.
struct FakeHttpServer {
    port: u16,
    requests: Arc<Mutex<Vec<String>>>,
    stop: Arc<AtomicBool>,
}

impl FakeHttpServer {
    fn start() -> Self {
        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        listener.set_nonblocking(true).unwrap();

        let requests = Arc::new(Mutex::new(Vec::new()));
        let stop = Arc::new(AtomicBool::new(false));
        let req_bg = Arc::clone(&requests);
        let stop_bg = Arc::clone(&stop);

        thread::spawn(move || {
            while !stop_bg.load(Ordering::Relaxed) {
                match listener.accept() {
                    Ok((mut stream, _)) => {
                        let _ = stream.set_nonblocking(false);
                        let mut buf = vec![0u8; 8192];
                        let n = stream.read(&mut buf).unwrap_or(0);
                        let text = String::from_utf8_lossy(&buf[..n]).to_string();
                        let first_line = text.lines().next().unwrap_or("").to_string();
                        req_bg.lock().unwrap().push(first_line.clone());

                        let path = first_line.split_whitespace().nth(1).unwrap_or("/");
                        let (content_type, body): (&str, Vec<u8>) = match path {
                            p if p.starts_with("/cpursx.ps3") => (
                                "text/html",
                                b"<html><body>CPU: 58C RSX: 52C FAN: 35%</body></html>".to_vec(),
                            ),
                            p if p.starts_with("/ps3mapi.ps3") => (
                                "text/html",
                                b"<html>Firmware: 4.91 Evilnat IDPS: 000000010085000B100456789ABCDEF0 PSID: 11223344556677889900AABBCCDDEEFF</html>".to_vec(),
                            ),
                            p if p.starts_with("/games.ps3") => (
                                "text/html",
                                b"<a href=\"/mount.ps3/dev_hdd0/GAMES/BLUS30377-[MW2]\">Modern Warfare 2</a>".to_vec(),
                            ),
                            p if p.starts_with("/getmem.ps3mapi") => (
                                "text/html",
                                b"<textarea>DEADBEEF</textarea>".to_vec(),
                            ),
                            p if p.starts_with("/screenshot.ps3") => {
                                ("image/png", b"\x89PNG\r\n\x1a\nFAKEPNG".to_vec())
                            }
                            p if p.starts_with("/upload") => (
                                "text/plain",
                                b"https://cdn.example.test/shots/shot-1.png".to_vec(),
                            ),
                            _ => ("text/plain", b"OK".to_vec()),
                        };

                        let resp = format!(
                            "HTTP/1.1 200 OK\r\nContent-Type: {content_type}\r\nContent-Length: {}\r\nConnection: close\r\n\r\n",
                            body.len()
                        );
                        let _ = stream.write_all(resp.as_bytes());
                        let _ = stream.write_all(&body);
                        let _ = stream.flush();
                    }
                    Err(e) if e.kind() == std::io::ErrorKind::WouldBlock => {
                        thread::sleep(std::time::Duration::from_millis(5));
                    }
                    Err(_) => break,
                }
            }
        });

        Self {
            port,
            requests,
            stop,
        }
    }
}

impl Drop for FakeHttpServer {
    fn drop(&mut self) {
        self.stop.store(true, Ordering::Relaxed);
    }
}

#[test]
fn ftp_session_round_trip_and_transfer_pipeline() {
    let server = FakeFtpServer::start(vec![(
        "/dev_hdd0/game/BLUS30377/USRDIR/EBOOT.BIN",
        b"ORIGINAL-EBOOT".to_vec(),
    )]);

    let mut ftp = ConsoleFtpSession::connect(FtpConfig::ps3(
        "127.0.0.1",
        server.port,
        "anonymous",
        "anonymous",
    ))
    .unwrap();
    ftp.ping().unwrap();

    // Path traversal guard.
    assert!(normalize_ftp_path("/dev_hdd0/../etc/passwd").is_err());

    // Directory listing.
    let entries = ftp.list_dir("/dev_hdd0/game/BLUS30377/USRDIR").unwrap();
    assert_eq!(entries.len(), 1);
    assert_eq!(entries[0].name, "EBOOT.BIN");
    assert_eq!(entries[0].size, 14);

    // Run full transfer pipeline with backup + install.
    let tmp = std::env::temp_dir().join(format!("moddeck-xfer-test-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&tmp);
    std::fs::create_dir_all(&tmp).unwrap();
    let local_mod = tmp.join("EBOOT.BIN");
    let backup_file = tmp.join("backups/EBOOT.BIN.bak");
    std::fs::write(&local_mod, b"MODDED-EBOOT-V2").unwrap();

    let job = TransferJob {
        title: "MW2 Mod Menu".into(),
        download_url: None,
        local_archive_path: None,
        extract_dir: None,
        remote_base_dir: None,
        explicit_files: vec![PlannedFileTransfer {
            local_path: local_mod,
            remote_path: "/dev_hdd0/game/BLUS30377/USRDIR/EBOOT.BIN".into(),
            backup_local_path: Some(backup_file.clone()),
        }],
        backup_existing: true,
        backup_root: None,
    };

    let cancel = AtomicBool::new(false);
    let mut stages = Vec::new();
    let outcome = execute_transfer(&job, &mut ftp, &cancel, &mut |ev| {
        stages.push(ev.stage);
    })
    .unwrap();

    assert_eq!(outcome.files_installed.len(), 1);
    assert_eq!(outcome.files_backed_up, vec![backup_file.clone()]);
    assert_eq!(std::fs::read(&backup_file).unwrap(), b"ORIGINAL-EBOOT");
    assert_eq!(
        server
            .files
            .lock()
            .unwrap()
            .get("/dev_hdd0/game/BLUS30377/USRDIR/EBOOT.BIN")
            .unwrap(),
        b"MODDED-EBOOT-V2"
    );
    assert!(stages.contains(&TransferStage::BackingUp));
    assert!(stages.contains(&TransferStage::Installing));
    assert_eq!(stages.last(), Some(&TransferStage::Completed));

    // Uninstall removes remote file cleanly.
    let removed = execute_uninstall(
        &["/dev_hdd0/game/BLUS30377/USRDIR/EBOOT.BIN".into()],
        &mut ftp,
        &cancel,
        &mut |_| {},
    )
    .unwrap();
    assert_eq!(removed, 1);
    assert!(
        !ftp.file_exists("/dev_hdd0/game/BLUS30377/USRDIR/EBOOT.BIN")
            .unwrap()
    );

    ftp.quit();
    let _ = std::fs::remove_dir_all(tmp);
}

#[test]
fn webman_ps3mapi_and_screenshot_upload_work_against_fake_server() {
    let srv = FakeHttpServer::start();
    let wm = WebManClient::new("127.0.0.1", srv.port).unwrap();

    let info = wm.fetch_console_info().unwrap();
    assert_eq!(info.temps.cpu_c, Some(58));
    assert_eq!(info.temps.gpu_c, Some(52));
    assert_eq!(info.temps.fan_percent, Some(35));
    assert_eq!(
        info.idps.as_deref(),
        Some("000000010085000B100456789ABCDEF0")
    );
    assert_eq!(
        info.psid.as_deref(),
        Some("11223344556677889900AABBCCDDEEFF")
    );

    let games = wm.list_games().unwrap();
    assert_eq!(games.len(), 1);
    assert_eq!(games[0].title_id, "BLUS30377");
    assert_eq!(games[0].title, "Modern Warfare 2");

    wm.ring_buzzer(BuzzerMode::Double).unwrap();
    wm.set_led(LedColor::Green, LedMode::BlinkFast).unwrap();
    wm.notify("ModDeck connected").unwrap();
    wm.mount_game("/dev_hdd0/GAMES/BLUS30377-[MW2]").unwrap();
    wm.unmount_game().unwrap();
    wm.power(ConsolePowerAction::SoftReboot).unwrap();

    // PS3MAPI IDPS/PSID set + memory get/set (TODO.MD §3 unlocked).
    wm.set_idps("000000010085000B100456789ABCDEF0").unwrap();
    wm.set_psid("11223344556677889900AABBCCDDEEFF").unwrap();
    assert!(wm.set_idps("too-short").is_err());

    let mem = wm.get_memory(1234, 0x0010_0000, 4).unwrap();
    assert_eq!(mem, vec![0xDE, 0xAD, 0xBE, 0xEF]);
    wm.set_memory(1234, 0x0010_0000, &[0x60, 0x00, 0x00, 0x00])
        .unwrap();

    // Screenshot capture + upload (TODO.MD §3 item 4 unlocked).
    let png = wm.capture_screenshot().unwrap();
    assert!(png.starts_with(b"\x89PNG"));
    let upload = upload_screenshot(
        &format!("http://127.0.0.1:{}/upload", srv.port),
        "ps3_shot.png",
        "image/png",
        &png,
    )
    .unwrap();
    assert_eq!(upload.status_code, 200);
    assert_eq!(
        upload.response_url_or_body,
        "https://cdn.example.test/shots/shot-1.png"
    );

    let reqs = srv.requests.lock().unwrap();
    assert!(reqs.iter().any(|r| r.contains("/setidps.ps3mapi?idps1=")));
    assert!(
        reqs.iter()
            .any(|r| r.contains("/setmem.ps3mapi?proc=1234&addr=100000&val=60000000"))
    );
}

#[test]
fn ftp_download_failure_preserves_existing_local_file() {
    let server = FakeFtpServer::start(vec![]);
    let mut ftp = ConsoleFtpSession::connect(FtpConfig::ps3(
        "127.0.0.1",
        server.port,
        "anonymous",
        "anonymous",
    ))
    .unwrap();

    let tmp = std::env::temp_dir().join(format!("moddeck-ftp-dl-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&tmp);
    std::fs::create_dir_all(&tmp).unwrap();
    let dest = tmp.join("EBOOT.BIN");
    std::fs::write(&dest, b"PRECIOUS-ORIGINAL").unwrap();

    // RETR is rejected (550, no such remote file): the destination must keep
    // its previous contents and no partial temp files may be left behind.
    let cancel = AtomicBool::new(false);
    let err = ftp
        .download_file("/dev_hdd0/missing/EBOOT.BIN", &dest, &cancel, &mut |_| {})
        .unwrap_err();
    assert!(err.to_string().contains("RETR"));
    assert_eq!(std::fs::read(&dest).unwrap(), b"PRECIOUS-ORIGINAL");
    let leftovers: Vec<String> = std::fs::read_dir(&tmp)
        .unwrap()
        .map(|e| e.unwrap().file_name().to_string_lossy().into_owned())
        .filter(|n| n.contains("moddeck-partial"))
        .collect();
    assert!(leftovers.is_empty(), "partial files leaked: {leftovers:?}");

    ftp.quit();
    let _ = std::fs::remove_dir_all(tmp);
}

#[test]
fn ftp_rejects_pasv_reply_from_foreign_address() {
    // The fake advertises a data address that is not the control peer: the
    // client must refuse it (FTP bounce / SSRF) instead of connecting.
    let server = FakeFtpServer::start_with_pasv_ip(vec![], "10,9,9,9");
    let mut ftp = ConsoleFtpSession::connect(FtpConfig::ps3(
        "127.0.0.1",
        server.port,
        "anonymous",
        "anonymous",
    ))
    .unwrap();

    let cancel = AtomicBool::new(false);
    let err = ftp.list_dir("/dev_hdd0").unwrap_err();
    assert!(err.to_string().contains("PASV"), "got: {err}");
    let err = ftp
        .download_file(
            "/dev_hdd0/whatever.bin",
            &std::env::temp_dir().join("x.bin"),
            &cancel,
            &mut |_| {},
        )
        .unwrap_err();
    assert!(err.to_string().contains("PASV"), "got: {err}");

    ftp.quit();
}
