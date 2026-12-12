using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ArisenStudio.Models.GameData.PS3;
using ArisenStudio.Services;
using Humanizer;

namespace ArisenStudio.Extensions
{
    internal static class HttpExtensions
    {
        /// <summary>
        /// Smoke runs set this (FullShellIntegration), so no file is downloaded (decision D-10, the b108 smoke-download guard).
        /// Read by <see cref="DownloadFileAsync"/> only. Normal mode leaves it false.
        /// </summary>
        internal static bool NetworkDisabled { get; set; }

        /// <summary>The pure rule behind the guard: a download may start only when the network is not disabled. No I/O.</summary>
        internal static bool ShouldDownload(bool networkDisabled)
        {
            return !networkDisabled;
        }

        /// <summary>
        /// Initialize new http web request
        /// </summary>
        /// <param name="requestUriString"> File URL </param>
        /// <param name="httpMethod"> Method for the request </param>
        /// <param name="allowAutoRedirect"> Whether request should follow redirection responses </param>
        /// <param name="contentType"> Sets content-type http header </param>
        /// <returns> Returns a new HTTP Web Request to Get Response from file </returns>
        public static HttpWebRequest GetRequest(string requestUriString, string httpMethod = "GET", bool allowAutoRedirect = true, string contentType = "text/plain")
        {
            EnsureStrictTlsPolicy();

            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(requestUriString);
            request.UserAgent = @"Mozilla/5.0 (Windows NT 10.0; WOW64; Trident/7.0; rv:11.0) like Gecko";
            request.ContentType = contentType;
            request.Timeout = Convert.ToInt32(new TimeSpan(0, 5, 0).TotalMilliseconds);
            request.AllowAutoRedirect = allowAutoRedirect;
            request.Method = httpMethod;
            return request;
        }

        /// <summary>
        /// </summary>
        /// <param name="url"> URL to get stream </param>
        /// <returns></returns>
        public static Stream GetStream(string url)
        {
            return ((HttpWebResponse)GetRequest(url).GetResponse()).GetResponseStream();
        }

        /// <summary>
        /// </summary>
        /// <param name="titleId">  </param>
        /// <param name="logger"> Optional error logger. Null means errors are not logged. </param>
        /// <returns> </returns>
        public static TitlePatch GetGameUpdatesFromTitleId(string titleId, Action<Exception, string> logger = null)
        {
            try
            {
                // Strict TLS 1.2/1.3 with the default certificate check. The one host exception is per request, in LegacySonyUpdateClient.
                EnsureStrictTlsPolicy();

                using (LegacySonyUpdateClient webClient = new LegacySonyUpdateClient())
                {
                    string titlePath = webClient.DownloadString("https://a0.ww.np.dl.playstation.net/tpl/np/" + titleId + "/" + titleId + "-ver.xml");

                    // Hardened parse: DTDs refused, no resolver, character cap. Null when refused or not a title patch.
                    TitlePatch patch = GameUpdateParser.TryParse(titlePath);
                    if (patch == null && logger != null)
                    {
                        logger(new InvalidOperationException("Title patch XML was empty, refused (DTD or size limit) or not recognised."), $"Unable to fetch game update for title ID: {titleId}");
                    }

                    return patch;
                }
            }
            catch (Exception ex)
            {
                if (logger != null)
                {
                    logger(ex, $"Unable to fetch game update for title ID: {titleId} or it wasn't recognized. Error Message: {ex.Message}");
                }

                return null;
            }
        }

