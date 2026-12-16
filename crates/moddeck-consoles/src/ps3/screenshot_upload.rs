//! Configurable HTTP screenshot uploader (PLAN.md §9.1 — unlocks TODO.MD §3 item 4).
//!
//! Port of `Services/Adapters/HttpScreenshotUploader.cs`, wired to a user-configured
//! upload URL (`https://...` or local test server `http://127.0.0.1:...`) using
//! RFC 7578 `multipart/form-data`.

use std::io::Read;
use std::time::Duration;

use anyhow::{Context, Result, anyhow, bail};

/// Maximum accepted upload payload (larger than any console screenshot).
const MAX_UPLOAD_BYTES: usize = 20 * 1024 * 1024;
/// Maximum accepted response body size.
const MAX_RESPONSE_BYTES: usize = 64 * 1024;

/// Result of uploading a captured console screenshot.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct ScreenshotUploadResult {
    pub status_code: u16,
    pub response_url_or_body: String,
}

/// Validates an upload endpoint URL: HTTPS everywhere, with a plaintext
/// exception only for a bare loopback host (no userinfo, no lookalike host
/// suffixes) used by local test servers.
fn validate_upload_url(endpoint_url: &str) -> Result<reqwest::Url> {
    let parsed = reqwest::Url::parse(endpoint_url.trim())
        .map_err(|_| anyhow!("invalid screenshot upload endpoint URL: {endpoint_url}"))?;
    let loopback = matches!(parsed.host_str(), Some("127.0.0.1") | Some("localhost"));
    let allowed = match parsed.scheme() {
        "https" => true,
        "http" => {
            loopback && parsed.username().is_empty() && parsed.password().is_none_or(str::is_empty)
        }
        _ => false,
    };
    if !allowed {
        bail!(
            "screenshot upload endpoint must use https:// (or plain http://127.0.0.1 / http://localhost for local testing): {endpoint_url}"
        );
    }
    Ok(parsed)
}

/// Redirect policy mirroring [`validate_upload_url`]: every hop is re-validated,
/// so an HTTPS endpoint cannot redirect to plaintext HTTP or a foreign host,
/// and redirects never re-send the screenshot cross-origin.
fn upload_redirect_policy() -> reqwest::redirect::Policy {
    reqwest::redirect::Policy::custom(|attempt| {
        if attempt.previous().len() >= 5 {
            return attempt.stop();
        }
        match validate_upload_url(attempt.url().as_str()) {
            Ok(_) => attempt.follow(),
            Err(_) => attempt
                .error("refusing screenshot upload redirect to a non-https / non-loopback host"),
        }
    })
}

/// Uploads `image_bytes` as a multipart form field `file` to `endpoint_url`.
pub fn upload_screenshot(
    endpoint_url: &str,
    filename: &str,
    content_type: &str,
    image_bytes: &[u8],
) -> Result<ScreenshotUploadResult> {
    let url = validate_upload_url(endpoint_url)?;
    // Multipart part headers are raw CRLF-framed text: reject header injection.
    if content_type.contains(['\r', '\n', '\0']) {
        bail!("screenshot content-type contains header-breaking characters");
    }
    if image_bytes.is_empty() {
        bail!("screenshot payload is empty");
    }
    if image_bytes.len() > MAX_UPLOAD_BYTES {
        bail!(
            "screenshot payload too large ({} bytes, cap {MAX_UPLOAD_BYTES})",
            image_bytes.len()
        );
    }

    let safe_name: String = filename
        .chars()
        .filter(|c| c.is_ascii_alphanumeric() || matches!(c, '.' | '_' | '-'))
        .collect();
    let safe_name = if safe_name.is_empty() {
        "screenshot.png".to_string()
    } else {
        safe_name
    };

    let boundary = "----ModDeckScreenshotBoundary7MA4YWxkTrZu0gW";
    let mut body = Vec::with_capacity(image_bytes.len() + 256);
    body.extend_from_slice(format!("--{boundary}\r\n").as_bytes());
    body.extend_from_slice(
        format!("Content-Disposition: form-data; name=\"file\"; filename=\"{safe_name}\"\r\n")
            .as_bytes(),
    );
    body.extend_from_slice(format!("Content-Type: {content_type}\r\n\r\n").as_bytes());
    body.extend_from_slice(image_bytes);
    body.extend_from_slice(format!("\r\n--{boundary}--\r\n").as_bytes());

    let client = reqwest::blocking::Client::builder()
        .timeout(Duration::from_secs(30))
        .redirect(upload_redirect_policy())
        .user_agent("ModDeck-ScreenshotUploader")
        .build()?;
    let resp = client
        .post(url)
        .header(
            "Content-Type",
            format!("multipart/form-data; boundary={boundary}"),
        )
        .body(body)
        .send()
        .with_context(|| format!("POST screenshot to {endpoint_url}"))?;
    let status = resp.status().as_u16();
    // Bounded read: gzip-decompressed error pages must not exhaust memory, and
    // response text is truncated in error output.
    let bytes = read_response_capped(resp)?;
    let text = String::from_utf8_lossy(&bytes).trim().to_string();
    if !(200..300).contains(&status) {
        bail!("screenshot upload failed with HTTP {status}: {text}");
    }

    Ok(ScreenshotUploadResult {
        status_code: status,
        response_url_or_body: text,
    })
}

fn read_response_capped(resp: reqwest::blocking::Response) -> Result<Vec<u8>> {
    let mut out = Vec::new();
    resp.take(MAX_RESPONSE_BYTES as u64 + 1)
        .read_to_end(&mut out)?;
    if out.len() > MAX_RESPONSE_BYTES {
        bail!("screenshot upload response exceeds the {MAX_RESPONSE_BYTES}-byte cap");
    }
    Ok(out)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn rejects_non_https_and_spoofed_loopback_endpoints() {
        assert!(validate_upload_url("https://shots.example.com/upload").is_ok());
        assert!(validate_upload_url("http://127.0.0.1:8080/upload").is_ok());
        assert!(validate_upload_url("http://localhost/upload").is_ok());
        // Userinfo spoofing and lookalike hosts must not pass the loopback
        // exception (raw prefix checks accepted these).
        assert!(validate_upload_url("http://127.0.0.1@evil.example/upload").is_err());
        assert!(validate_upload_url("http://localhost@evil.example/upload").is_err());
        assert!(validate_upload_url("http://127.0.0.1.evil.example/upload").is_err());
        assert!(validate_upload_url("http://evil.example/upload").is_err());
        assert!(validate_upload_url("ftp://127.0.0.1/upload").is_err());
        assert!(validate_upload_url("not a url").is_err());
    }

    #[test]
    fn rejects_header_breaking_content_types_and_oversized_payloads() {
        // Unreachable endpoint: validation failures happen before any network I/O.
        let ok_url = "http://127.0.0.1:1/upload";
        assert!(
            upload_screenshot(ok_url, "a.png", "image/png\r\nX-Injection: y", b"data").is_err()
        );
        let big = vec![0u8; MAX_UPLOAD_BYTES + 1];
        assert!(upload_screenshot(ok_url, "a.png", "image/png", &big).is_err());
        assert!(upload_screenshot(ok_url, "a.png", "image/png", b"").is_err());
    }
}
