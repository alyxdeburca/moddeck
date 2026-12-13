//! TLS policy predicates (Rust port of the no-socket part of
//! `src/ModDeck Mono/Extensions/HttpExtensions.cs`, exercised by
//! `Tests/SelfCheck/TlsStrictChecks.cs`).
//!
//! Deferred to the console layer (they need sockets, TLS fixtures or the
//! .NET runtime, and are not pure rules): the loopback TLS listener cases,
//! the PEM-bundle and native-BTLS fixture cases, the `HttpClientHandler`
//! state case and the `ServicePointManager` global-policy case. The pure
//! predicates are here.

/// The only host whose untrusted chain is accepted (D-04, D-93): the legacy
/// Sony update host. Case-insensitive exact match; no subdomains, no
/// trailing dot.
pub const LEGACY_SONY_UPDATE_HOST: &str = "a0.ww.np.dl.playstation.net";

/// `SslPolicyErrors.None`.
pub const SSL_POLICY_NONE: u32 = 0;
/// `SslPolicyErrors.RemoteCertificateNotAvailable`.
pub const SSL_POLICY_NOT_AVAILABLE: u32 = 1;
/// `SslPolicyErrors.RemoteCertificateNameMismatch`.
pub const SSL_POLICY_NAME_MISMATCH: u32 = 2;
/// `SslPolicyErrors.RemoteCertificateChainErrors`.
pub const SSL_POLICY_CHAIN_ERRORS: u32 = 4;

/// True only for [`LEGACY_SONY_UPDATE_HOST`]: case-insensitive exact match.
/// No subdomains, no trailing dot.
pub fn is_legacy_sony_update_host(host: Option<&str>) -> bool {
    host.is_some_and(|h| h.eq_ignore_ascii_case(LEGACY_SONY_UPDATE_HOST))
}

/// The certificate decision for a request to `host`. No TLS error: accept.
/// The only error that is accepted is an untrusted chain on its own, and only
/// for [`LEGACY_SONY_UPDATE_HOST`]. A name mismatch, a missing certificate, a
/// combination of errors, or any other host with an error: reject.
pub fn is_accepted_certificate_error(host: Option<&str>, errors: u32) -> bool {
    if errors == SSL_POLICY_NONE {
        return true;
    }

    errors == SSL_POLICY_CHAIN_ERRORS && is_legacy_sony_update_host(host)
}

/// A per-request certificate callback for `host`, for
/// `HttpWebRequest.ServerCertificateValidationCallback`. It never touches the
/// global policy. The returned predicate takes the errors reported by the
/// TLS stack and answers the accept question.
pub fn certificate_callback_for(host: &str) -> impl Fn(u32) -> bool + '_ {
    move |errors| is_accepted_certificate_error(Some(host), errors)
}

/// Which managed exception hands the verdict to native BTLS (Mono
/// X509Chain.Build limits). Only the "not supported" family falls back: it
/// means the managed chain could not run at all, not that the certificate is
/// bad. Any other error, and a null exception, fail closed.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ManagedChainException {
    NotSupported,
    PlatformNotSupported,
    Cryptographic,
    InvalidOperation,
    Io,
}

/// `HttpExtensions.ShouldFallBackToNativeBtls`. `None` (a null exception in
/// the C#) is not a fallback.
pub fn should_fall_back_to_native_btls(exception: Option<ManagedChainException>) -> bool {
    matches!(
        exception,
        Some(
            ManagedChainException::NotSupported
                | ManagedChainException::PlatformNotSupported
                | ManagedChainException::Cryptographic
        )
    )
}

/// Whether a native-BTLS verify detail means "the native path cannot run"
/// (a missing `libmono-btls-shared`, a missing export, or the token
/// `btls-unavailable`). Such a case is SKIP (Q-084): never a pass and never a
/// FAIL. An ordinary verify failure, or a null/empty detail, is not
/// unavailable.
pub fn is_native_unavailable(detail: Option<&str>) -> bool {
    let Some(detail) = detail.filter(|d| !d.is_empty()) else {
        return false;
    };

    let lower = detail.to_ascii_lowercase();
    lower.contains("dllnotfound")
        || lower.contains("entrypointnotfound")
        || lower.contains("btls-unavailable")
}