        /// <summary>
        /// Downloads <paramref name="url"/> to <paramref name="filePath"/>.
        /// UI-free: the caller supplies the delegates and marshals them to the UI thread if needed.
        /// </summary>
        /// <param name="url"> Source URL </param>
        /// <param name="filePath"> Destination file path </param>
        /// <param name="progress"> Receives the percentage (0-100) as the download progresses </param>
        /// <param name="reportText"> Receives the progress text, e.g. "1.2 MB / 5.0 MB". May be null. </param>
        /// <param name="setVisible"> Receives true when progress starts and false when the download ends. May be null. </param>
        /// <param name="cancellationToken"> Cancels the download </param>
        public static async Task<bool> DownloadFileAsync(string url, string filePath, IProgress<int> progress = null, Action<string> reportText = null, Action<bool> setVisible = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            // D-10: smoke runs never download. False means the download did not finish (the callers already treat that as cancelled).
            if (!ShouldDownload(NetworkDisabled))
            {
                return false;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(filePath));
            EnsureStrictTlsPolicy();

            using (WebClient webClient = new WebClient())
            {
                var tcs = new TaskCompletionSource<bool>();

                // Register the cancellation token to cancel the download
                cancellationToken.Register(() => webClient.CancelAsync());

                // Only signal visibility once some download progress has been made
                bool hasProgressStarted = false;

                webClient.DownloadProgressChanged += (sender, e) =>
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        tcs.SetCanceled();
                        return;
                    }

                    long bytesDownloaded = e.BytesReceived;
                    long totalBytes = e.TotalBytesToReceive;
                    string progressMessage = $"{ByteSizeExtensions.Bytes(bytesDownloaded).Humanize()} / {ByteSizeExtensions.Bytes(totalBytes).Humanize()}";

                    // Report progress
                    if (progress != null)
                    {
                        progress.Report(e.ProgressPercentage);
                    }

                    if (setVisible != null && !hasProgressStarted && e.ProgressPercentage > 0)
                    {
                        hasProgressStarted = true;
                        setVisible(true);
                    }

                    if (reportText != null)
                    {
                        reportText(progressMessage);
                    }
                };

                webClient.DownloadFileCompleted += (sender, e) =>
                {
                    if (e.Error == null && !e.Cancelled)
                    {
                        // Download succeeded
                        tcs.SetResult(true);
                    }
                    else if (e.Cancelled)
                    {
                        // Download was cancelled
                        tcs.SetCanceled();
                    }
                    else
                    {
                        // Download failed due to an error
                        tcs.SetException(e.Error);
                    }

                    if (setVisible != null)
                    {
                        setVisible(false);
                    }
                };

