using System;
using System.IO;
using System.Text;

namespace ArisenStudio.Services.Adapters
{
    /// <summary>
    /// Keeps the text of the last announcements.json that loaded, so a later failed fetch can use it.
    /// This is new behaviour, not old behaviour: the old app fetched announcements with no cache and no fallback
    /// (old Database/Client/DatabaseClient.cs:373-377), and it never started offline (old MainWindow.cs:203, 232-234).
    /// Default OFF: the port passes false, and then Save writes nothing and Load returns null.
    /// Pure: no network, no static state, no folder lookup. The caller passes the folder
    /// (the wiring passes UserFolders.AppData, and only in normal mode).
    /// Writes are atomic on the file system level (temp file, then replace). Power-loss durability is not checked here.
    /// </summary>
    internal sealed class AnnouncementsLastGood
    {
        /// <summary>File name inside the folder.</summary>
        public const string FileName = "announcements-last-good.json";

        private readonly bool _enabled;

        /// <summary>Creates the helper. With false (the port default), nothing is read or written.</summary>
        /// <param name="enabled">True to read and write the last good copy.</param>
        public AnnouncementsLastGood(bool enabled)
        {
            _enabled = enabled;
        }

        /// <summary>True when Save and Load do their work.</summary>
        public bool Enabled
        {
            get { return _enabled; }
        }

        /// <summary>
        /// Saves the announcements JSON text as UTF-8 without a BOM. It writes a temp file in the same folder, then
        /// replaces the target, so a failed write leaves the previous copy in place.
        /// </summary>
        /// <param name="folder">Folder to write into. Created if missing.</param>
        /// <param name="json">The JSON text. Must not be empty.</param>
        /// <returns>True when the copy was written. False when disabled, when an argument is empty, or on an I/O error.</returns>
        public bool Save(string folder, string json)
        {
            if (!_enabled || string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(json))
            {
                return false;
            }

            string target = Path.Combine(folder, FileName);
            string temp = target + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                Directory.CreateDirectory(folder);
                byte[] bytes = new UTF8Encoding(false).GetBytes(json);
                using (FileStream stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush();
                }

                if (File.Exists(target))
                {
                    File.Replace(temp, target, null);
                }
                else
                {
                    File.Move(temp, target);
                }

                return true;
            }
            catch (Exception ex) when (IsFileFailure(ex))
            {
                DeleteQuietly(temp);
                return false;
            }
        }

        /// <summary>
        /// Loads the saved copy, decoded with <see cref="AnnouncementsText.Decode"/>. The caller must still parse it.
        /// </summary>
        /// <param name="folder">Folder that holds the copy.</param>
        /// <returns>The text, or null when disabled, when the file is missing, empty, or unreadable.</returns>
        public string Load(string folder)
        {
            if (!_enabled || string.IsNullOrEmpty(folder))
            {
                return null;
            }

            string target = Path.Combine(folder, FileName);
            try
            {
                if (!File.Exists(target))
                {
                    return null;
                }

                string text = AnnouncementsText.Decode(File.ReadAllBytes(target));
                return string.IsNullOrWhiteSpace(text) ? null : text;
            }
            catch (Exception ex) when (IsFileFailure(ex))
            {
                return null;
            }
        }

        // The exceptions a file or path problem can raise. Anything else is a bug and is not hidden here.
        private static bool IsFileFailure(Exception ex)
        {
            return ex is IOException
                || ex is UnauthorizedAccessException
                || ex is ArgumentException
                || ex is NotSupportedException;
        }

        private static void DeleteQuietly(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception ex) when (IsFileFailure(ex))
            {
                // Nothing more to do: the temp file is named so that it never replaces the real copy.
            }
        }
    }
}
