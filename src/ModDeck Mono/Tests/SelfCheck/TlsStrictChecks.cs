#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using ArisenStudio.Extensions;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the TLS policy in <see cref="HttpExtensions"/> (D-04, D-93). The predicate checks need no socket.
    /// The socket checks use a loopback TLS listener on 127.0.0.1 with a self-signed certificate. .NET Framework 4.8 cannot
    /// create certificates in code, so the certificate is a fixture made by fixtures/make-tls-selfcheck-fixture.sh (openssl).
    /// A missing fixture throws a SelfCheckFailure whose text starts with "SKIP: " (Q-084). It is never reported as a pass.
    /// The Tls.Strict.BtlsNative.* cases use the ECDSA fixtures (tls-selfcheck-ecdsa.pfx, tls-selfcheck-ecdsa-ca.pem and
    /// tls-selfcheck-ecdsa-wrong-ca.pem) and call HttpExtensions.TryVerifyWithNativeBtls.
    /// Registration: add <c>TlsStrictChecks.AddTo(cases);</c> to SelfCheckRunner.Run after IntegrationChecks.AddTo, and
    /// add <c>Tests\SelfCheck\TlsStrictChecks.cs</c> to the csproj.
    /// </summary>
    internal static class TlsStrictChecks
    {
        private const string FixtureName = "tls-selfcheck.pfx";
        private const string FixturePassword = "arisen-selfcheck";
        private const string EcdsaLeafName = "tls-selfcheck-ecdsa.pfx";
        private const string EcdsaCaBundleName = "tls-selfcheck-ecdsa-ca.pem";
        private const string EcdsaWrongCaBundleName = "tls-selfcheck-ecdsa-wrong-ca.pem";
        private const string SonyHost = "a0.ww.np.dl.playstation.net";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Tls.Strict.LegacyHost.ExactAndCaseInsensitive", LegacyHostExactAndCaseInsensitive));
            cases.Add(new SelfCheckCase("Tls.Strict.LegacyHost.RejectsLookalikes", LegacyHostRejectsLookalikes));
            cases.Add(new SelfCheckCase("Tls.Strict.Accept.NoErrorForEveryHost", AcceptNoErrorForEveryHost));
            cases.Add(new SelfCheckCase("Tls.Strict.Accept.ChainErrorOnlyForLegacyHost", AcceptChainErrorOnlyForLegacyHost));
            cases.Add(new SelfCheckCase("Tls.Strict.Reject.OtherErrorsEvenForLegacyHost", RejectOtherErrorsEvenForLegacyHost));
            cases.Add(new SelfCheckCase("Tls.Strict.Reject.ChainErrorForOtherHosts", RejectChainErrorForOtherHosts));
            cases.Add(new SelfCheckCase("Tls.Strict.Callback.PerRequestScopedToHost", CallbackPerRequestScopedToHost));
            cases.Add(new SelfCheckCase("Tls.Strict.Policy.StrictValidatorTls12Only", StrictPolicyStrictValidatorTls12Only));
            cases.Add(new SelfCheckCase("Tls.Strict.OsCa.AcceptsCertMatchingPemBundle", OsCaAcceptsCertMatchingPemBundle));
            cases.Add(new SelfCheckCase("Tls.Strict.OsCa.RejectsNonMatchingPemAndBadErrors", OsCaRejectsNonMatchingPemAndBadErrors));
            cases.Add(new SelfCheckCase("Tls.Strict.Socket.SelfSignedLoopbackRejected", SelfSignedLoopbackRejected));
            cases.Add(new SelfCheckCase("Tls.Strict.Socket.LegacyHostExceptionIsHostScoped", LegacyHostExceptionIsHostScoped));
            cases.Add(new SelfCheckCase("Tls.Strict.HttpClient.HandlerSetsCallbackAndTls12", HttpClientHandlerSetsCallbackAndTls12));
            cases.Add(new SelfCheckCase("Tls.Strict.HttpClient.SelfSignedLoopbackRejected", HttpClientSelfSignedLoopbackRejected));
            cases.Add(new SelfCheckCase("Tls.Strict.BtlsNative.EcdsaChainAgainstCaBundleAccepted", BtlsNativeEcdsaChainAgainstCaBundleAccepted));
            cases.Add(new SelfCheckCase("Tls.Strict.BtlsNative.WrongCaBundleRejected", BtlsNativeWrongCaBundleRejected));
            cases.Add(new SelfCheckCase("Tls.Strict.BtlsNative.MissingBundleRejectedWithDetail", BtlsNativeMissingBundleRejectedWithDetail));
            cases.Add(new SelfCheckCase("Tls.Strict.BtlsNative.GarbageCertRejected", BtlsNativeGarbageCertRejected));
            cases.Add(new SelfCheckCase("Tls.Strict.BtlsNative.UnavailableMapsToSkip", BtlsNativeUnavailableMapsToSkip));
            cases.Add(new SelfCheckCase("Tls.Strict.ChainFallback.NotSupportedAndCryptoGoToNative", ChainFallbackNotSupportedAndCryptoGoToNative));
            cases.Add(new SelfCheckCase("Tls.Strict.ChainFallback.OtherErrorsStillFailClosed", ChainFallbackOtherErrorsStillFailClosed));
        }

        // ---- chain fallback (pure: the decision of which managed exception hands the verdict to native BTLS) -----------

        private static void ChainFallbackNotSupportedAndCryptoGoToNative()
        {
            SelfCheckAssert.True(HttpExtensions.ShouldFallBackToNativeBtls(new NotSupportedException("x")), "NotSupportedException falls back to native BTLS");
            SelfCheckAssert.True(HttpExtensions.ShouldFallBackToNativeBtls(new PlatformNotSupportedException("x")), "PlatformNotSupportedException falls back");
            SelfCheckAssert.True(HttpExtensions.ShouldFallBackToNativeBtls(new System.Security.Cryptography.CryptographicException("x")), "CryptographicException falls back");
        }

        private static void ChainFallbackOtherErrorsStillFailClosed()
        {
            SelfCheckAssert.True(!HttpExtensions.ShouldFallBackToNativeBtls(new InvalidOperationException("x")), "InvalidOperationException is not caught here");
            SelfCheckAssert.True(!HttpExtensions.ShouldFallBackToNativeBtls(new IOException("x")), "IOException is not caught here");
            SelfCheckAssert.True(!HttpExtensions.ShouldFallBackToNativeBtls(null), "null is not a fallback");
        }

        // ---- predicate checks (no socket) ------------------------------------------------------------------------------

        private static void LegacyHostExactAndCaseInsensitive()
        {
            SelfCheckAssert.True(HttpExtensions.IsLegacySonyUpdateHost("a0.ww.np.dl.playstation.net"), "exact legacy host not matched");
            SelfCheckAssert.True(HttpExtensions.IsLegacySonyUpdateHost("A0.WW.NP.DL.PLAYSTATION.NET"), "upper-case legacy host not matched");
            SelfCheckAssert.True(HttpExtensions.IsLegacySonyUpdateHost("A0.Ww.Np.Dl.PlayStation.Net"), "mixed-case legacy host not matched");
        }

        private static void LegacyHostRejectsLookalikes()
        {
            string[] hosts =
            {
                null,
                "",
                " a0.ww.np.dl.playstation.net",
                "a0.ww.np.dl.playstation.net.evil.example",
                "evil.a0.ww.np.dl.playstation.net",
                "ww.np.dl.playstation.net",
                "playstation.net",
                "a0.ww.np.dl.playstation.net.",
                "a0-ww-np-dl-playstation-net",
                "127.0.0.1",
                "localhost"
            };
            foreach (string host in hosts)
            {
                SelfCheckAssert.True(!HttpExtensions.IsLegacySonyUpdateHost(host), "host matched but must not match: <" + host + ">");
            }
        }

        private static void AcceptNoErrorForEveryHost()
        {
            string[] hosts = { SonyHost, "127.0.0.1", "db.arisen.studio", "api.github.com" };
            foreach (string host in hosts)
            {
                SelfCheckAssert.True(HttpExtensions.IsAcceptedCertificateError(host, SslPolicyErrors.None), "no TLS error rejected for <" + host + ">");
            }
        }

        private static void AcceptChainErrorOnlyForLegacyHost()
        {
            SelfCheckAssert.True(HttpExtensions.IsAcceptedCertificateError(SonyHost, SslPolicyErrors.RemoteCertificateChainErrors), "legacy host chain error rejected");
            SelfCheckAssert.True(HttpExtensions.IsAcceptedCertificateError("A0.WW.NP.DL.PLAYSTATION.NET", SslPolicyErrors.RemoteCertificateChainErrors), "upper-case legacy host chain error rejected");
        }

        private static void RejectOtherErrorsEvenForLegacyHost()
        {
            SslPolicyErrors[] errors =
            {
                SslPolicyErrors.RemoteCertificateNameMismatch,
                SslPolicyErrors.RemoteCertificateNotAvailable,
                SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch,
                SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNotAvailable
            };
            foreach (SslPolicyErrors error in errors)
            {
                SelfCheckAssert.True(!HttpExtensions.IsAcceptedCertificateError(SonyHost, error), "legacy host accepted error " + error);
            }
        }

        private static void RejectChainErrorForOtherHosts()
        {
            string[] hosts = { "127.0.0.1", "a0.ww.np.dl.playstation.net.evil.example", "db.arisen.studio", null };
            foreach (string host in hosts)
            {
                SelfCheckAssert.True(!HttpExtensions.IsAcceptedCertificateError(host, SslPolicyErrors.RemoteCertificateChainErrors), "chain error accepted for <" + host + ">");
            }
        }

        private static void CallbackPerRequestScopedToHost()
        {
            RemoteCertificateValidationCallback legacy = HttpExtensions.CertificateCallbackFor(SonyHost);
            SelfCheckAssert.True(legacy(null, null, null, SslPolicyErrors.RemoteCertificateChainErrors), "legacy callback rejected chain error");
            SelfCheckAssert.True(!legacy(null, null, null, SslPolicyErrors.RemoteCertificateNameMismatch), "legacy callback accepted name mismatch");

            RemoteCertificateValidationCallback loopback = HttpExtensions.CertificateCallbackFor("127.0.0.1");
            SelfCheckAssert.True(!loopback(null, null, null, SslPolicyErrors.RemoteCertificateChainErrors), "loopback callback accepted chain error");
        }

        private static void StrictPolicyStrictValidatorTls12Only()
        {
            HttpExtensions.EnsureStrictTlsPolicy();
            RemoteCertificateValidationCallback cb = ServicePointManager.ServerCertificateValidationCallback;
            SelfCheckAssert.NotNull(cb, "global strict certificate validator is not installed");
            SelfCheckAssert.True(!cb(null, null, null, SslPolicyErrors.RemoteCertificateChainErrors), "global validator must reject null cert on chain error");
            SelfCheckAssert.True(!cb(null, null, null, SslPolicyErrors.RemoteCertificateNameMismatch), "global validator must reject name mismatch");
            SelfCheckAssert.True(!cb(null, null, null, SslPolicyErrors.RemoteCertificateNotAvailable), "global validator must reject missing cert");

            SecurityProtocolType protocols = ServicePointManager.SecurityProtocol;
            SelfCheckAssert.True((protocols & (SecurityProtocolType.Ssl3 | SecurityProtocolType.Tls | SecurityProtocolType.Tls11)) == 0, "obsolete protocol enabled: " + protocols);
            SelfCheckAssert.True((protocols & SecurityProtocolType.Tls12) != 0, "TLS 1.2 not enabled: " + protocols);
        }

        private static string WriteCertPem(X509Certificate2 cert, string path)
        {
            string b64 = Convert.ToBase64String(cert.Export(X509ContentType.Cert), Base64FormattingOptions.InsertLineBreaks);
            File.WriteAllText(path, "-----BEGIN CERTIFICATE-----\n" + b64 + "\n-----END CERTIFICATE-----\n", Encoding.ASCII);
            return path;
        }

        private static void OsCaAcceptsCertMatchingPemBundle()
        {
            using (X509Certificate2 cert = LoadFixture())
            {
                string dir = Path.Combine(Path.GetTempPath(), "arisen-tlspem-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                try
                {
                    string pemPath = WriteCertPem(cert, Path.Combine(dir, "ca.pem"));
                    SelfCheckAssert.True(HttpExtensions.ValidateCertificateAgainstPemFile(cert, null, SslPolicyErrors.RemoteCertificateChainErrors, pemPath),
                        "matching PEM bundle root must be accepted for RemoteCertificateChainErrors");
                }
                finally
                {
                    try { Directory.Delete(dir, true); } catch (Exception) { }
                }
            }
        }

        private static void OsCaRejectsNonMatchingPemAndBadErrors()
        {
            using (X509Certificate2 cert = LoadFixture())
            {
                string dir = Path.Combine(Path.GetTempPath(), "arisen-tlspem-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                try
                {
                    string pemPath = WriteCertPem(cert, Path.Combine(dir, "ca.pem"));
                    string emptyPem = Path.Combine(dir, "empty.pem");
                    File.WriteAllText(emptyPem, string.Empty, Encoding.ASCII);
                    string missingPem = Path.Combine(dir, "missing.pem");

                    SelfCheckAssert.True(!HttpExtensions.ValidateCertificateAgainstPemFile(cert, null, SslPolicyErrors.RemoteCertificateChainErrors, emptyPem), "empty PEM must reject");
                    SelfCheckAssert.True(!HttpExtensions.ValidateCertificateAgainstPemFile(cert, null, SslPolicyErrors.RemoteCertificateChainErrors, missingPem), "missing PEM must reject");
                    SelfCheckAssert.True(!HttpExtensions.ValidateCertificateAgainstPemFile(cert, null, SslPolicyErrors.RemoteCertificateNameMismatch, pemPath), "name mismatch must reject");
                    SelfCheckAssert.True(!HttpExtensions.ValidateCertificateAgainstPemFile(cert, null, SslPolicyErrors.RemoteCertificateNotAvailable, pemPath), "missing cert error must reject");
                    SelfCheckAssert.True(!HttpExtensions.ValidateCertificateAgainstPemFile(cert, null, SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch, pemPath), "combined mask must reject");
                    SelfCheckAssert.True(!HttpExtensions.ValidateCertificateAgainstPemFile(null, null, SslPolicyErrors.RemoteCertificateChainErrors, pemPath), "null cert must reject");
                }
                finally
                {
                    try { Directory.Delete(dir, true); } catch (Exception) { }
                }
            }
        }

        // ---- socket checks: loopback only --------------------------------------------------------------------------------

        private static void SelfSignedLoopbackRejected()
        {
            using (LoopbackTlsServer server = LoopbackTlsServer.Start())
            {
                HttpExtensions.EnsureStrictTlsPolicy();
                HttpWebRequest request = HttpExtensions.GetRequest(server.Url, "GET", false);
                request.Timeout = 4000;
                ExpectRejected(request, server, "strict default path");
            }
        }

        private static void LegacyHostExceptionIsHostScoped()
        {
            using (LoopbackTlsServer server = LoopbackTlsServer.Start())
            using (HttpExtensions.LegacySonyUpdateClient client = new HttpExtensions.LegacySonyUpdateClient())
            {
                HttpExtensions.EnsureStrictTlsPolicy();
                try
                {
                    client.DownloadString(server.Url);
                }
                catch (WebException)
                {
                    // The exception is for the Sony host only, so a loopback self-signed certificate must still be rejected.
                    SelfCheckAssert.True(server.AcceptedConnections > 0, "listener never saw a connection, so the failure is not a TLS rejection");
                    return;
                }

                throw new SelfCheckFailure("legacy-host client ACCEPTED a self-signed certificate for 127.0.0.1");
            }
        }

        private static void ExpectRejected(HttpWebRequest request, LoopbackTlsServer server, string what)
        {
            try
            {
                using (WebResponse response = request.GetResponse())
                {
                }
            }
            catch (WebException)
            {
                SelfCheckAssert.True(server.AcceptedConnections > 0, what + ": listener never saw a connection, so the failure is not a TLS rejection");
                return;
            }

            throw new SelfCheckFailure(what + ": self-signed loopback certificate was ACCEPTED");
        }

        private static void HttpClientHandlerSetsCallbackAndTls12()
        {
            using (HttpClientHandler handler = HttpExtensions.CreateStrictHttpClientHandler())
            {
                SelfCheckAssert.NotNull(handler.ServerCertificateCustomValidationCallback, "HttpClientHandler strict certificate callback is not set");
                SelfCheckAssert.True((handler.SslProtocols & (SslProtocols.Ssl3 | SslProtocols.Tls | SslProtocols.Tls11)) == 0, "HttpClientHandler obsolete protocol enabled: " + handler.SslProtocols);
                SelfCheckAssert.True((handler.SslProtocols & SslProtocols.Tls12) != 0, "HttpClientHandler TLS 1.2 not enabled: " + handler.SslProtocols);
                SelfCheckAssert.True(!handler.ServerCertificateCustomValidationCallback(null, null, null, SslPolicyErrors.RemoteCertificateChainErrors), "HttpClientHandler callback must reject null cert on chain error");
                SelfCheckAssert.True(!handler.ServerCertificateCustomValidationCallback(null, null, null, SslPolicyErrors.RemoteCertificateNameMismatch), "HttpClientHandler callback must reject name mismatch");
                SelfCheckAssert.True(!handler.ServerCertificateCustomValidationCallback(null, null, null, SslPolicyErrors.RemoteCertificateNotAvailable), "HttpClientHandler callback must reject missing cert");
            }
        }

        private static void HttpClientSelfSignedLoopbackRejected()
        {
            using (LoopbackTlsServer server = LoopbackTlsServer.Start())
            using (HttpClient client = HttpExtensions.CreateStrictHttpClient(TimeSpan.FromSeconds(4)))
            {
                try
                {
                    using (HttpResponseMessage response = client.GetAsync(server.Url).GetAwaiter().GetResult())
                    {
                    }
                }
                catch (Exception ex)
                {
                    if (ex is OperationCanceledException)
                    {
                        throw new SelfCheckFailure("HttpClient strict client timed out instead of rejecting TLS: " + ex.Message);
                    }

                    SelfCheckAssert.True(server.AcceptedConnections > 0, "HttpClient listener never saw a connection, so the failure is not a TLS rejection: " + ex.GetType().Name + ": " + ex.Message);
                    return;
                }

                throw new SelfCheckFailure("HttpClient strict client ACCEPTED a self-signed loopback certificate");
            }
        }

        // ---- native BTLS checks: HttpExtensions.TryVerifyWithNativeBtls, no socket ------------------------------------------
        // Managed X509Chain.Build cannot decode the ECDSA key on Mono without /usr/share/.mono (F1), so these cases call the
        // native verify directly on the ECDSA fixtures. A native library that cannot load is never a pass and never a FAIL:
        // the case reports SKIP (Q-084). Every negative case also needs a non-empty detail, so a bare false is not enough.

        // TryVerifyWithNativeBtls reports a missing libmono-btls-shared (DllNotFoundException), a missing export
        // (EntryPointNotFoundException) or the token btls-unavailable in its detail when the native path cannot run.
        private static bool IsNativeUnavailable(string detail)
        {
            if (string.IsNullOrEmpty(detail))
            {
                return false;
            }

            return detail.IndexOf("DllNotFound", StringComparison.OrdinalIgnoreCase) >= 0
                || detail.IndexOf("EntryPointNotFound", StringComparison.OrdinalIgnoreCase) >= 0
                || detail.IndexOf("btls-unavailable", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Turns an unavailable native library into SKIP. Returns normally for any other detail.
        private static void RequireNativeAvailable(string detail)
        {
            if (IsNativeUnavailable(detail))
            {
                SelfCheckAssert.Skip("native BTLS not available: " + detail);
            }
        }

        // Calls the native verify with an empty, unbuilt chain. A DllNotFoundException or EntryPointNotFoundException that
        // escapes the call is turned into SKIP here, so it is never reported as FAIL or as a pass.
        private static bool CallNativeVerify(X509Certificate2 leaf, string bundlePath, out string detail)
        {
            try
            {
                return HttpExtensions.TryVerifyWithNativeBtls(leaf, new X509Chain(), bundlePath, out detail);
            }
            catch (DllNotFoundException ex)
            {
                SelfCheckAssert.Skip("native BTLS not available: " + ex.Message);
            }
            catch (EntryPointNotFoundException ex)
            {
                SelfCheckAssert.Skip("native BTLS export not found: " + ex.Message);
            }

            detail = null;
            return false;
        }

        private static void BtlsNativeEcdsaChainAgainstCaBundleAccepted()
        {
            using (X509Certificate2 leaf = LoadEcdsaLeaf())
            {
                string bundle = FindFixtureOrSkip(EcdsaCaBundleName);
                string detail;
                bool ok = CallNativeVerify(leaf, bundle, out detail);
                if (!ok)
                {
                    RequireNativeAvailable(detail);
                }

                SelfCheckAssert.True(ok, "ECDSA leaf signed by the CA in the bundle must verify natively: " + detail);
            }
        }

        private static void BtlsNativeWrongCaBundleRejected()
        {
            using (X509Certificate2 leaf = LoadEcdsaLeaf())
            {
                string bundle = FindFixtureOrSkip(EcdsaWrongCaBundleName);
                string detail;
                bool ok = CallNativeVerify(leaf, bundle, out detail);
                RequireNativeAvailable(detail);
                SelfCheckAssert.True(!ok, "ECDSA leaf signed by another CA must not verify against the wrong CA bundle");
                SelfCheckAssert.True(!string.IsNullOrEmpty(detail), "wrong CA bundle rejected without a detail string");
            }
        }

        private static void BtlsNativeMissingBundleRejectedWithDetail()
        {
            using (X509Certificate2 leaf = LoadEcdsaLeaf())
            {
                string dir = NewTempDir();
                try
                {
                    string missing = Path.Combine(dir, "missing-ca.pem");
                    string detail;
                    bool ok = CallNativeVerify(leaf, missing, out detail);
                    RequireNativeAvailable(detail);
                    SelfCheckAssert.True(!ok, "a missing CA bundle file must not verify");
                    SelfCheckAssert.True(!string.IsNullOrEmpty(detail), "a missing CA bundle file must report a detail string");
                }
                finally
                {
                    DeleteTempDir(dir);
                }
            }
        }

        private static void BtlsNativeGarbageCertRejected()
        {
            using (X509Certificate2 leaf = LoadEcdsaLeaf())
            {
                string dir = NewTempDir();
                try
                {
                    // A PEM block whose body is base64 of bytes that are not DER, and a file that is not PEM at all.
                    string badDer = Path.Combine(dir, "bad-der.pem");
                    File.WriteAllText(badDer, "-----BEGIN CERTIFICATE-----\n" + Convert.ToBase64String(Encoding.ASCII.GetBytes("not a certificate")) + "\n-----END CERTIFICATE-----\n", Encoding.ASCII);
                    string notPem = Path.Combine(dir, "not-pem.pem");
                    File.WriteAllText(notPem, "this file is not a certificate\n", Encoding.ASCII);

                    foreach (string garbage in new string[] { badDer, notPem })
                    {
                        string detail;
                        bool ok = CallNativeVerify(leaf, garbage, out detail);
                        RequireNativeAvailable(detail);
                        SelfCheckAssert.True(!ok, "garbage CA bundle accepted: " + Path.GetFileName(garbage));
                        SelfCheckAssert.True(!string.IsNullOrEmpty(detail), "garbage CA bundle rejected without a detail string: " + Path.GetFileName(garbage));
                    }
                }
                finally
                {
                    DeleteTempDir(dir);
                }
            }
        }

        // Deterministic check of the SKIP mapping itself, so it runs even when the native library is present.
        private static void BtlsNativeUnavailableMapsToSkip()
        {
            SelfCheckAssert.True(IsNativeUnavailable("DllNotFoundException: Unable to load shared library 'libmono-btls-shared'"), "DllNotFound detail not recognised as unavailable");
            SelfCheckAssert.True(IsNativeUnavailable("EntryPointNotFoundException: mono_btls_x509_store_new"), "EntryPointNotFound detail not recognised as unavailable");
            SelfCheckAssert.True(IsNativeUnavailable("btls-unavailable: no native store"), "btls-unavailable token not recognised");
            SelfCheckAssert.True(!IsNativeUnavailable("chain verify failed: CERT_HAS_EXPIRED"), "an ordinary verify failure was treated as unavailable");
            SelfCheckAssert.True(!IsNativeUnavailable(null), "a null detail was treated as unavailable");

            string skipText = null;
            try
            {
                RequireNativeAvailable("DllNotFoundException: libmono-btls-shared");
            }
            catch (SelfCheckFailure ex)
            {
                skipText = ex.Message;
            }

            SelfCheckAssert.NotNull(skipText, "an unavailable native library did not stop the case");
            SelfCheckAssert.True(skipText.StartsWith(SelfCheckRunner.SkipPrefix, StringComparison.Ordinal), "an unavailable native library must report SKIP, not FAIL: " + skipText);

            RequireNativeAvailable("chain verify failed: CERT_HAS_EXPIRED");
        }

        private static X509Certificate2 LoadEcdsaLeaf()
        {
            return new X509Certificate2(FindFixtureOrSkip(EcdsaLeafName), FixturePassword);
        }

        private static string FindFixtureOrSkip(string fileName)
        {
            string path = FindFixture(fileName);
            if (path == null)
            {
                SelfCheckAssert.Skip("TLS fixture " + fileName + " not found (run Tests/SelfCheck/fixtures/make-tls-selfcheck-fixture.sh)");
            }

            return path;
        }

        private static string NewTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "arisen-tlsbtls-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void DeleteTempDir(string dir)
        {
            try { Directory.Delete(dir, true); } catch (Exception) { }
        }

        // The fixture is a PFX written by fixtures/make-tls-selfcheck-fixture.sh. Missing means SKIP, never PASS.
        private static X509Certificate2 LoadFixture()
        {
            string path = FindFixture(FixtureName);
            if (path == null)
            {
                throw new SelfCheckFailure("SKIP: TLS fixture " + FixtureName + " not found (run Tests/SelfCheck/fixtures/make-tls-selfcheck-fixture.sh)");
            }

            return new X509Certificate2(path, FixturePassword);
        }

        private static string FindFixture(string fileName, [CallerFilePath] string callerFile = null)
        {
            List<string> dirs = new List<string>();
            if (SelfCheckRunner.SourceRoot != null)
            {
                dirs.Add(Path.Combine(SelfCheckRunner.SourceRoot, "Tests", "SelfCheck", "fixtures"));
            }

            string callerDir = callerFile == null ? null : Path.GetDirectoryName(callerFile);
            if (!string.IsNullOrEmpty(callerDir))
            {
                dirs.Add(Path.Combine(callerDir, "fixtures"));
            }

            foreach (string start in new string[] { AppDomain.CurrentDomain.BaseDirectory, Directory.GetCurrentDirectory() })
            {
                string folder = start;
                for (int depth = 0; depth < 6 && !string.IsNullOrEmpty(folder); depth++)
                {
                    dirs.Add(folder);
                    dirs.Add(Path.Combine(folder, "Tests", "SelfCheck", "fixtures"));
                    dirs.Add(Path.Combine(folder, "src", "ModDeck Mono", "Tests", "SelfCheck", "fixtures"));
                    folder = Path.GetDirectoryName(folder);
                }
            }

            foreach (string dir in dirs)
            {
                string candidate = Path.Combine(dir, fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        /// <summary>
        /// A one-shot-per-connection TLS server on 127.0.0.1 with an ephemeral port. Each accepted connection is handshaken
        /// with the fixture certificate; a client that rejects it makes the handshake throw, which is ignored here.
        /// </summary>
        private sealed class LoopbackTlsServer : IDisposable
        {
            private readonly TcpListener _listener;
            private readonly X509Certificate2 _certificate;
            private int _accepted;

            private LoopbackTlsServer(X509Certificate2 certificate)
            {
                _certificate = certificate;
                _listener = new TcpListener(IPAddress.Loopback, 0);
                _listener.Start();
                int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
                Url = "https://127.0.0.1:" + port + "/";

                Thread thread = new Thread(AcceptLoop);
                thread.IsBackground = true;
                thread.Name = "tls-selfcheck-listener";
                thread.Start();
            }

            public string Url { get; private set; }

            public int AcceptedConnections
            {
                get { return Interlocked.CompareExchange(ref _accepted, 0, 0); }
            }

            public static LoopbackTlsServer Start()
            {
                return new LoopbackTlsServer(LoadFixture());
            }

            public void Dispose()
            {
                _listener.Stop();
            }

            private void AcceptLoop()
            {
                while (true)
                {
                    TcpClient client;
                    try
                    {
                        client = _listener.AcceptTcpClient();
                    }
                    catch (Exception)
                    {
                        return; // the listener was stopped
                    }

                    Interlocked.Increment(ref _accepted);
                    using (client)
                    {
                        client.ReceiveTimeout = 3000;
                        client.SendTimeout = 3000;
                        try
                        {
                            using (SslStream tls = new SslStream(client.GetStream(), false))
                            {
                                tls.AuthenticateAsServer(_certificate, false, SslProtocols.Tls12, false);
                            }
                        }
                        catch (Exception)
                        {
                            // The client rejected the certificate or the handshake failed. The check reads the client side.
                        }
                    }
                }
            }
        }
    }
}
#endif
