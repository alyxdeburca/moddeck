namespace ArisenStudio.Forms.Pages.Library
{
    /// <summary>
    /// The PKG Store page (slice S5, old PagePackagesPS3, ledger MW3-001 to MW3-009): PS3 packages (games, demos, DLC, avatars, themes).
    /// Buttons: Sort, Install, Download, Show Details. Filters: category, name, region, status, modified date (equal, at least, at most).
    /// Columns: category, name, region (the old header; the value is the package title ID), modified date, file size, status; the row's Url is its identity (the row Key).
    /// The old file size filter was inert (ledger MW3-001) and is not ported (Q-016, D-241). The old status filter was inert (MW3-003); here the status filter works.
    /// The old Add to Favorites handler (ledger MW2-133) had no tile in the old designer, so the old page never showed the button; it is added here as requested.
    /// Register under ShellPageKeys.PkgStore. Download and Show Details are events the shell answers (package transfer, package details dialog).
    /// </summary>
    internal sealed class PkgStorePage : LibraryPageBase
    {
        public PkgStorePage()
            : base(new LibraryPageConfig
            {
                Kind = LibraryKind.Packages,
                Title = "PKG Store",
                SortButton = true,
                // Old tile order: Sort, Install, Download, Show Details (MainWindow.Designer.cs:9355 and the packages tiles).
                InstallButton = true,
                // Q-017/Q-020 (DEV row): off until a reader shows Packages favourites. AddFavorite still stores them.
                AddFavoriteButton = false,
                DownloadButton = true
            })
        {
        }

        protected override LibraryLayout CreateLayout(LibraryPlatform platform)
        {
            LibraryLayout layout = new LibraryLayout();
            // Old GridViewPackages pins (MainWindow.cs:7592-7607): Category 98, 110 for the third column, Modified 128, File Size 116, Status 96.
            // The third column is headed Region (LABEL_REGION, MainWindow.cs:7242-7251) but holds the package Title ID value
            // (MainWindow.cs:7570-7576 adds package.TitleId there). The header follows the runtime code (MW3-004), the value is kept.
            layout.Column(LibraryField.Category, "CATEGORY", "Category", 98)
                .Column(LibraryField.Name, "NAME", "Name")
                .Column(LibraryField.TitleId, "LABEL_REGION", "Region", 110)
                .Column(LibraryField.Modified, "MODIFIED_DATE", "Modified Date", 128)
                .Column(LibraryField.Size, "FILE_SIZE", "File Size", 116)
                .Column(LibraryField.Status, "STATUS", "Status", 96);
            layout.Filter(LibraryField.Category, "CATEGORY", "Category", 130)
                .NameSearch(LibraryField.Name, "NAME", "Name");
            layout.Filter(LibraryField.Region, "REGION", "Region", 90)
                .StatusFilter();
            layout.DateFilter = true;
            // Q-016 (settled, integration/DECISIONS-SETTLED.md): the inert Packages file-size filter is not ported. The File Size
            // column stays; the size filter control, its handler and its fields are not created on this page (record DEV row D-241).
            layout.DefaultSort = LibraryField.Name;
            return layout;
        }
    }
}
