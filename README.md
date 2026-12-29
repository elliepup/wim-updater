<img src="wim-updater/Assets/logo.svg" width="72" alt="">

# WIM Updater

Installs Windows updates into a WIM file, so new machines start out patched. It finds and downloads the updates for you, and never changes your original image.

<img src="docs/images/ready.png" width="640" alt="The main screen with a Windows 11 image chosen and two updates ready to install">

## What you need

- Windows 11, and administrator rights on the PC you run it from. DISM can't open or mount images without them.
- Free space on the system drive equal to the size of your WIM plus 20 GB, and about 5 GB more for each cumulative update you download.
- A `.wim` file. ISO and ESD files aren't supported, but you can use the `install.wim` from inside an ISO.

## Get it

Download `wim-updater.exe` from the **Releases** page and run it. There's nothing to install. The app isn't signed, so Windows may show a SmartScreen warning.

## How to use it

### 1. Choose an image

Start the app, select **Choose a WIM file**, then pick the edition to update. The list shows each edition's build and architecture, so check that it's the Windows version you expect. File names can be wrong.

<img src="docs/images/start.png" width="480" alt="The main screen before an image is chosen">

### 2. Add updates

Select **Find updates** to search the Microsoft Update Catalog for your image's Windows version and architecture. The newest regular cumulative update and .NET update are selected for you, unless the cumulative update is already in the image. Select **Download and add** to download and verify them, along with any prerequisites.

<img src="docs/images/find-updates.png" width="480" alt="Search results grouped into Windows cumulative updates and .NET Framework updates">

If you already have the files, select **Add files** instead. When the [Update Catalog](https://www.catalog.update.microsoft.com) lists several files for one update, put them all in one folder and add only the main one. DISM finds the others.

### 3. Update the image

Check where the result will be saved, then select **Update image**. A .NET update takes around 10 minutes. A Windows cumulative update takes much longer.

Each step shows its progress and how long it took, and the taskbar icon shows overall progress. You can keep using your PC. If you cancel or close the app, it safely unmounts the image first.

<img src="docs/images/running.png" width="480" alt="An update in progress, with a list of steps and their timings">

### 4. Use the new WIM

Select **Show in folder** to find the finished file. It contains only the edition you chose.

<img src="docs/images/finished.png" width="480" alt="A finished run showing the time each step took">

Some updates finish installing the first time Windows starts. Before you roll the image out, deploy it to a test machine and check what's installed from an administrator PowerShell window:

```powershell
Get-WindowsPackage -Online | Sort-Object InstallTime -Descending | Select-Object -First 10 PackageName, PackageState
```

## How it works

1. **Copy the edition.** Everything happens on a private copy, so the original is only ever read.
2. **Mount the copy** as a folder, so DISM can work on the files inside.
3. **Install each update**, then compare the image's package list with what it was before. DISM can report success without installing anything, so an update that changed nothing counts as a failure.
4. **Remove superseded components**, if that option is on.
5. **Save and export** to a new, compact WIM.

The new file only appears once every step has succeeded. If anything fails, the copy is discarded and nothing is saved.

## If something goes wrong

| What you see | What to do |
| --- | --- |
| An update doesn't apply, or DISM didn't install it | It's either already in the image, or for a different Windows version or architecture. Remove it, or use **Find updates** to get the right one. |
| "Skipped: an update finishes at first boot" | Nothing. DISM can't clean up while an update is waiting for a restart. The image is fine, just larger. |
| The app asks you to choose a Windows version | Windows 11 22H2 and 23H2 images can report the same build number. Choose the one you have. |
| "A previous run left temporary files behind" | Select **Clean up**. The app or PC stopped partway through a run. |
| Find updates can't reach the catalog | Check your connection or proxy. You can also download the files in a browser and use **Add files**. |
| You can't drag files into the window | Windows blocks that for apps running as an administrator. Use the buttons. |

For anything else, select **Open logs** after a run to see DISM's own log.

Logs, downloads and working files are in `C:\ProgramData\WimUpdater`. Downloads are kept for reuse, so clear out the `downloads` folder now and then.

## Development

Requires the .NET 10 SDK or later. Run the app from an administrator terminal.

```powershell
dotnet run --project wim-updater
dotnet test
```

- The tests use a stand-in for DISM, so they don't need administrator rights or a WIM. After changing `DismImageServicing`, run a real image through the app too.
- When a new Windows version ships, add it to `WindowsRelease.All` so **Find updates** recognises it.
- The Update Catalog has no API, so `UpdateCatalog` reads its web pages. If Microsoft changes them, that's the file to fix.

### Releasing

Push a version tag on `master`. GitHub Actions runs the tests, builds a single `wim-updater.exe` that doesn't need .NET installed, and publishes it as a release.

```powershell
git switch master
git pull
git tag v1.0.0
git push origin v1.0.0
```

Tags with a suffix, such as `v1.1.0-beta.1`, are published as prereleases.
