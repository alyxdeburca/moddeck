//! Xbox 360 JRPC2 client — TCP port 730 / 55555 (PLAN.md §9.2).
//!
//! Talks to the JRPC2 Dashlaunch plugin (`consolefeatures` over XBDM or direct
//! JRPC2 socket), unlocking TODO.MD §2:
//! - Console temps, CPU key, active Title ID
//! - XNotify on-screen notifications
//! - XUID spoofing (`XuidGameSpoofer`)
//! - Live trainer / memory read & write

use anyhow::{Result, bail};
use moddeck_core::console_service::ConsoleTemps;

use super::xbdm::{XbdmClient, XbdmConfig};

/// Standard JRPC2 XNotify icon codes.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
#[repr(u32)]
pub enum XNotifyType {
    XboxLogo = 0,
    FlashingHappyFace = 14,
    FlashingFrowningFace = 15,
    FlashingXboxConsole = 34,
}

/// High-level JRPC2 controller backed by an [`XbdmClient`] connection.
pub struct JrpcClient {
    xbdm: XbdmClient,
}

impl JrpcClient {
    pub fn connect(host: impl Into<String>, port: u16) -> Result<Self> {
        let xbdm = XbdmClient::connect(XbdmConfig::new(host, port))?;
        Ok(Self { xbdm })
    }

    pub fn from_xbdm(xbdm: XbdmClient) -> Self {
        Self { xbdm }
    }

    pub fn into_xbdm(self) -> XbdmClient {
        self.xbdm
    }

    /// Queries the console's 32-hex-character CPU key (`consolefeatures ver=2 type=10`).
    pub fn get_cpu_key(&mut self) -> Result<String> {
        let (code, msg) = self
            .xbdm
            .send_command("consolefeatures ver=2 type=10 params=\"A\\0\\A\\0\\\"")?;
        if code != 200 {
            bail!("JRPC2 get_cpu_key failed ({code}): {msg}");
        }
        validate_jrpc_body(&msg, "get_cpu_key")?;
        let key = msg.trim().to_ascii_uppercase();
        if key.len() != 32 || !key.chars().all(|c| c.is_ascii_hexdigit()) {
            bail!("JRPC2 get_cpu_key returned a malformed CPU key: {msg:?}");
        }
        Ok(key)
    }

    /// Queries the currently running Title ID (`consolefeatures ver=2 type=16`).
    pub fn get_current_title_id(&mut self) -> Result<String> {
        let (code, msg) = self
            .xbdm
            .send_command("consolefeatures ver=2 type=16 params=\"A\\0\\A\\0\\\"")?;
        if code != 200 {
            bail!("JRPC2 get_current_title_id failed ({code}): {msg}");
        }
        validate_jrpc_body(&msg, "get_current_title_id")?;
        let title_id = msg.trim().to_ascii_uppercase();
        if title_id.len() != 8 || !title_id.chars().all(|c| c.is_ascii_hexdigit()) {
            bail!("JRPC2 get_current_title_id returned a malformed Title ID: {msg:?}");
        }
        Ok(title_id)
    }

    /// Queries CPU & GPU temperatures (`consolefeatures ver=2 type=15`).
    pub fn get_temps(&mut self) -> Result<ConsoleTemps> {
        let cpu = self.query_single_temp(0);
        let gpu = self.query_single_temp(1);
        let (cpu_c, gpu_c) = match (cpu, gpu) {
            // Both sensors failing is a connection/plugin problem, not a
            // "no sensors" condition — surface it to the caller.
            (Err(e), Err(_)) => return Err(e),
            (cpu, gpu) => (cpu.ok(), gpu.ok()),
        };
        Ok(ConsoleTemps {
            cpu_c,
            gpu_c,
            fan_percent: None,
            raw_summary: format!(
                "CPU: {}°C · GPU: {}°C",
                cpu_c.map(|v| v.to_string()).unwrap_or_else(|| "—".into()),
                gpu_c.map(|v| v.to_string()).unwrap_or_else(|| "—".into()),
            ),
        })
    }

    fn query_single_temp(&mut self, sensor: u32) -> Result<u32> {
        let (code, msg) = self.xbdm.send_command(&format!(
            "consolefeatures ver=2 type=15 params=\"A\\0\\A\\1\\1\\{sensor}\\\""
        ))?;
        if code != 200 {
            bail!("JRPC2 temp query failed ({code}): {msg}");
        }
        validate_jrpc_body(&msg, "get_temps")?;
        // JRPC2 temperature replies are hexadecimal values (optionally 0x-prefixed).
        let clean = msg.trim();
        let clean = clean
            .strip_prefix("0x")
            .or_else(|| clean.strip_prefix("0X"))
            .unwrap_or(clean);
        u32::from_str_radix(clean, 16)
            .map_err(|e| anyhow::anyhow!("parsing JRPC temp {msg:?}: {e}"))
    }

