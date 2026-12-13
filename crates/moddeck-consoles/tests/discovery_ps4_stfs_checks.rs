//! Integration tests for Milestone 1 additions:
//! - LAN console auto-discovery (`discovery::scan_custom_endpoints`)
//! - PS4 Remote Package Installer + local HTTP range server (`ps4::Ps4RemotePkgClient`)
//! - STFS embedded file table, file extraction, and L0 hash-tree recalculation
//! - PS3MAPI process parsing & TransferPlaceholders resolution

use std::io::{BufRead, BufReader, Read, Write};
use std::net::TcpListener;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::thread;
use std::time::Duration;

use moddeck_consoles::discovery::{ProbeKind, scan_custom_endpoints};
use moddeck_consoles::ps3::webman::parse_ps3mapi_processes;
use moddeck_consoles::ps4::Ps4RemotePkgClient;
use moddeck_consoles::transfers::{TransferPlaceholders, resolve_install_path};
use moddeck_consoles::xbox360::stfs::{
    extract_stfs_file, list_stfs_files, parse_stfs_metadata, rehash_stfs_l0_table,
    stfs_data_block_offset,
};
use moddeck_core::enums::Platform;

#[test]
fn lan_discovery_detects_xbdm_webman_and_ps4_rpi() {
    // 1. Mock XBDM server.
    let xbdm_l = TcpListener::bind("127.0.0.1:0").unwrap();
    let xbdm_port = xbdm_l.local_addr().unwrap().port();
    thread::spawn(move || {
        if let Ok((mut s, _)) = xbdm_l.accept() {
            let _ = write!(s, "201- connected\r\n");
            let _ = s.flush();
            let mut r = BufReader::new(s.try_clone().unwrap());
            let mut line = String::new();
            let _ = r.read_line(&mut line);
            if line.trim() == "dbgname" {
                let _ = write!(s, "200- Arcade-RGH\r\n");
                let _ = s.flush();
            }
        }
    });

    // 2. Mock PS3 webMAN server.
    let wm_l = TcpListener::bind("127.0.0.1:0").unwrap();
    let wm_port = wm_l.local_addr().unwrap().port();
    thread::spawn(move || {
        if let Ok((mut s, _)) = wm_l.accept() {
            let mut buf = [0u8; 512];
            let _ = s.read(&mut buf);
            let _ = write!(
                s,
                "HTTP/1.0 200 OK\r\nContent-Type: text/html\r\n\r\nCPU: 59C RSX: 54C"
            );
            let _ = s.flush();
        }
    });

    // 3. Mock PS4 RPI server.
    let rpi_l = TcpListener::bind("127.0.0.1:0").unwrap();
    let rpi_port = rpi_l.local_addr().unwrap().port();
    thread::spawn(move || {
        if let Ok((mut s, _)) = rpi_l.accept() {
            let mut buf = [0u8; 512];
            let _ = s.read(&mut buf);
            let _ = write!(
                s,
                "HTTP/1.0 200 OK\r\nContent-Type: application/json\r\n\r\n{{\"status\":\"success\",\"exists\":\"false\"}}"
            );
            let _ = s.flush();
        }
    });

    let found = scan_custom_endpoints(
        &[
            ("127.0.0.1".into(), xbdm_port, ProbeKind::XboxXbdm),
            ("127.0.0.1".into(), wm_port, ProbeKind::Ps3WebMan),
            ("127.0.0.1".into(), rpi_port, ProbeKind::Ps4Rpi),
        ],
        Duration::from_secs(2),
    );
    assert_eq!(found.len(), 3);
    assert!(
        found
            .iter()
            .any(|c| c.platform == Platform::Xbox360 && c.name == "Arcade-RGH")
    );
    assert!(found.iter().any(|c| c.platform == Platform::Ps3));
    assert!(
        found
            .iter()
            .any(|c| c.platform == Platform::Ps4 && c.goldhen)
    );
}