                try
                {
                    webClient.DownloadFileAsync(new Uri(url), filePath);
                    return await tcs.Task;
                }
                catch (OperationCanceledException)
                {
                    // Handle cancellation case
                    return false;
                }
                catch (Exception ex)
                {
                    // Handle other exceptions
                    throw new Exception("There was an issue trying to downloading the file. Error: " + ex.Message, ex);
                }
            }
        }

        /// <summary>
        /// </summary>
        /// <param name="url"> </param>
        /// <returns> </returns>
        public static Bitmap GetImageFromUrl(string url)
        {
            WebRequest request = WebRequest.Create(url);
            WebResponse response = request.GetResponse();
            Stream responseStream = response.GetResponseStream();
            return new Bitmap(responseStream);
        }

        /// <summary>
        /// Sony's legacy PS3 update XML host. Its certificate is not from a public CA, so this host alone may present
        /// an untrusted-chain error. Every other host, and every other error, gets the default check.
        /// </summary>
        internal const string LegacySonyUpdateHost = "a0.ww.np.dl.playstation.net";

        private static readonly string[] SystemCaBundleCandidates = new string[]
        {
            "/etc/ssl/certs/ca-certificates.crt",
            "/etc/pki/tls/certs/ca-bundle.crt",
            "/etc/ssl/ca-bundle.pem",
            "/etc/ssl/cert.pem"
        };

        private static readonly object OsRootsLock = new object();
        private static X509Certificate2[] _osRoots;
        private static string _osRootsPath;

        /// <summary>
        /// Sets TLS 1.2 and 1.3 only and installs the strict certificate validator (default store first, with a strict
        /// OS PEM CA-bundle chain check when Mono BTLS lacks a synced trust store). Trust-all is never set.
        /// </summary>
        internal static void EnsureStrictTlsPolicy()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13;
            ServicePointManager.ServerCertificateValidationCallback = ValidateStrictServerCertificate;
        }

        /// <summary>
        /// Creates an <see cref="HttpClientHandler"/> with TLS 1.2/1.3 only and the strict OS CA-bundle certificate callback.
        /// Mono 6.12 <see cref="HttpClient"/> does not invoke <see cref="ServicePointManager.ServerCertificateValidationCallback"/>.
        /// </summary>
        internal static HttpClientHandler CreateStrictHttpClientHandler(bool allowAutoRedirect = true)
        {
            EnsureStrictTlsPolicy();
            return new HttpClientHandler
            {
                AllowAutoRedirect = allowAutoRedirect,
                SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                ServerCertificateCustomValidationCallback = ValidateStrictHttpClientCertificate
            };
        }

        /// <summary>
        /// Creates an <see cref="HttpClient"/> wired with <see cref="CreateStrictHttpClientHandler"/>.
        /// </summary>
        internal static HttpClient CreateStrictHttpClient(TimeSpan? timeout = null, bool allowAutoRedirect = true)
        {
            HttpClient client = new HttpClient(CreateStrictHttpClientHandler(allowAutoRedirect), true);
            if (timeout.HasValue)
            {
                client.Timeout = timeout.Value;
            }
            return client;
        }

        private static bool ValidateStrictHttpClientCertificate(HttpRequestMessage request, X509Certificate2 certificate, X509Chain chain, SslPolicyErrors sslPolicyErrors)
        {
            return ValidateStrictServerCertificate(request, certificate, chain, sslPolicyErrors);
        }

        /// <summary>
        /// Strict server certificate validator shared by <see cref="ServicePointManager"/> and <see cref="ArisenStudio.Runtime.Startup.UpdateNotifier"/>.
        /// Accepts <see cref="SslPolicyErrors.None"/> or <see cref="SslPolicyErrors.RemoteCertificateChainErrors"/> only when the leaf
        /// validates cleanly to a parsed OS root CA certificate.
        /// </summary>
        internal static bool ValidateStrictServerCertificate(object sender, X509Certificate certificate, X509Chain chain, SslPolicyErrors sslPolicyErrors)
        {
            if (sslPolicyErrors == SslPolicyErrors.None)
            {
                return true;
            }

            string caBundlePath;
            X509Certificate2[] osRoots = GetOsRootCertificates(out caBundlePath);
            return ValidateAgainstTrustedRoots(certificate, chain, sslPolicyErrors, osRoots, caBundlePath);
        }

        internal static bool ValidateCertificateAgainstPemFile(X509Certificate certificate, X509Chain chain, SslPolicyErrors sslPolicyErrors, string pemBundlePath)
        {
            if (sslPolicyErrors == SslPolicyErrors.None)
            {
                return true;
            }

            X509Certificate2[] roots = LoadPemCertificatesFromFile(pemBundlePath);
            try
            {
                return ValidateAgainstTrustedRoots(certificate, chain, sslPolicyErrors, roots, pemBundlePath);
            }
            finally
            {
                foreach (X509Certificate2 root in roots)
                {
                    root.Dispose();
                }
            }
        }

        /// <summary>
        /// True for the exceptions from the managed chain engine that mean "this engine cannot decide this leaf": the
        /// NotSupportedException family (PlatformNotSupportedException included) and CryptographicException (an ECDSA key the
        /// managed engine cannot decode). The builder log did not show which one Mono 6.12 throws, so both are covered. Any
        /// other exception is not caught here and fails the validation as before. The native verdict is still fail-closed.
        /// </summary>
        internal static bool ShouldFallBackToNativeBtls(Exception ex)
        {
            return ex is NotSupportedException || ex is CryptographicException;
        }

        private static bool ValidateAgainstTrustedRoots(X509Certificate certificate, X509Chain chain, SslPolicyErrors sslPolicyErrors, X509Certificate2[] trustedRoots, string caBundlePath)
        {
            if (sslPolicyErrors != SslPolicyErrors.RemoteCertificateChainErrors)
            {
                return false;
            }

            if (certificate == null || trustedRoots == null || trustedRoots.Length == 0)
            {
                return false;
            }

            X509Certificate2 leaf = certificate as X509Certificate2;
            bool ownsLeaf = false;
            if (leaf == null)
            {
                leaf = new X509Certificate2(certificate);
                ownsLeaf = true;
            }

            try
            {
                using (X509Chain customChain = new X509Chain())
                {
                    customChain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                    customChain.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;

                    byte[] leafRaw = leaf.RawData;
                    if (chain != null && chain.ChainElements != null)
                    {
                        foreach (X509ChainElement element in chain.ChainElements)
                        {
                            if (element.Certificate != null && !RawDataEquals(element.Certificate.RawData, leafRaw))
                            {
                                customChain.ChainPolicy.ExtraStore.Add(element.Certificate);
                            }
                        }
                    }

                    foreach (X509Certificate2 root in trustedRoots)
                    {
                        customChain.ChainPolicy.ExtraStore.Add(root);
                    }

                    bool built;
                    try
                    {
                        built = customChain.Build(leaf);
                    }
                    catch (Exception ex) when (ShouldFallBackToNativeBtls(ex))
                    {
                        // The managed chain engine cannot decode this key (ECDSA leaf on Mono 6.12 without /usr/share/.mono).
                        // Native BTLS verifies the same leaf against the same CA bundle file. Its verdict is final.
                        string nativeDetail;
                        return TryVerifyWithNativeBtls(leaf, chain, caBundlePath, out nativeDetail);
                    }

                    if (!built || customChain.ChainElements.Count == 0)
                    {
                        return false;
                    }

                    foreach (X509ChainStatus status in customChain.ChainStatus)
                    {
                        if (status.Status != X509ChainStatusFlags.NoError && status.Status != X509ChainStatusFlags.UntrustedRoot)
                        {
                            return false;
                        }
                    }

                    byte[] terminalRaw = customChain.ChainElements[customChain.ChainElements.Count - 1].Certificate.RawData;
                    DateTime now = DateTime.UtcNow;
                    foreach (X509Certificate2 root in trustedRoots)
                    {
                        if (RawDataEquals(terminalRaw, root.RawData) && now >= root.NotBefore.ToUniversalTime() && now <= root.NotAfter.ToUniversalTime())
                        {
                            return true;
                        }
                    }

                    return false;
                }
            }
            finally
            {
                if (ownsLeaf)
                {
                    leaf.Dispose();
                }
            }
        }

        /// <summary>
        /// Verifies <paramref name="leaf"/> against the PEM CA bundle at <paramref name="caBundlePath"/> with Mono's native
        /// BTLS (libmono-btls-shared). Used when the managed chain engine throws NotSupportedException. Returns true only when
        /// the native verify returns success. Every other outcome, including a missing library or entry point, returns false
        /// with a short <paramref name="detail"/>. It never throws, and every native handle it creates is freed in finally.
        /// </summary>
        internal static bool TryVerifyWithNativeBtls(X509Certificate leaf, X509Chain presentedChain, string caBundlePath, out string detail)
        {
            detail = "native BTLS not attempted";
            IntPtr store = IntPtr.Zero;
            IntPtr chain = IntPtr.Zero;
            IntPtr ctx = IntPtr.Zero;
            try
            {
                if (leaf == null)
                {
                    detail = "no leaf certificate";
                    return false;
                }

                if (string.IsNullOrEmpty(caBundlePath) || caBundlePath.IndexOf('\0') >= 0 || !File.Exists(caBundlePath))
                {
                    detail = "no CA bundle file";
                    return false;
                }

                byte[] leafDer = leaf.GetRawCertData();
                if (leafDer == null || leafDer.Length == 0)
                {
                    detail = "leaf has no DER data";
                    return false;
                }

                store = NativeBtls.StoreNew();
                if (store == IntPtr.Zero)
                {
                    detail = "store_new returned null";
                    return false;
                }

                // const char* path, UTF-8, NUL-terminated. The native side copies the file contents during the call.
                if (NativeBtls.StoreLoadLocations(store, NulTerminatedUtf8(caBundlePath), IntPtr.Zero) == 0)
                {
                    detail = "store_load_locations failed";
                    return false;
                }

                chain = NativeBtls.ChainNew();
                if (chain == IntPtr.Zero)
                {
                    detail = "chain_new returned null";
                    return false;
                }

                if (!AddDerCertificateToNativeChain(chain, leafDer))
                {
                    detail = "leaf could not be added to the native chain";
                    return false;
                }

                if (presentedChain != null && presentedChain.ChainElements != null)
                {
                    foreach (X509ChainElement element in presentedChain.ChainElements)
                    {
                        if (element.Certificate == null || RawDataEquals(element.Certificate.RawData, leafDer))
                        {
                            continue;
                        }

                        if (!AddDerCertificateToNativeChain(chain, element.Certificate.RawData))
                        {
                            detail = "intermediate could not be added to the native chain";
                            return false;
                        }
                    }
                }

                ctx = NativeBtls.StoreCtxNew();
                if (ctx == IntPtr.Zero)
                {
                    detail = "store_ctx_new returned null";
                    return false;
                }

                if (NativeBtls.StoreCtxInit(ctx, store, chain) != 1)
                {
                    detail = "store_ctx_init failed";
                    return false;
                }

                int verdict = NativeBtls.StoreCtxVerifyCert(ctx);
                if (verdict != 1)
                {
                    detail = "native verify returned " + verdict;
                    return false;
                }

                detail = "native BTLS verified";
                return true;
            }
            catch (DllNotFoundException)
            {
                detail = "native BTLS library not found";
                return false;
            }
            catch (EntryPointNotFoundException)
            {
                detail = "native BTLS entry point not found";
                return false;
            }
            catch (Exception)
            {
                detail = "native BTLS error";
                return false;
            }
            finally
            {
                if (ctx != IntPtr.Zero)
                {
                    FreeQuietly(() => NativeBtls.StoreCtxFree(ctx));
                }
                if (chain != IntPtr.Zero)
                {
                    FreeQuietly(() => NativeBtls.ChainFree(chain));
                }
                if (store != IntPtr.Zero)
                {
                    FreeQuietly(() => NativeBtls.StoreFree(store));
                }
            }
        }

        /// <summary>
        /// Creates a native X509 from DER, adds it to the native chain, then releases this handle. The chain add takes its own reference.
        /// </summary>
        private static bool AddDerCertificateToNativeChain(IntPtr chain, byte[] der)
        {
            IntPtr handle = NativeBtls.X509FromData(der, der.Length, NativeBtls.DerFormat);
            if (handle == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                return NativeBtls.ChainAddCert(chain, handle) != 0;
            }
            finally
            {
                FreeQuietly(() => NativeBtls.X509Free(handle));
            }
        }

        private static byte[] NulTerminatedUtf8(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            byte[] result = new byte[bytes.Length + 1];
            Buffer.BlockCopy(bytes, 0, result, 0, bytes.Length);
            return result;
        }

        private static void FreeQuietly(Action free)
        {
            try
            {
                free();
            }
            catch (Exception)
            {
            }
        }

        /// <summary>
        /// Mono BTLS P/Invoke surface. Entry points and argument order come from the builder's verified probe (m3-03 brief).
        /// Signatures marked UNVERIFIED in README-btls-core.md are not confirmed; the builder must check them on the clean container.
        /// </summary>
        private static class NativeBtls
        {
            internal const string Library = "libmono-btls-shared";

            // Certificate format passed to mono_btls_x509_from_data: 1 = DER. (0 failed in the probe.)
            internal const int DerFormat = 1;

            [DllImport(Library, EntryPoint = "mono_btls_x509_store_new", CallingConvention = CallingConvention.Cdecl)]
            internal static extern IntPtr StoreNew();

            [DllImport(Library, EntryPoint = "mono_btls_x509_store_free", CallingConvention = CallingConvention.Cdecl)]
            internal static extern void StoreFree(IntPtr store);

            [DllImport(Library, EntryPoint = "mono_btls_x509_store_load_locations", CallingConvention = CallingConvention.Cdecl)]
            internal static extern int StoreLoadLocations(IntPtr store, byte[] file, IntPtr directory);

            [DllImport(Library, EntryPoint = "mono_btls_x509_from_data", CallingConvention = CallingConvention.Cdecl)]
            internal static extern IntPtr X509FromData(byte[] data, int length, int format);

            [DllImport(Library, EntryPoint = "mono_btls_x509_free", CallingConvention = CallingConvention.Cdecl)]
            internal static extern void X509Free(IntPtr x509);

            // UNVERIFIED: chain_new and chain_free are not in the probe sequence. Confirm the names and the no-argument form.
            [DllImport(Library, EntryPoint = "mono_btls_x509_chain_new", CallingConvention = CallingConvention.Cdecl)]
            internal static extern IntPtr ChainNew();

            [DllImport(Library, EntryPoint = "mono_btls_x509_chain_free", CallingConvention = CallingConvention.Cdecl)]
            internal static extern void ChainFree(IntPtr chain);

            // UNVERIFIED: argument order (chain, x509) and the int return. The probe used chain_add_cert, arity not recorded.
            [DllImport(Library, EntryPoint = "mono_btls_x509_chain_add_cert", CallingConvention = CallingConvention.Cdecl)]
            internal static extern int ChainAddCert(IntPtr chain, IntPtr x509);

            // UNVERIFIED: store_ctx_new and store_ctx_free are not in the probe sequence.
            [DllImport(Library, EntryPoint = "mono_btls_x509_store_ctx_new", CallingConvention = CallingConvention.Cdecl)]
            internal static extern IntPtr StoreCtxNew();

            [DllImport(Library, EntryPoint = "mono_btls_x509_store_ctx_free", CallingConvention = CallingConvention.Cdecl)]
            internal static extern void StoreCtxFree(IntPtr ctx);

            // UNVERIFIED arity: the probe name was truncated to "store_ctx_in...". Three arguments (ctx, store, chain) is the
            // recollection, not a probe result. The leaf is taken from chain index 0.
            [DllImport(Library, EntryPoint = "mono_btls_x509_store_ctx_init", CallingConvention = CallingConvention.Cdecl)]
            internal static extern int StoreCtxInit(IntPtr ctx, IntPtr store, IntPtr chain);

            [DllImport(Library, EntryPoint = "mono_btls_x509_store_ctx_verify_cert", CallingConvention = CallingConvention.Cdecl)]
            internal static extern int StoreCtxVerifyCert(IntPtr ctx);
        }

        private static bool RawDataEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length)
            {
                return false;
            }
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// The parsed OS roots and the bundle file they came from. Both are cached under one lock, so the managed roots
        /// and the native BTLS verify always read the same file.
        /// </summary>
        private static X509Certificate2[] GetOsRootCertificates(out string caBundlePath)
        {
            lock (OsRootsLock)
            {
                if (_osRoots == null)
                {
                    _osRootsPath = ResolveSystemCaBundlePath();
                    _osRoots = LoadPemCertificatesFromFile(_osRootsPath);
                }
                caBundlePath = _osRootsPath;
                return _osRoots;
            }
        }

        private static string ResolveSystemCaBundlePath()
        {
            string envPath = Environment.GetEnvironmentVariable("SSL_CERT_FILE");
            if (!string.IsNullOrEmpty(envPath) && File.Exists(envPath))
            {
                return envPath;
            }
            foreach (string candidate in SystemCaBundleCandidates)
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            return null;
        }

        private static X509Certificate2[] LoadPemCertificatesFromFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return new X509Certificate2[0];
            }

            List<X509Certificate2> certs = new List<X509Certificate2>();
            try
            {
                StringBuilder current = null;
                foreach (string rawLine in File.ReadAllLines(path, Encoding.ASCII))
                {
                    string line = rawLine.Trim();
                    if (line == "-----BEGIN CERTIFICATE-----")
                    {
                        current = new StringBuilder();
                    }
                    else if (line == "-----END CERTIFICATE-----" && current != null)
                    {
                        try
                        {
                            byte[] der = Convert.FromBase64String(current.ToString());
                            certs.Add(new X509Certificate2(der));
                        }
                        catch (Exception)
                        {
                        }
                        current = null;
                    }
                    else if (current != null)
                    {
                        current.Append(line);
                    }
                }
            }
            catch (Exception)
            {
                return new X509Certificate2[0];
            }
            return certs.ToArray();
        }

        /// <summary>
        /// True only for <see cref="LegacySonyUpdateHost"/>: case-insensitive exact match. No subdomains, no trailing dot.
        /// </summary>
        /// <param name="host"> Host name of the request URI </param>
        internal static bool IsLegacySonyUpdateHost(string host)
        {
            return !string.IsNullOrEmpty(host) && string.Equals(host, LegacySonyUpdateHost, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The certificate decision for a request to <paramref name="host"/>. No TLS error: accept. The only error that is
        /// accepted is an untrusted chain on its own, and only for <see cref="LegacySonyUpdateHost"/>. A name mismatch,
        /// a missing certificate, a combination of errors, or any other host with an error: reject.
        /// </summary>
        /// <param name="host"> Host name of the request URI </param>
        /// <param name="errors"> Errors reported by the TLS stack </param>
        internal static bool IsAcceptedCertificateError(string host, System.Net.Security.SslPolicyErrors errors)
        {
            if (errors == System.Net.Security.SslPolicyErrors.None)
            {
                return true;
            }

            return errors == System.Net.Security.SslPolicyErrors.RemoteCertificateChainErrors && IsLegacySonyUpdateHost(host);
        }

        /// <summary>
        /// A per-request certificate callback for <paramref name="host"/>, for HttpWebRequest.ServerCertificateValidationCallback.
        /// It never touches ServicePointManager.
        /// </summary>
        /// <param name="host"> Host name the callback is scoped to </param>
        internal static System.Net.Security.RemoteCertificateValidationCallback CertificateCallbackFor(string host)
        {
            return (sender, certificate, chain, sslPolicyErrors) => IsAcceptedCertificateError(host, sslPolicyErrors);
        }

        /// <summary>
        /// WebClient for the legacy Sony update XML. Every request it makes gets the callback for that request's own host,
        /// and redirects are refused, so a redirect cannot carry the exception to another host. A request to any other
        /// host still gets the strict check.
        /// </summary>
        internal sealed class LegacySonyUpdateClient : WebClient
        {
            protected override WebRequest GetWebRequest(Uri address)
            {
                HttpWebRequest request = (HttpWebRequest)base.GetWebRequest(address);
                request.AllowAutoRedirect = false;
                request.ServerCertificateValidationCallback = CertificateCallbackFor(address.Host);
                return request;
            }
        }

        public static bool CheckInternetConnection()
        {
            return NetworkInterface.GetAllNetworkInterfaces().Any(x => x.OperationalStatus == OperationalStatus.Up);
        }
    }
}
