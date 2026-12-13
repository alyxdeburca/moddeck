//! Configurable HTTP screenshot uploader (PLAN.md §9.1 — unlocks TODO.MD §3 item 4).
//!
//! Port of `Services/Adapters/HttpScreenshotUploader.cs`, wired to a user-configured
//! upload URL (`https://...` or local test server `http://127.0.0.1:...`) using
//! RFC 7578 `multipart/form-data`.

use std::time::Duration;

use anyhow::{Context, Result, bail};

/// Result of uploading a captured console screenshot.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct ScreenshotUploadResult {
    pub status_code: u16,
    pub response_url_or_body: String,
}

/// Uploads `image_bytes` as a multipart form field `file` to `endpoint_url`.
pub fn upload_screenshot(
    endpoint_url: &str,
    filename: &str,
    content_type: &str,
    image_bytes: &[u8],
) -> Result<ScreenshotUploadResult> {
    let url = endpoint_url.trim();
    if url.is_empty() {
        bail!("no screenshot upload endpoint configured (set one in Settings)");
    }
    if !(url.starts_with("https://")
        || url.starts_with("http://127.0.0.1")
        || url.starts_with("http://localhost"))
    {
        bail!("screenshot upload endpoint must use https:// (got {url})");
    }
    if image_bytes.is_empty() {
        bail!("screenshot payload is empty");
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
        .with_context(|| format!("POST screenshot to {url}"))?;
    let status = resp.status().as_u16();
    let text = resp.text().unwrap_or_default();
    if !(200..300).contains(&status) {
        bail!("screenshot upload failed with HTTP {status}: {text}");
    }

    Ok(ScreenshotUploadResult {
        status_code: status,
        response_url_or_body: text.trim().to_string(),
    })
}