    /// Displays an XNotify toast on the Xbox 360 HUD (`consolefeatures ver=2 type=12`).
    pub fn xnotify(&mut self, message: &str, icon: XNotifyType) -> Result<()> {
        let hex_msg: String = message.bytes().map(|b| format!("{b:02X}")).collect();
        let len = message.len();
        let (code, resp) = self.xbdm.send_command(&format!(
            "consolefeatures ver=2 type=12 params=\"A\\0\\A\\2\\2/{len}\\{hex_msg}\\1\\{}\\\"",
            icon as u32
        ))?;
        if code != 200 {
            bail!("JRPC2 xnotify failed ({code}): {resp}");
        }
        validate_jrpc_body(&resp, "xnotify")?;
        Ok(())
    }

    /// Loads a `.xex` kernel/system module via JRPC2 (`XexLoadImage`).
    ///
    /// NOT IMPLEMENTED, deliberately. The JRPC2 wire protocol has no
    /// module-load feature: in `consolefeatures ver=2 type=N`, `type` is either
    /// a built-in plugin function ID (9 = ResolveFunction, 10 = GetCPUKey,
    /// 11 = Shutdown, 12 = XNotify, 15 = GetTemperature, 16 = GetTitleId, …)
    /// or — for native `Call`s — the *return-type* marker (0 = void …
    /// 8 = uint64), per the reference `JRPC.cs` client. The previous
    /// implementation sent `type=8` with target address `A\0`, i.e. a native
    /// call to address 0: it can never load a module and may fault the
    /// console. Doing this properly would require `ResolveFunction` plus a
    /// native `Call` with a verified kernel export ordinal/signature, which
    /// cannot be determined reliably from this repo — so refuse explicitly
    /// instead of sending a bogus command.
    pub fn load_module(&mut self, module_path: &str) -> Result<()> {
        let path = super::xbdm::normalize_xbox_path(module_path)?;
        bail!(
            "JRPC2 module loading is not supported: the `consolefeatures` protocol has no verified XexLoadImage feature (refused to send a bogus native call for {path:?})"
        );
    }

    /// Spoofs a 16-hex-character XUID at the specified title memory address.
    pub fn spoof_xuid(&mut self, address: u32, xuid_hex: &str) -> Result<()> {
        let clean: String = xuid_hex
            .chars()
            .filter(|c| !c.is_whitespace() && *c != '-')
            .collect();
        if clean.len() != 16 || !clean.chars().all(|c| c.is_ascii_hexdigit()) {
            bail!(
                "XUID must be 16 hexadecimal characters (got {})",
                clean.len()
            );
        }
        let mut bytes = Vec::with_capacity(8);
        for chunk in clean.as_bytes().as_chunks::<2>().0 {
            bytes.push(u8::from_str_radix(std::str::from_utf8(chunk)?, 16)?);
        }
        self.xbdm.set_memory(address, &bytes)
    }

    /// Launches an Xbox 360 `.xex` title via XBDM `magicboot`.
    pub fn launch_title(&mut self, xex_path: &str, directory: &str) -> Result<()> {
        self.xbdm.launch_xex(xex_path, directory)
    }

    /// Reads memory for live trainers.
    pub fn read_memory(&mut self, address: u32, length: usize) -> Result<Vec<u8>> {
        self.xbdm.get_memory(address, length)
    }

    /// Writes memory for live trainers.
    pub fn write_memory(&mut self, address: u32, data: &[u8]) -> Result<()> {
        self.xbdm.set_memory(address, data)
    }
}

/// JRPC2 reports plugin-level failures in the response *body*, not just via the
/// status line: `error=...` from the plugin, or stock XBDM `DEBUG` output when
/// the JRPC2 plugin is absent. Parity with the reference `JRPC.SendCommand`.
fn validate_jrpc_body(msg: &str, cmd: &str) -> Result<()> {
    let trimmed = msg.trim();
    if trimmed.is_empty() {
        bail!("JRPC2 `{cmd}` returned an empty response (plugin absent?)");
    }
    if trimmed.contains("error=") {
        bail!("JRPC2 `{cmd}` failed: {trimmed}");
    }
    if trimmed.contains("DEBUG") {
        bail!("JRPC2 plugin is not installed on the console (`{cmd}` got stock XBDM output)");
    }
    Ok(())
}
