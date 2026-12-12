using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace ArisenStudio.Runtime.Startup
{
    /// <summary>
    /// Result of comparing two version texts. <see cref="Invalid" /> covers an empty text, a non-numeric or extra part, or a
    /// number too large for the limit. Only <see cref="Newer" /> means the update notice should show.
    /// </summary>
    public enum VersionRelation
    {
        Invalid = 0,
        Older = 1,
        Same = 2,
        Newer = 3
    }

    /// <summary>
    /// Pure version comparison. Parts are compared as numbers, so 1.2.10 is newer than 1.2.3. Missing parts count as zero,
    /// so 1.2.3 and 1.2.3.0 are the same. No network, no UI, no file access.
    /// </summary>
    public static class UpdateVersion
    {
        /// <summary>Longest version text accepted, in characters.</summary>
        public const int MaxVersionLength = 40;

        /// <summary>
        /// Compares <paramref name="running" /> (the running assembly version) with <paramref name="latest" /> (the feed
        /// version). Returns <see cref="VersionRelation.Newer" /> only when the feed version is larger.
        /// </summary>
        public static VersionRelation Compare(string running, string latest)
        {
            int[] runningParts;
            int[] latestParts;
            if (!TryParse(running, out runningParts) || !TryParse(latest, out latestParts))
            {
                return VersionRelation.Invalid;
            }

            for (int i = 0; i < 4; i++)
            {
                if (runningParts[i] != latestParts[i])
                {
                    return runningParts[i] < latestParts[i] ? VersionRelation.Newer : VersionRelation.Older;
                }
            }

            return VersionRelation.Same;
        }

        /// <summary>
        /// Parses 2 to 4 dot-separated numbers, each 1 to 9 ASCII digits, into four parts (missing parts are zero).
        /// Rejects spaces, signs, letters, suffixes such as -beta, empty parts and more than four parts.
        /// </summary>
        public static bool TryParse(string text, out int[] parts)
        {
            parts = null;
            if (string.IsNullOrEmpty(text) || text.Length > MaxVersionLength)
            {
                return false;
            }

            string[] pieces = text.Split('.');
            if (pieces.Length < 2 || pieces.Length > 4)
            {
                return false;
            }

            int[] result = new int[4];
            for (int i = 0; i < pieces.Length; i++)
            {
                string piece = pieces[i];
                if (piece.Length == 0 || piece.Length > 9)
                {
                    return false;
                }

                int value = 0;
                for (int j = 0; j < piece.Length; j++)
                {
                    char c = piece[j];
                    if (c < '0' || c > '9')
                    {
                        return false;
                    }

                    value = (value * 10) + (c - '0');
                }

                result[i] = value;
            }

            parts = result;
            return true;
        }
    }

    /// <summary>
    /// Result of reading the update feed (update.xml). When <see cref="Accepted" /> is false, <see cref="Error" /> says why.
    /// <see cref="DownloadUrl" /> is informational: the notifier never starts it.
    /// </summary>
    public sealed class UpdateFeedResult
    {
        public bool Accepted { get; set; }

        /// <summary>Null when accepted.</summary>
        public string Error { get; set; }

        /// <summary>The feed version text, trimmed and already checked by <see cref="UpdateVersion.TryParse" />.</summary>
        public string Version { get; set; }

        /// <summary>The feed url when it is an absolute https address; otherwise null.</summary>
        public string DownloadUrl { get; set; }

        /// <summary>True when the feed says so. Read but not acted on (see the owner decisions in the report).</summary>
        public bool Mandatory { get; set; }
    }

    /// <summary>
    /// Pure parser for the update feed. The expected shape is the root element item with child elements version, url,
    /// changelog and mandatory, as documented for Autoupdater.NET. That shape is an assumption from the library's
    /// documentation; it has NOT been checked against the live file.
    /// The reader refuses any DOCTYPE (so no entity is declared, expanded or fetched), has no XmlResolver, and stops at a
    /// size limit. Parsing never throws and never starts a process or opens a connection.
    /// </summary>
    public static class UpdateFeed
    {
        /// <summary>Largest feed body accepted, in bytes. A proposed value; the live file size was not measured.</summary>
        public const int MaxFeedBytes = 65536;

        /// <summary>Largest feed text accepted, in characters.</summary>
        public const int MaxFeedCharacters = 65536;

        /// <summary>Parses feed text with the default limit.</summary>
        public static UpdateFeedResult ParseText(string xml)
        {
            return ParseText(xml, MaxFeedCharacters);
        }

        /// <summary>
        /// Parses feed text. Text longer than <paramref name="maxCharacters" /> is refused before the parser starts.
        /// </summary>
        public static UpdateFeedResult ParseText(string xml, int maxCharacters)
        {
            if (string.IsNullOrEmpty(xml))
            {
                return Refuse("The update feed is empty.");
            }

            if (xml.Length > maxCharacters)
            {
                return Refuse("The update feed is larger than the limit.");
            }

            try
            {
                using (StringReader text = new StringReader(xml))
                using (XmlReader reader = XmlReader.Create(text, CreateSettings(maxCharacters)))
                {
                    return ReadItem(reader);
                }
            }
            catch (Exception ex)
            {
                return Refuse("The update feed was refused: " + ex.Message);
            }
        }

        /// <summary>
        /// Parses a downloaded feed body. The XML declaration sets the encoding. A body larger than
        /// <see cref="MaxFeedBytes" /> is refused before the parser starts.
        /// </summary>
        public static UpdateFeedResult ParseBytes(byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                return Refuse("The update feed is empty.");
            }

            if (data.Length > MaxFeedBytes)
            {
                return Refuse("The update feed is larger than the limit.");
            }

            try
            {
                using (MemoryStream stream = new MemoryStream(data, false))
                using (XmlReader reader = XmlReader.Create(stream, CreateSettings(MaxFeedCharacters)))
                {
                    return ReadItem(reader);
                }
            }
            catch (Exception ex)
            {
                return Refuse("The update feed was refused: " + ex.Message);
            }
        }

        private static XmlReaderSettings CreateSettings(int maxCharacters)
        {
            XmlReaderSettings settings = new XmlReaderSettings();
            settings.DtdProcessing = DtdProcessing.Prohibit;
            settings.XmlResolver = null;
            settings.MaxCharactersInDocument = maxCharacters;
            settings.MaxCharactersFromEntities = maxCharacters;
            settings.IgnoreComments = true;
            settings.IgnoreProcessingInstructions = true;
            return settings;
        }

        private static UpdateFeedResult ReadItem(XmlReader reader)
        {
            XDocument document = XDocument.Load(reader);
            XElement root = document.Root;
            if (root == null || root.Name.LocalName != "item")
            {
                return Refuse("The root element of the update feed is not item.");
            }

            string version = ChildText(root, "version");
            int[] parts;
            if (!UpdateVersion.TryParse(version, out parts))
            {
                return Refuse("The version in the update feed is missing or not numeric.");
            }

            string url = ChildText(root, "url");
            Uri uri;
            bool httpsUrl = url != null && Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps;

            return new UpdateFeedResult
            {
                Accepted = true,
                Version = version,
                DownloadUrl = httpsUrl ? url : null,
                Mandatory = string.Equals(ChildText(root, "mandatory"), "true", StringComparison.OrdinalIgnoreCase)
            };
        }

        private static string ChildText(XElement root, string name)
        {
            XElement child = root.Elements().FirstOrDefault(e => e.Name.LocalName == name);
            return child == null ? null : child.Value.Trim();
        }

        private static UpdateFeedResult Refuse(string message)
        {
            return new UpdateFeedResult { Accepted = false, Error = message };
        }
    }
}
