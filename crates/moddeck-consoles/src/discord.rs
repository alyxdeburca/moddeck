//! Native cross-platform Discord Rich Presence IPC client (PLAN.md §7 — unlocks TODO.MD §5).
//!
//! Speaks Discord's local IPC protocol directly with zero external dependencies:
//! - **Linux & macOS** (`#[cfg(unix)]`): Unix domain sockets
//!   (`$XDG_RUNTIME_DIR/discord-ipc-0..9`, `$TMPDIR/discord-ipc-0..9`, Flatpak/Snap variants)
//! - **Windows** (`#[cfg(windows)]`): Named pipes (`\\.\pipe\discord-ipc-0..9`)
//!
//! Fails gracefully when Discord is not running.

use std::io::{Read, Write};
use std::path::PathBuf;
use std::time::{SystemTime, UNIX_EPOCH};

use anyhow::{Result, bail};
use serde_json::json;

/// Default ModDeck Discord Application Client ID.
pub const DEFAULT_DISCORD_APP_ID: &str = "1316859201447432222";

const OP_HANDSHAKE: u32 = 0;
const OP_FRAME: u32 = 1;
const OP_CLOSE: u32 = 2;

/// Activity presence payload shown on Discord.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct PresenceActivity {
    pub details: String,
    pub state: String,
    pub large_image_key: String,
    pub large_image_text: String,
    pub start_timestamp: Option<u64>,
}

impl PresenceActivity {
    pub fn browsing(page_title: &str, platform_label: &str) -> Self {
        let now = SystemTime::now()
            .duration_since(UNIX_EPOCH)
            .map(|d| d.as_secs())
            .ok();
        Self {
            details: format!("Browsing {page_title}"),
            state: format!("ModDeck · {platform_label}"),
            large_image_key: "moddeck".to_string(),
            large_image_text: "ModDeck Console Mod Manager".to_string(),
            start_timestamp: now,
        }
    }
}

/// Encodes one Discord IPC frame (`[opcode: u32 LE][len: u32 LE][json bytes]`).
pub fn encode_ipc_frame(opcode: u32, payload: &serde_json::Value) -> Result<Vec<u8>> {
    let bytes = serde_json::to_vec(payload)?;
    let mut frame = Vec::with_capacity(8 + bytes.len());
    frame.extend_from_slice(&opcode.to_le_bytes());
    frame.extend_from_slice(&(bytes.len() as u32).to_le_bytes());
    frame.extend_from_slice(&bytes);
    Ok(frame)
}

/// Decodes one Discord IPC frame from a reader.
pub fn decode_ipc_frame(reader: &mut dyn Read) -> Result<(u32, serde_json::Value)> {
    let mut header = [0u8; 8];
    reader.read_exact(&mut header)?;
    let opcode = u32::from_le_bytes(header[0..4].try_into()?);
    let len = u32::from_le_bytes(header[4..8].try_into()?) as usize;
    if len > 1024 * 1024 {
        bail!("Discord IPC frame length {len} exceeds 1 MiB safety cap");
    }
    let mut payload = vec![0u8; len];
    reader.read_exact(&mut payload)?;
    let json = serde_json::from_slice(&payload)?;
    Ok((opcode, json))
}

/// Returns candidate Unix socket paths where Discord listens on Linux & macOS.
pub fn candidate_socket_paths() -> Vec<PathBuf> {
    let mut bases = Vec::new();
    for var in ["XDG_RUNTIME_DIR", "TMPDIR", "TMP", "TEMP"] {
        if let Ok(val) = std::env::var(var)
            && !val.trim().is_empty()
        {
            let base = PathBuf::from(val);
            bases.push(base.clone());
            bases.push(base.join("app/com.discordapp.Discord"));
            bases.push(base.join("snap.discord"));
        }
    }
    bases.push(PathBuf::from("/tmp"));

    let mut out = Vec::new();
    for base in bases {
        for idx in 0..10 {
            out.push(base.join(format!("discord-ipc-{idx}")));
        }
    }
    out
}

/// Returns candidate Windows named pipe paths where Discord listens.
pub fn candidate_windows_pipes() -> Vec<String> {
    (0..10)
        .map(|idx| format!(r"\\.\pipe\discord-ipc-{idx}"))
        .collect()
}

#[cfg(unix)]
type IpcStream = std::os::unix::net::UnixStream;
#[cfg(windows)]
type IpcStream = std::fs::File;

/// Connected Discord Rich Presence IPC client (Linux, macOS, and Windows).
pub struct DiscordRpcClient {
    stream: IpcStream,
    nonce: u64,
}

impl DiscordRpcClient {
    /// Connects to the first available Discord IPC endpoint and completes handshake.
    pub fn connect(client_id: &str) -> Result<Self> {
        #[cfg(unix)]
        {
            for path in candidate_socket_paths() {
                if path.exists()
                    && let Ok(client) = Self::connect_path(&path, client_id)
                {
                    return Ok(client);
                }
            }
            bail!("Discord IPC socket not found (is Discord running?)")
        }
        #[cfg(windows)]
        {
            for pipe in candidate_windows_pipes() {
                if let Ok(mut stream) = std::fs::OpenOptions::new()
                    .read(true)
                    .write(true)
                    .open(&pipe)
                {
                    let handshake =
                        encode_ipc_frame(OP_HANDSHAKE, &json!({ "v": 1, "client_id": client_id }))?;
                    if stream.write_all(&handshake).is_ok()
                        && stream.flush().is_ok()
                        && decode_ipc_frame(&mut stream).is_ok()
                    {
                        return Ok(Self { stream, nonce: 1 });
                    }
                }
            }
            bail!("Discord named pipe not found (is Discord running?)")
        }
    }

