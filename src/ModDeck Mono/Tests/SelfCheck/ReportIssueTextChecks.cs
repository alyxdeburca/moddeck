#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Text;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for ReportIssueText: the report body, the scrubbing, the version text and the prefilled link.
    /// Nothing is opened, copied or sent, and no network is used. Not compiled or run when written.
    /// Registration: add <c>ReportIssueTextChecks.AddTo(cases);</c> to SelfCheckRunner.Run after the last AddTo call,
    /// and add <c>Tests\SelfCheck\ReportIssueTextChecks.cs</c> to the csproj.
    /// The link checks need Services\Extra\WebLinks.cs (features-b11/open-web-link) in the build.
    /// </summary>
    internal static class ReportIssueTextChecks
    {
        private const string Form = "https://form.jotform.com/OhhSoWzrd/arisen-studio-report-issue";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("ReportIssueText.Body.ListsVersionPlatformOsRuntime", BodyListsFacts));
            cases.Add(new SelfCheckCase("ReportIssueText.Body.OmitsEmptyExceptionType", BodyOmitsEmptyType));
            cases.Add(new SelfCheckCase("ReportIssueText.Body.HasNoStackTraceLine", BodyHasNoStackTrace));
            cases.Add(new SelfCheckCase("ReportIssueText.Body.KeepsUserTextAsTyped", BodyKeepsUserText));
            cases.Add(new SelfCheckCase("ReportIssueText.Scrub.RemovesIpv4FromOperatingSystem", ScrubRemovesIpv4));
            cases.Add(new SelfCheckCase("ReportIssueText.Scrub.RemovesHomeFolderPaths", ScrubRemovesHomePaths));
            cases.Add(new SelfCheckCase("ReportIssueText.Scrub.RemovesControlCharacters", ScrubRemovesControls));
            cases.Add(new SelfCheckCase("ReportIssueText.Version.KeepsFourPartVersion", VersionKeepsFourParts));
            cases.Add(new SelfCheckCase("ReportIssueText.Version.ReplacesOddCharacters", VersionReplacesOdd));
            cases.Add(new SelfCheckCase("ReportIssueText.Version.TrailingNewlineReplaced", VersionTrailingNewlineReplaced));
            cases.Add(new SelfCheckCase("ReportIssueText.Link.AcceptsPlainBody", LinkAcceptsPlain));
            cases.Add(new SelfCheckCase("ReportIssueText.Link.EncodesNewlineAndAmpersand", LinkEncodes));
            cases.Add(new SelfCheckCase("ReportIssueText.Link.PassesWebLinkRule", LinkPassesRule));
            cases.Add(new SelfCheckCase("ReportIssueText.Link.HttpsOnly", LinkHttpsOnly));
            cases.Add(new SelfCheckCase("ReportIssueText.Link.RefusesNonWebForm", LinkRefusesNonWebForm));
            cases.Add(new SelfCheckCase("ReportIssueText.Link.LengthLimit", LinkLengthLimit));
            cases.Add(new SelfCheckCase("ReportIssueText.Link.NoSplitSurrogatePair", LinkNoSplitPair));
            cases.Add(new SelfCheckCase("ReportIssueText.Link.ShortTitleDoesNotThrow", LinkShortTitle));
            cases.Add(new SelfCheckCase("ReportIssueText.Link.ExceptionMessageNeverSent", LinkNoExceptionMessage));
        }

        private static ReportIssueText.ReportFacts Facts(string operatingSystem)
        {
            return new ReportIssueText.ReportFacts
            {
                AppVersion = "Beta v1.2.3.4",
                Platform = "Unix",
                OperatingSystem = operatingSystem,
                Runtime = "4.0.30319.42000",
                Is64BitProcess = true
            };
        }

        private static void BodyListsFacts()
        {
            string body = ReportIssueText.BuildBody(Facts("Unix 6.18.60"), null, null);
            SelfCheckAssert.True(body.Contains("App version: Beta v1.2.3.4\n"), "app version line");
            SelfCheckAssert.True(body.Contains("Platform: Unix\n"), "platform line");
            SelfCheckAssert.True(body.Contains("Operating system: Unix 6.18.60\n"), "operating system line");
            SelfCheckAssert.True(body.Contains("Runtime: 4.0.30319.42000\n"), "runtime line");
            SelfCheckAssert.True(body.Contains("Process: 64-bit\n"), "process line");
        }

        private static void BodyOmitsEmptyType()
        {
            string none = ReportIssueText.BuildBody(Facts("Unix"), null, null);
            SelfCheckAssert.True(!none.Contains("Exception type:"), "no type line without a type");
            string some = ReportIssueText.BuildBody(Facts("Unix"), "System.IO.IOException", null);
            SelfCheckAssert.True(some.Contains("Exception type: System.IO.IOException\n"), "type line with a type");
        }

        private static void BodyHasNoStackTrace()
        {
            string body = ReportIssueText.BuildBody(Facts("Unix"), "System.IO.IOException", null);
            SelfCheckAssert.True(body.IndexOf(" in /", StringComparison.Ordinal) < 0, "no stack frame path");
            SelfCheckAssert.True(body.IndexOf("   at ", StringComparison.Ordinal) < 0, "no stack frame line");
            SelfCheckAssert.True(body.IndexOf(":line ", StringComparison.Ordinal) < 0, "no line marker");
        }

        private static void BodyKeepsUserText()
        {
            string body = ReportIssueText.BuildBody(Facts("Unix"), null, "Menu freezes.\r\nSteps: open it");
            SelfCheckAssert.True(body.Contains("Description from the user:\nMenu freezes.\nSteps: open it"),
                "user text kept with its line break");
            SelfCheckAssert.True(!body.Contains("\r"), "no carriage return left");
        }

        private static void ScrubRemovesIpv4()
        {
            string body = ReportIssueText.BuildBody(Facts("Unix connect 192.168.1.50 failed"), null, null);
            SelfCheckAssert.True(!body.Contains("192.168.1.50"), "console address removed");
            SelfCheckAssert.True(body.Contains("[removed]"), "removal marker present");
        }

        private static void ScrubRemovesHomePaths()
        {
            string body = ReportIssueText.BuildBody(
                Facts("Unix /home/alice/app and C:\\Users\\bob\\x"), null, null);
            SelfCheckAssert.True(!body.Contains("alice"), "unix home name removed");
            SelfCheckAssert.True(!body.Contains("bob"), "windows home name removed");
            SelfCheckAssert.True(body.Contains("[removed]"), "removal marker present");
        }

        private static void ScrubRemovesControls()
        {
            string body = ReportIssueText.BuildBody(Facts("Unix\u0007\r\tX"), null, null);
            SelfCheckAssert.True(!body.Contains("\u0007"), "bell removed");
            SelfCheckAssert.True(!body.Contains("\r"), "carriage return removed");
            SelfCheckAssert.True(!body.Contains("\t"), "tab removed");
        }

        private static void VersionKeepsFourParts()
        {
            string body = ReportIssueText.BuildBody(Facts("Unix"), null, null);
            SelfCheckAssert.True(body.Contains("App version: Beta v1.2.3.4\n"),
                "four-part version is not taken for an address");
        }

        private static void VersionReplacesOdd()
        {
            ReportIssueText.ReportFacts facts = Facts("Unix");
            facts.AppVersion = "Beta <script>";
            string body = ReportIssueText.BuildBody(facts, null, null);
            SelfCheckAssert.True(body.Contains("App version: unknown\n"), "odd version replaced");
        }

        private static void VersionTrailingNewlineReplaced()
        {
            ReportIssueText.ReportFacts facts = Facts("Unix");
            facts.AppVersion = "Beta v1.2\n";
            string body = ReportIssueText.BuildBody(facts, null, null);
            SelfCheckAssert.True(body.Contains("App version: unknown\n"), "version with trailing newline replaced");
            SelfCheckAssert.True(!body.Contains("Beta v1.2\n"), "trailing newline kept out of the report body");
        }

        private static void LinkAcceptsPlain()
        {
            string url;
            bool ok = ReportIssueText.TryBuildIssueUrl(Form, "Exception: System.IO.IOException", "App version: x", out url);
            SelfCheckAssert.True(ok, "plain link accepted");
            SelfCheckAssert.True(url.StartsWith(Form + "?title=", StringComparison.Ordinal), "link starts with the form");
            SelfCheckAssert.True(url.Contains("&description="), "link has a description");
        }

        private static void LinkEncodes()
        {
            string url;
            bool ok = ReportIssueText.TryBuildIssueUrl(Form, "t", "line1\nline2 & more #x", out url);
            SelfCheckAssert.True(ok, "link with newline, ampersand and hash accepted");
            SelfCheckAssert.True(url.IndexOf(' ') < 0, "no raw space");
            SelfCheckAssert.True(url.IndexOf('\n') < 0, "no raw newline");
            SelfCheckAssert.True(url.Contains("%0A") && url.Contains("%26") && url.Contains("%23"), "encoded characters present");
        }

        private static void LinkPassesRule()
        {
            string url;
            Uri parsed;
            SelfCheckAssert.True(ReportIssueText.TryBuildIssueUrl(Form, "t", "b", out url), "link built");
            SelfCheckAssert.True(WebLinks.TryGetWebUri(url, out parsed), "link passes WebLinks.TryGetWebUri");
            SelfCheckAssert.True(parsed.Scheme == Uri.UriSchemeHttps, "link is https");
        }

        private static void LinkHttpsOnly()
        {
            string url;
            SelfCheckAssert.True(!ReportIssueText.TryBuildIssueUrl("http://form.example.invalid/x", "t", "b", out url),
                "http form refused (stricter than TryGetWebUri, which also allows http)");
            SelfCheckAssert.True(url == null, "no url on refusal");
        }

        private static void LinkRefusesNonWebForm()
        {
            string url;
            SelfCheckAssert.True(!ReportIssueText.TryBuildIssueUrl("file:///C:/x", "t", "b", out url), "file form refused");
            SelfCheckAssert.True(!ReportIssueText.TryBuildIssueUrl("javascript:alert(1)", "t", "b", out url), "script form refused");
            SelfCheckAssert.True(!ReportIssueText.TryBuildIssueUrl(string.Empty, "t", "b", out url), "empty form refused");
        }

        private static void LinkLengthLimit()
        {
            string url;
            // 1500 spaces escape to 4500 characters, which is more than the 2048 allowed, so the cut marker must appear.
            string body = new string(' ', 1500);
            bool ok = ReportIssueText.TryBuildIssueUrl(Form, "t", body, out url);
            SelfCheckAssert.True(ok, "long body still gives a link");
            SelfCheckAssert.True(url.Length <= WebLinks.MaxLinkLength, "link within the length limit");
            SelfCheckAssert.True(url.Contains("cut%20to%20fit%20the%20link"), "cut marker present");
            Uri parsed;
            SelfCheckAssert.True(WebLinks.TryGetWebUri(url, out parsed), "cut link still passes the rule");
        }

        private static void LinkNoSplitPair()
        {
            StringBuilder body = new StringBuilder();
            for (int i = 0; i < 2000; i++)
            {
                body.Append("\uD83D\uDE00");
            }

            string url;
            bool ok = ReportIssueText.TryBuildIssueUrl(Form, "t", body.ToString(), out url);
            SelfCheckAssert.True(ok, "emoji body gives a link without throwing");
            SelfCheckAssert.True(url.Length <= WebLinks.MaxLinkLength, "emoji link within the length limit");
        }

        private static void LinkShortTitle()
        {
            string url;
            bool ok = ReportIssueText.TryBuildIssueUrl(Form, "x", "y", out url);
            SelfCheckAssert.True(ok, "one-character title gives a link (no Substring(0, 60) crash)");
        }

        private static void LinkNoExceptionMessage()
        {
            InvalidOperationException error = new InvalidOperationException(
                "Could not reach 192.168.1.50 for C:\\Users\\bob\\secret.txt");
            string url;
            SelfCheckAssert.True(ReportIssueText.TryBuildExceptionUrl(Form, error, out url), "exception link built");
            SelfCheckAssert.True(url.IndexOf("192.168", StringComparison.Ordinal) < 0, "console address not in link");
            SelfCheckAssert.True(url.IndexOf("bob", StringComparison.OrdinalIgnoreCase) < 0, "user name not in link");
            SelfCheckAssert.True(url.IndexOf("secret", StringComparison.OrdinalIgnoreCase) < 0, "file name not in link");
            SelfCheckAssert.True(url.Contains("System.InvalidOperationException"), "type name is in link");
        }
    }
}
#endif
