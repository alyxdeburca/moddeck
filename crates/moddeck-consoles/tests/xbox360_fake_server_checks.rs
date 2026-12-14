//! End-to-end tests for Xbox 360 XBDM, JRPC2, Dashlaunch, and TransferPipeline
//! against an in-process fake XBDM + JRPC2 TCP server (PLAN.md §9.2 / Phase 7).

use std::collections::HashMap;
use std::io::{BufRead, BufReader, Read, Write};
use std::net::{TcpListener, TcpStream};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::thread;

use moddeck_consoles::transfers::{PlannedFileTransfer, TransferJob, execute_transfer};
use moddeck_consoles::xbox360::{JrpcClient, LaunchIni, XNotifyType, XbdmClient, XbdmConfig};
use moddeck_core::console_service::{ConsoleFileService, ConsolePowerAction};

struct FakeXbdmServer {
    port: u16,
    files: Arc<Mutex<HashMap<String, Vec<u8>>>>,
    console_name: Arc<Mutex<String>>,
    memory: Arc<Mutex<HashMap<u32, Vec<u8>>>>,
    commands: Arc<Mutex<Vec<String>>>,
    stop: Arc<AtomicBool>,
}

impl FakeXbdmServer {
    fn start(initial_files: Vec<(&str, Vec<u8>)>) -> Self {
        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        listener.set_nonblocking(true).unwrap();

        let files: Arc<Mutex<HashMap<String, Vec<u8>>>> = Arc::new(Mutex::new(
            initial_files
                .into_iter()
                .map(|(k, v)| (k.to_string(), v))
                .collect(),
        ));
        let console_name = Arc::new(Mutex::new("ModDeck-RGH".to_string()));
        let memory = Arc::new(Mutex::new(HashMap::new()));
        let commands = Arc::new(Mutex::new(Vec::new()));
        let stop = Arc::new(AtomicBool::new(false));

        let f_bg = Arc::clone(&files);
        let n_bg = Arc::clone(&console_name);
        let m_bg = Arc::clone(&memory);
        let c_bg = Arc::clone(&commands);
        let s_bg = Arc::clone(&stop);

        thread::spawn(move || {
            while !s_bg.load(Ordering::Relaxed) {
                match listener.accept() {
                    Ok((stream, _)) => {
                        let f = Arc::clone(&f_bg);
                        let n = Arc::clone(&n_bg);
                        let m = Arc::clone(&m_bg);
                        let c = Arc::clone(&c_bg);
                        thread::spawn(move || handle_xbdm(stream, f, n, m, c));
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
            files,
            console_name,
            memory,
            commands,
            stop,
        }
    }
}

impl Drop for FakeXbdmServer {
    fn drop(&mut self) {
        self.stop.store(true, Ordering::Relaxed);
    }
}

fn handle_xbdm(
    stream: TcpStream,
    files: Arc<Mutex<HashMap<String, Vec<u8>>>>,
    console_name: Arc<Mutex<String>>,
    memory: Arc<Mutex<HashMap<u32, Vec<u8>>>>,
    commands: Arc<Mutex<Vec<String>>>,
) {
    let _ = stream.set_nonblocking(false);
    let mut reader = BufReader::new(stream.try_clone().unwrap());
    let mut writer = stream;
    let _ = write!(writer, "201- connected\r\n");
    let _ = writer.flush();

    loop {
        let mut line = String::new();
        match reader.read_line(&mut line) {
            Ok(0) | Err(_) => break,
            Ok(_) => {}
        }
        let cmd = line.trim().to_string();
        commands.lock().unwrap().push(cmd.clone());

        if cmd == "bye" {
            let _ = write!(writer, "200- bye\r\n");
            let _ = writer.flush();
            break;
        } else if cmd == "dbgname" {
            let name = console_name.lock().unwrap().clone();
            let _ = write!(writer, "200- {name}\r\n");
        } else if let Some(rest) = cmd.strip_prefix("dbgname name=\"") {
            let name = rest.trim_end_matches('"').to_string();
            *console_name.lock().unwrap() = name;
            let _ = write!(writer, "200- OK\r\n");
        } else if cmd == "drivelist" {
            let _ = write!(
                writer,
                "202- multiline response follows\r\ndrivename=\"Hdd1\"\r\ndrivename=\"Usb0\"\r\n.\r\n"
            );
        } else if let Some(rest) = cmd.strip_prefix("dirlist name=\"") {
            let dir = rest.trim_end_matches('"').trim_end_matches('\\');
            let prefix = format!("{dir}\\");
            let _ = write!(writer, "202- multiline response follows\r\n");
            let map = files.lock().unwrap();
            for (path, bytes) in map.iter() {
                if let Some(rel) = path.strip_prefix(&prefix)
                    && !rel.contains('\\')
                {
                    let _ = write!(
                        writer,
                        "name=\"{rel}\" sizehi=0x0 sizelo=0x{:X}\r\n",
                        bytes.len()
                    );
                }
            }
            let _ = write!(writer, ".\r\n");
        } else if let Some(rest) = cmd.strip_prefix("getfileattributes name=\"") {
            let path = rest.trim_end_matches('"');
            if files.lock().unwrap().contains_key(path) {
                let _ = write!(writer, "200- OK\r\n");
            } else {
                let _ = write!(writer, "402- file not found\r\n");
            }
        } else if cmd.starts_with("mkdir ") {
            let _ = write!(writer, "200- OK\r\n");
        } else if let Some(rest) = cmd.strip_prefix("sendfile name=\"") {
            if let Some((path, len_part)) = rest.split_once("\" length=0x") {
                let len = usize::from_str_radix(len_part.trim(), 16).unwrap_or(0);
                let _ = write!(writer, "204- send binary data\r\n");
                let _ = writer.flush();
                let mut buf = vec![0u8; len];
                if reader.read_exact(&mut buf).is_ok() {
                    files.lock().unwrap().insert(path.to_string(), buf);
                    let _ = write!(writer, "200- OK\r\n");
                } else {
                    break;
                }
            }
        } else if let Some(rest) = cmd.strip_prefix("getfile name=\"") {
            let path = rest.trim_end_matches('"');
            let maybe = files.lock().unwrap().get(path).cloned();
            if let Some(payload) = maybe {
                let _ = write!(writer, "203- binary response follows\r\n");
                let _ = writer.write_all(&(payload.len() as u32).to_le_bytes());
                let _ = writer.write_all(&payload);
            } else {
                let _ = write!(writer, "402- file not found\r\n");
            }
        } else if let Some(rest) = cmd.strip_prefix("delete name=\"") {
            let path = rest.split('"').next().unwrap_or("");
            files.lock().unwrap().remove(path);
            let _ = write!(writer, "200- OK\r\n");
        } else if let Some(rest) = cmd.strip_prefix("rename name=\"") {
            if let Some((from, to_part)) = rest.split_once("\" newname=\"") {
                let to = to_part.trim_end_matches('"');
                let mut map = files.lock().unwrap();
                if let Some(v) = map.remove(from) {
                    map.insert(to.to_string(), v);
                }
                let _ = write!(writer, "200- OK\r\n");
            }
        } else if let Some(rest) = cmd.strip_prefix("setmem addr=0x") {
            if let Some((addr_hex, data_hex)) = rest.split_once(" data=") {
                let addr = u32::from_str_radix(addr_hex, 16).unwrap_or(0);
                let mut bytes = Vec::new();
                for pair in data_hex.as_bytes().as_chunks::<2>().0 {
                    if let Ok(s) = std::str::from_utf8(pair)
                        && let Ok(b) = u8::from_str_radix(s, 16)
                    {
                        bytes.push(b);
                    }
                }
                memory.lock().unwrap().insert(addr, bytes);
                let _ = write!(writer, "200- OK\r\n");
            }
        } else if let Some(rest) = cmd.strip_prefix("getmem addr=0x") {
            let addr_hex = rest.split_whitespace().next().unwrap_or("0");
            let addr = u32::from_str_radix(addr_hex, 16).unwrap_or(0);
            let hex: String = memory
                .lock()
                .unwrap()
                .get(&addr)
                .cloned()
                .unwrap_or_else(|| vec![0xDE, 0xAD, 0xBE, 0xEF])
                .iter()
                .map(|b| format!("{b:02X}"))
                .collect();
            let _ = write!(writer, "202- multiline response follows\r\n{hex}\r\n.\r\n");
        } else if cmd == "screenshot" {
            let fake = b"XBDM-FRAMEBUFFER-DATA";
            let _ = write!(writer, "203- binary response follows\r\n");
            let _ = writer.write_all(&(fake.len() as u32).to_le_bytes());
            let _ = writer.write_all(fake);
        } else if cmd.starts_with("magicboot") || cmd == "shutdown" {
            let _ = write!(writer, "200- OK\r\n");
        } else if cmd.starts_with("consolefeatures ver=2 type=10") {
            let _ = write!(writer, "200- 11223344556677889900AABBCCDDEEFF\r\n");
        } else if cmd.starts_with("consolefeatures ver=2 type=16") {
            let _ = write!(writer, "200- 41560817\r\n");
        } else if cmd.starts_with("consolefeatures ver=2 type=15") {
            if cmd.contains("1/0") {
                let _ = write!(writer, "200- 0x38\r\n"); // 56 C
            } else {
                let _ = write!(writer, "200- 0x34\r\n"); // 52 C
            }
        } else if cmd.starts_with("consolefeatures ") {
            let _ = write!(writer, "200- OK\r\n");
        } else {
            let _ = write!(writer, "400- unknown command\r\n");
        }
        let _ = writer.flush();
    }
}

#[test]
fn xbdm_file_service_dashlaunch_and_jrpc2_end_to_end() {
    let server = FakeXbdmServer::start(vec![(
        r"Hdd1:\launch.ini",
        b"[Plugins]\r\nplugin1 = Hdd1:\\xbdm.xex\r\n".to_vec(),
    )]);

    let mut xbdm = XbdmClient::connect(XbdmConfig::new("127.0.0.1", server.port)).unwrap();
    xbdm.ping().unwrap();
    assert_eq!(xbdm.get_console_name().unwrap(), "ModDeck-RGH");
    xbdm.set_console_name("LivingRoom-360").unwrap();
    assert_eq!(xbdm.get_console_name().unwrap(), "LivingRoom-360");

    let drives = xbdm.list_drives().unwrap();
    assert_eq!(drives, vec![r"Hdd1:\", r"Usb0:\"]);

    let root = xbdm.list_dir(r"Hdd1:\").unwrap();
    assert_eq!(root.len(), 1);
    assert_eq!(root[0].name, "launch.ini");
    // HDD:\ alias seamlessly resolves to Hdd1:\ when drivelist reports Hdd1.
    let aliased_root = xbdm.list_dir(r"HDD:\").unwrap();
    assert_eq!(aliased_root.len(), 1);
    assert_eq!(aliased_root[0].name, "launch.ini");

    // Dashlaunch round-trip over XBDM.
    let mut ini = LaunchIni::read_from_console(&mut xbdm, r"Hdd1:\launch.ini").unwrap();
    assert_eq!(ini.get("Plugins", "plugin1"), Some(r"Hdd1:\xbdm.xex"));
    ini.set("Plugins", "plugin2", r"Hdd1:\JRPC2.xex");
    ini.write_to_console(&mut xbdm, r"Hdd1:\launch.ini")
        .unwrap();
    let mods = xbdm.list_modules().unwrap();
    assert_eq!(mods.len(), 2);
    assert_eq!(mods[0].name, r"Hdd1:\xbdm.xex");
    assert_eq!(mods[1].name, r"Hdd1:\JRPC2.xex");
    let updated = String::from_utf8(
        server
            .files
            .lock()
            .unwrap()
            .get(r"Hdd1:\launch.ini")
            .unwrap()
            .clone(),
    )
    .unwrap();
    assert!(updated.contains(r"plugin2 = Hdd1:\JRPC2.xex"));

    // Transfer pipeline running natively over XBDM.
    let tmp = std::env::temp_dir().join(format!("moddeck-xbdm-xfer-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&tmp);
    std::fs::create_dir_all(&tmp).unwrap();
    let local_xex = tmp.join("trainer.xex");
    std::fs::write(&local_xex, b"XEX2-TRAINER").unwrap();
    let job = TransferJob {
        title: "MW2 Trainer".into(),
        download_url: None,
        local_archive_path: None,
        extract_dir: None,
        remote_base_dir: None,
        explicit_files: vec![PlannedFileTransfer {
            local_path: local_xex,
            remote_path: r"Hdd1:\Trainers\MW2\trainer.xex".into(),
            backup_local_path: None,
        }],
        backup_existing: false,
        backup_root: None,
    };
    let cancel = AtomicBool::new(false);
    let outcome = execute_transfer(&job, &mut xbdm, &cancel, &mut |_| {}).unwrap();
    assert_eq!(
        outcome.files_installed,
        vec![r"Hdd1:\Trainers\MW2\trainer.xex"]
    );

    // Screenshot & power.
    let fb = xbdm.capture_screenshot().unwrap();
    assert_eq!(fb, b"XBDM-FRAMEBUFFER-DATA");
    xbdm.power(ConsolePowerAction::SoftReboot).unwrap();

    // JRPC2 queries, XNotify, module load, and XUID spoofing.
    let mut jrpc = JrpcClient::from_xbdm(xbdm);
    assert_eq!(
        jrpc.get_cpu_key().unwrap(),
        "11223344556677889900AABBCCDDEEFF"
    );
    assert_eq!(jrpc.get_current_title_id().unwrap(), "41560817");
    let temps = jrpc.get_temps().unwrap();
    assert_eq!(temps.cpu_c, Some(56));
    assert_eq!(temps.gpu_c, Some(52));

    jrpc.xnotify("ModDeck Connected", XNotifyType::XboxLogo)
        .unwrap();
    jrpc.load_module(r"Hdd1:\ModMenu.xex").unwrap();
    jrpc.spoof_xuid(0x838B_A820, "0009000012345678").unwrap();
    let readback = jrpc.read_memory(0x838B_A820, 8).unwrap();
    assert_eq!(
        readback,
        vec![0x00, 0x09, 0x00, 0x00, 0x12, 0x34, 0x56, 0x78]
    );

    jrpc.into_xbdm().bye();
    assert_eq!(*server.console_name.lock().unwrap(), "LivingRoom-360");
    assert!(server.memory.lock().unwrap().contains_key(&0x838B_A820));
    assert!(
        server
            .commands
            .lock()
            .unwrap()
            .iter()
            .any(|c| c.starts_with("consolefeatures ver=2 type=12"))
    );
    let _ = std::fs::remove_dir_all(tmp);
}