    /// Connects to a specific Unix socket path (used on Unix and by unit tests).
    #[cfg(unix)]
    pub fn connect_path(path: &std::path::Path, client_id: &str) -> Result<Self> {
        use anyhow::Context;
        use std::time::Duration;

        let mut stream = std::os::unix::net::UnixStream::connect(path)
            .with_context(|| format!("connecting Discord IPC socket {}", path.display()))?;
        stream.set_read_timeout(Some(Duration::from_secs(3)))?;
        stream.set_write_timeout(Some(Duration::from_secs(3)))?;

        let handshake = encode_ipc_frame(OP_HANDSHAKE, &json!({ "v": 1, "client_id": client_id }))?;
        stream.write_all(&handshake)?;
        stream.flush()?;

        let (_op, _reply) = decode_ipc_frame(&mut stream)?;
        Ok(Self { stream, nonce: 1 })
    }

    pub fn set_activity(&mut self, activity: &PresenceActivity) -> Result<()> {
        let nonce = self.nonce.to_string();
        self.nonce += 1;
        let mut act = json!({
            "details": activity.details,
            "state": activity.state,
            "assets": {
                "large_image": activity.large_image_key,
                "large_text": activity.large_image_text,
            }
        });
        if let Some(ts) = activity.start_timestamp {
            act["timestamps"] = json!({ "start": ts });
        }
        let payload = json!({
            "cmd": "SET_ACTIVITY",
            "args": {
                "pid": std::process::id(),
                "activity": act,
            },
            "nonce": nonce,
        });
        let frame = encode_ipc_frame(OP_FRAME, &payload)?;
        self.stream.write_all(&frame)?;
        self.stream.flush()?;
        let _ = decode_ipc_frame(&mut self.stream)?;
        Ok(())
    }

    pub fn clear_activity(&mut self) -> Result<()> {
        let nonce = self.nonce.to_string();
        self.nonce += 1;
        let payload = json!({
            "cmd": "SET_ACTIVITY",
            "args": { "pid": std::process::id() },
            "nonce": nonce,
        });
        let frame = encode_ipc_frame(OP_FRAME, &payload)?;
        self.stream.write_all(&frame)?;
        self.stream.flush()?;
        let _ = decode_ipc_frame(&mut self.stream)?;
        Ok(())
    }

    pub fn close(mut self) {
        if let Ok(frame) = encode_ipc_frame(OP_CLOSE, &json!({})) {
            let _ = self.stream.write_all(&frame);
            let _ = self.stream.flush();
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn windows_pipe_candidates_cover_0_through_9() {
        let pipes = candidate_windows_pipes();
        assert_eq!(pipes.len(), 10);
        assert_eq!(pipes[0], r"\\.\pipe\discord-ipc-0");
        assert_eq!(pipes[9], r"\\.\pipe\discord-ipc-9");
    }

    #[cfg(unix)]
    #[test]
    fn discord_ipc_handshake_and_set_activity_round_trip() {
        use std::os::unix::net::UnixListener;
        use std::thread;

        let sock_path = std::env::temp_dir().join(format!(
            "moddeck-discord-ipc-test-{}.sock",
            std::process::id()
        ));
        let _ = std::fs::remove_file(&sock_path);
        let listener = UnixListener::bind(&sock_path).unwrap();

        let server = thread::spawn(move || {
            let (mut conn, _) = listener.accept().unwrap();
            let (op0, hs) = decode_ipc_frame(&mut conn).unwrap();
            assert_eq!(op0, OP_HANDSHAKE);
            assert_eq!(hs["client_id"], DEFAULT_DISCORD_APP_ID);
            let ready =
                encode_ipc_frame(OP_FRAME, &json!({"cmd":"DISPATCH","evt":"READY"})).unwrap();
            conn.write_all(&ready).unwrap();

            let (op1, set) = decode_ipc_frame(&mut conn).unwrap();
            assert_eq!(op1, OP_FRAME);
            assert_eq!(set["cmd"], "SET_ACTIVITY");
            assert_eq!(set["args"]["activity"]["details"], "Browsing Game Mods");
            let ok = encode_ipc_frame(OP_FRAME, &json!({"cmd":"SET_ACTIVITY","evt":null})).unwrap();
            conn.write_all(&ok).unwrap();
        });

        let mut client =
            DiscordRpcClient::connect_path(&sock_path, DEFAULT_DISCORD_APP_ID).unwrap();
        client
            .set_activity(&PresenceActivity::browsing("Game Mods", "PlayStation 3"))
            .unwrap();
        client.close();
        server.join().unwrap();
        let _ = std::fs::remove_file(&sock_path);
    }
}
