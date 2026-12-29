<img src="wim-updater/Assets/logo.svg" width="72" alt="">

# WIM Updater

Installs Windows updates into a WIM file, so new machines start out patched.

1. Choose a WIM and the edition to update.
2. Select **Find updates** to download the latest cumulative updates, or add `.msu` or `.cab` files from the [Microsoft Update Catalog](https://www.catalog.update.microsoft.com). If the catalog lists several files for one update, put them all in one folder and add only the main one.
3. Select **Update image**.

The result is a new WIM containing only the edition you chose. The original is never changed, and nothing is saved if any update fails.

Needs administrator rights, and free space on the system drive equal to the WIM's size plus 20 GB. Working files, logs and downloads are in `C:\ProgramData\WimUpdater`. Downloads are kept for reuse, so clear out `downloads` now and then.

## Development

When a new Windows version ships, add it to `WindowsRelease.All` so **Find updates** recognises it. The Update Catalog has no API, so `UpdateCatalog` reads its web pages and may need fixing if they change.

Requires the .NET 10 SDK or later.

    dotnet build
    dotnet test

The tests use a stand-in for DISM, so they don't need administrator rights or a WIM. Run a real image through the app after changing `DismImageServicing`.
