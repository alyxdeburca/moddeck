using System;
using System.Collections.Generic;
using System.Resources;
using System.Windows.Forms;
using ArisenStudio.Models.Database;

namespace ArisenStudio.Forms.Dialogs.Details
{
    /// <summary>
    /// Asks the user which download file of a mod to use when the mod has more than one. Replaces the old
    /// ModItemData.GetDownloadFiles(owner) (ModItemData.cs:130-141), which showed a list titled "Install Downloads"
    /// through DialogExtensions.ShowListViewDialog. Reuses the port's ListViewDialog.
    /// Nothing is shown until Pick is called, so opening the dialog starts no picker and no network call.
    /// Returns the chosen file, or null when the user cancels or there is no file. With exactly one file it returns that
    /// file without showing anything, as the old GetDownloadFiles did (DownloadFiles.First() for a count of one or less).
    /// Items are keyed by index, not by file name, so two files with the same name stay distinct (the old code matched by name).
    /// </summary>
    internal static class DownloadFilePicker
    {
        /// <summary>The title the old list dialog used. English only, as in the old code.</summary>
        internal const string Title = "Install Downloads";

        /// <summary>
        /// Shows the list when there are two or more files and returns the file the user picked, or null on cancel.
        /// </summary>
        /// <param name="owner">The dialog that asks. The picker is shown modal to it.</param>
        /// <param name="language">Localisation source for the picker's own texts. Null shows English.</param>
        /// <param name="files">The download files of the mod. Null or empty gives null.</param>
        public static DownloadFiles Pick(IWin32Window owner, ResourceManager language, IList<DownloadFiles> files)
        {
            if (files == null || files.Count == 0)
            {
                return null;
            }

            if (files.Count == 1)
            {
                return files[0];
            }

            List<ListViewDialogItem> items = new List<ListViewDialogItem>(files.Count);
            for (int i = 0; i < files.Count; i++)
            {
                string name = files[i] != null && files[i].Name != null ? files[i].Name : string.Empty;
                items.Add(new ListViewDialogItem { Name = name, Value = DetailDialogRules.PickerValue(i) });
            }

            using (ListViewDialog dialog = new ListViewDialog { Items = items, Language = language, Text = Title })
            {
                if (dialog.ShowDialog(owner) != DialogResult.OK || dialog.SelectedItem == null)
                {
                    return null;
                }

                int index;
                if (!DetailDialogRules.TryParsePickerValue(dialog.SelectedItem.Value, files.Count, out index))
                {
                    return null;
                }

                return files[index];
            }
        }
    }
}
