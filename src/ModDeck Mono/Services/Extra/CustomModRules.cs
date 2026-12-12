using System.Collections.Generic;
using ArisenStudio.Extensions;
using ArisenStudio.Io;
using ArisenStudio.Models.Resources;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// One row of the Installation Files grid in NewCustomDialog: a file on this computer and where it goes on the console.
    /// </summary>
    public sealed class CustomModFileRow
    {
        /// <summary>The file on this computer (old grid column LABEL_LOCAL_FILE).</summary>
        public string LocalPath { get; set; }

        /// <summary>The path on the console, including the file name (old grid column LABEL_INSTALL_PATH).</summary>
        public string InstallPath { get; set; }
    }

    /// <summary>
    /// The values typed into NewCustomDialog, copied out of the controls before they are checked or mapped.
    /// </summary>
    public sealed class CustomModFormValues
    {
        /// <summary>The platform chosen in the Platform list.</summary>
        public Platform Platform { get; set; } = Platform.PS3;

        /// <summary>False when the Platform list had no selection (D-125). Validate then refuses the save instead of using a default.</summary>
        public bool PlatformChosen { get; set; } = true;

        /// <summary>The category type chosen in the Category Type list.</summary>
        public CategoryType CategoryType { get; set; } = CategoryType.Game;

        /// <summary>The category text (the combo box accepts typed text).</summary>
        public string Category { get; set; }

        /// <summary>The name text.</summary>
        public string Name { get; set; }

        /// <summary>The mod type text (the combo box accepts typed text).</summary>
        public string ModType { get; set; }

        /// <summary>The version text.</summary>
        public string Version { get; set; }

        /// <summary>The description text.</summary>
        public string Description { get; set; }

        /// <summary>One entry per grid row, in grid order.</summary>
        public IList<CustomModFileRow> Files { get; } = new List<CustomModFileRow>();
    }

    /// <summary>
    /// One reason the form cannot be saved. <see cref="Message" /> is the text shown to the user.
    /// </summary>
    public sealed class CustomModProblem
    {
        /// <summary>
        /// Create a problem for one field.
        /// </summary>
        /// <param name="field"> The field name, for example "Name". </param>
        /// <param name="message"> The text shown to the user. </param>
        public CustomModProblem(string field, string message)
        {
            Field = field;
            Message = message;
        }

        /// <summary>The field the problem is about.</summary>
        public string Field { get; }

        /// <summary>The text shown to the user.</summary>
        public string Message { get; }
    }

    /// <summary>
    /// Pure rules for saving a custom mod: which values are required, and how the typed values map onto CustomItemData.
    /// No WinForms, no file system, no network. Used by NewCustomDialog.ButtonSave_Click and by the self-checks.
    /// </summary>
    public static class CustomModRules
    {
        /// <summary>Shown when a name is not a plain name. Matches the rules in <see cref="SafePath.IsSafeChildName" />.</summary>
        public const string NameRuleMessage =
            "A name cannot be '.' or '..', cannot be only dots and spaces, cannot contain / \\ : or a control character, and cannot be a reserved device name such as CON.";

        /// <summary>
        /// Check the typed values. Returns an empty list when the mod can be saved. Messages keep the old form's wording
        /// (old NewCustomDialog.cs:181-208); the name and file-row checks are new.
        /// </summary>
        /// <param name="values"> The values read from the dialog. </param>
        /// <returns> The problems, in the order the old form checked them. </returns>
        public static IList<CustomModProblem> Validate(CustomModFormValues values)
        {
            List<CustomModProblem> problems = new List<CustomModProblem>();

            if (values == null)
            {
                problems.Add(new CustomModProblem("Form", "The mod details are missing."));
                return problems;
            }

            // D-125: a save with no platform is refused with a message; it is never saved silently as PS3.
            if (!values.PlatformChosen)
            {
                problems.Add(new CustomModProblem("Platform", "You must choose a platform."));
            }

            if (Trimmed(values.Category).Length == 0)
            {
                problems.Add(new CustomModProblem("Category", "You must choose a category/game."));
            }

            string name = Trimmed(values.Name);
            if (name.Length == 0)
            {
                problems.Add(new CustomModProblem("Name", "You must enter a name."));
            }
            else if (!IsSafeName(name))
            {
                problems.Add(new CustomModProblem("Name", NameRuleMessage));
            }

            if (Trimmed(values.ModType).Length == 0)
            {
                problems.Add(new CustomModProblem("ModType", "You must choose a mod type."));
            }

            if (Trimmed(values.Version).Length == 0)
            {
                problems.Add(new CustomModProblem("Version", "You must enter a version. Enter '1.0' if it doesn't have one."));
            }

            int rows = 0;
            bool rowsComplete = true;
            foreach (CustomModFileRow row in values.Files)
            {
                rows++;
                if (row == null || Trimmed(row.LocalPath).Length == 0 || Trimmed(row.InstallPath).Length == 0)
                {
                    rowsComplete = false;
                }
            }

            if (rows == 0)
            {
                problems.Add(new CustomModProblem("Files", "You must have at least one file."));
            }
            else if (!rowsComplete)
            {
                problems.Add(new CustomModProblem("Files", "Each file needs a path on this computer and an install path on the console."));
            }

            return problems;
        }

        /// <summary>
        /// Copy the typed values onto a mod. Call only after <see cref="Validate" /> returned no problems.
        /// Every field is copied, and every file row is kept (the old form kept only the last row, old NewCustomDialog.cs:216-222).
        /// </summary>
        /// <param name="values"> The values read from the dialog. </param>
        /// <param name="target"> The mod to update (a new one for Add, the stored one for Edit). Id is not changed. </param>
        /// <param name="blankDescriptionText"> Stored when the description is blank (the old form stored its NO_INPUT text, old NewCustomDialog.cs:201-204). </param>
        public static void CopyTo(CustomModFormValues values, CustomItemData target, string blankDescriptionText)
        {
            target.Platform = values.Platform;
            target.CategoryType = values.CategoryType;
            target.Category = Trimmed(values.Category);
            target.Name = Trimmed(values.Name);
            target.ModType = Trimmed(values.ModType);
            target.Version = Trimmed(values.Version);
            target.Description = string.IsNullOrWhiteSpace(values.Description) ? blankDescriptionText : values.Description.Trim();

            List<ListItem> files = new List<ListItem>();
            foreach (CustomModFileRow row in values.Files)
            {
                files.Add(new ListItem
                {
                    Name = Trimmed(row.LocalPath),
                    Value = Trimmed(row.InstallPath)
                });
            }

            target.Files = files;
        }

        /// <summary>
        /// The platform for a position in the Platform list (PlayStation 3, PlayStation 4, Xbox 360), or null when out of range.
        /// </summary>
        /// <param name="index"> The list position. </param>
        /// <returns> The platform, or null. </returns>
        public static Platform? PlatformForIndex(int index)
        {
            switch (index)
            {
                case 0:
                    return Platform.PS3;
                case 1:
                    return Platform.PS4;
                case 2:
                    return Platform.XBOX360;
                default:
                    return null;
            }
        }

        /// <summary>
        /// The Platform list position for a platform: the reverse of <see cref="PlatformForIndex"/>. The list items are labels,
        /// so a lookup by name never matched a saved mod's platform (the dialog opened with a blank platform box). Returns -1 when
        /// the platform is not in the list.
        /// </summary>
        public static int IndexForPlatform(Platform platform)
        {
            switch (platform)
            {
                case Platform.PS3:
                    return 0;
                case Platform.PS4:
                    return 1;
                case Platform.XBOX360:
                    return 2;
                default:
                    return -1;
            }
        }

        /// <summary>
        /// Whether a name is a plain name. Delegates to the safe-path helper (SafePath.IsSafeChildName), which owns the segment rules.
        /// Note: that rule also refuses a colon and a slash, so a display name such as "Mod: Ultimate" is refused (open decision D2).
        /// </summary>
        /// <param name="name"> The trimmed name. </param>
        /// <returns> True when the name is accepted. </returns>
        public static bool IsSafeName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && SafePath.IsSafeChildName(name.Trim());
        }

        private static string Trimmed(string value)
        {
            return (value ?? string.Empty).Trim();
        }
    }
}