#[test]
fn ps4_remote_pkg_installer_streams_local_pkg_and_manages_tasks() {
    let listener = TcpListener::bind("127.0.0.1:0").unwrap();
    let port = listener.local_addr().unwrap().port();
    listener.set_nonblocking(true).unwrap();

    let stop = Arc::new(AtomicBool::new(false));
    let downloaded_from_local = Arc::new(Mutex::new(Vec::<u8>::new()));
    let stop_bg = Arc::clone(&stop);
    let dl_bg = Arc::clone(&downloaded_from_local);

    thread::spawn(move || {
        while !stop_bg.load(Ordering::Relaxed) {
            match listener.accept() {
                Ok((mut s, _)) => {
                    let _ = s.set_nonblocking(false);
                    let mut buf = vec![0u8; 4096];
                    let n = s.read(&mut buf).unwrap_or(0);
                    let req = String::from_utf8_lossy(&buf[..n]).to_string();
                    let path = req
                        .lines()
                        .next()
                        .and_then(|l| l.split_whitespace().nth(1))
                        .unwrap_or("/");
                    let body_str = req.split("\r\n\r\n").nth(1).unwrap_or("{}");
                    let body_json: serde_json::Value =
                        serde_json::from_str(body_str).unwrap_or_default();

                    let resp_body = match path {
                        "/api/is_exists" => r#"{"status":"success","exists":"true"}"#.to_string(),
                        "/api/install" => {
                            if let Some(url) = body_json
                                .get("packages")
                                .and_then(|p| p.as_array())
                                .and_then(|a| a.first())
                                .and_then(|v| v.as_str())
                                && url.starts_with("http://127.0.0.1:")
                                && let Ok(resp) = reqwest::blocking::get(url)
                                && let Ok(bytes) = resp.bytes()
                            {
                                *dl_bg.lock().unwrap() = bytes.to_vec();
                            }
                            r#"{"status":"success","task_id":42,"title":"Homebrew Store"}"#
                                .to_string()
                        }
                        "/api/get_task_progress" => {
                            r#"{"status":"success","bits":0,"error":0,"length":1024,"transferred":1024,"length_total":1024,"transferred_total":1024,"rest_sec":0}"#
                                .to_string()
                        }
                        _ => r#"{"status":"success"}"#.to_string(),
                    };

                    let _ = write!(
                        s,
                        "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {}\r\nConnection: close\r\n\r\n{}",
                        resp_body.len(),
                        resp_body
                    );
                    let _ = s.flush();
                }
                Err(e) if e.kind() == std::io::ErrorKind::WouldBlock => {
                    thread::sleep(Duration::from_millis(5));
                }
                Err(_) => break,
            }
        }
    });

    let rpi = Ps4RemotePkgClient::new("127.0.0.1", port).unwrap();
    assert!(rpi.is_exists("CUSA00001").unwrap());

    let tmp = std::env::temp_dir().join(format!("moddeck-ps4-rpi-{}.pkg", std::process::id()));
    std::fs::write(&tmp, b"PS4-PKG-STREAM-TEST").unwrap();

    let (resp, _srv) = rpi.install_local_pkg(&tmp, Some("127.0.0.1")).unwrap();
    assert_eq!(resp.task_id, 42);
    assert_eq!(
        *downloaded_from_local.lock().unwrap(),
        b"PS4-PKG-STREAM-TEST"
    );

    let prog = rpi.get_task_progress(42).unwrap();
    assert_eq!(prog.transferred_total, 1024);
    rpi.uninstall_game("CUSA00001").unwrap();
    rpi.uninstall_patch("CUSA00001").unwrap();
    rpi.uninstall_dlc("UP0001-CUSA00001_00-DLC0000000000001")
        .unwrap();

    stop.store(true, Ordering::Relaxed);
    let _ = std::fs::remove_file(&tmp);
}

#[test]
fn stfs_file_table_extraction_and_l0_rehash_work() {
    // Build a minimal 0xD000 STFS container:
    // 0x0000..0xA000 header, 0xA000..0xB000 L0 hash table,
    // 0xB000..0xC000 block 0 (file table), 0xC000..0xD000 block 1 ("save.dat").
    let mut buf = vec![0u8; 0xD000];
    buf[0..4].copy_from_slice(b"CON ");
    buf[0x340..0x344].copy_from_slice(&0xA000u32.to_be_bytes());
    // Volume descriptor: 1 file-table block at block 0, 2 allocated blocks.
    buf[0x37C..0x37E].copy_from_slice(&1u16.to_le_bytes());
    buf[0x37E..0x381].copy_from_slice(&[0, 0, 0]);
    buf[0x395..0x399].copy_from_slice(&2u32.to_be_bytes());

    // Write file entry for "save.dat" (8 bytes name, consecutive, 1 block, starts at block 1, size 11).
    let ft_off = stfs_data_block_offset(0xA000, 0);
    buf[ft_off..ft_off + 8].copy_from_slice(b"save.dat");
    buf[ft_off + 0x28] = 0x40 | 8; // consecutive + name len 8
    buf[ft_off + 0x29] = 1; // 1 block
    buf[ft_off + 0x2F] = 1; // start_block = 1
    buf[ft_off + 0x32..ft_off + 0x34].copy_from_slice(&(-1i16).to_be_bytes());
    buf[ft_off + 0x34..ft_off + 0x38].copy_from_slice(&11u32.to_be_bytes());

    let data_off = stfs_data_block_offset(0xA000, 1);
    buf[data_off..data_off + 11].copy_from_slice(b"HELLO-XBOX!");

    rehash_stfs_l0_table(&mut buf).unwrap();
    let files = list_stfs_files(&buf).unwrap();
    assert_eq!(files.len(), 1);
    assert_eq!(files[0].name, "save.dat");
    assert_eq!(files[0].size, 11);

    let extracted = extract_stfs_file(&buf, &files[0]).unwrap();
    assert_eq!(&extracted, b"HELLO-XBOX!");

    let meta = parse_stfs_metadata(&buf).unwrap();
    assert_eq!(meta.total_allocated_blocks, 2);
}

#[test]
fn ps3mapi_process_parser_and_transfer_placeholders_work() {
    let html = r#"<select name="proc"><option value="16908544">01020100_main_EBOOT.BIN</option><option value="16777216">vsh.self</option></select>"#;
    let procs = parse_ps3mapi_processes(html);
    assert_eq!(procs.len(), 2);
    assert_eq!(procs[0].pid, 16908544);
    assert_eq!(procs[0].name, "01020100_main_EBOOT.BIN");

    let ph = TransferPlaceholders {
        region: Some("BLUS30377".into()),
        user_id: Some("00000002".into()),
        usb_dev: Some("dev_usb001".into()),
    };
    assert_eq!(
        resolve_install_path("/dev_hdd0/game/{REGION}/USRDIR/EBOOT.BIN", &ph).unwrap(),
        "/dev_hdd0/game/BLUS30377/USRDIR/EBOOT.BIN"
    );
    assert_eq!(
        resolve_install_path("/dev_hdd0/home/{USERID}/savedata/{USBDEV}/save", &ph).unwrap(),
        "/dev_hdd0/home/00000002/savedata/dev_usb001/save"
    );
    assert!(
        resolve_install_path(
            "/dev_hdd0/game/{REGION}/EBOOT.BIN",
            &TransferPlaceholders::default()
        )
        .is_err()
    );
}
