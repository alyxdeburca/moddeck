using System;
using System.Xml;

namespace ArisenStudio.Services
{
    /// <summary>
    /// Shared XmlReaderSettings for XML that comes from a remote server. DTDs are refused, so no entity is declared or
    /// expanded. No XmlResolver is set, so nothing is fetched. The character limit stops an oversized document, or a
    /// large entity expansion, from using unbounded memory. Uses only System.Xml members that exist on .NET Framework 4.8.
    /// </summary>
    public static class HardenedXmlSettings
    {
        /// <summary>
        /// Character limit for remote XML documents (the PSN title patch and the news feed). A proposed value: the real
        /// file sizes were not measured.
        /// </summary>
        public const long RemoteMaxCharacters = 2000000;

        /// <summary>Upper bound for the title patch (the titleid-ver.xml text), in characters.</summary>
        public const long TitlePatchMaxCharacters = RemoteMaxCharacters;

        /// <summary>
        /// Creates reader settings that refuse DTDs, have no resolver, and stop reading after <paramref name="maxCharacters"/> characters.
        /// </summary>
        /// <param name="maxCharacters"> Character limit for the document and for entity expansion. Must be positive. </param>
        /// <returns> New settings. Each call returns a new object, so callers cannot change a shared one. </returns>
        public static XmlReaderSettings Create(long maxCharacters)
        {
            if (maxCharacters <= 0)
            {
                throw new ArgumentOutOfRangeException("maxCharacters", "The character limit must be positive.");
            }

            XmlReaderSettings settings = new XmlReaderSettings();
            settings.DtdProcessing = DtdProcessing.Prohibit;
            settings.XmlResolver = null;
            settings.MaxCharactersInDocument = maxCharacters;
            settings.MaxCharactersFromEntities = maxCharacters;
            return settings;
        }
    }
}
