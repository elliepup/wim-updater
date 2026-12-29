# WIM Updater

Installs Windows updates into a WIM file, so new machines start out patched.

1. Choose a WIM and the edition to update.
2. Add `.msu` or `.cab` files from the [Microsoft Update Catalog](https://www.catalog.update.microsoft.com). If the catalog lists several files for one update, add them all.
3. Select **Update image**.

The result is a new WIM containing only the edition you chose. The original is never changed, and nothing is saved if any update fails.

Needs administrator rights, and free space on the system drive equal to the WIM's size plus 10 GB. Working files and logs are in `C:\ProgramData\WimUpdater`.

## Development

Requires the .NET 10 SDK or later.

    dotnet build
    dotnet test

The tests use a stand-in for DISM, so they don't need administrator rights or a WIM. Run a real image through the app after changing `DismImageServicing`.
