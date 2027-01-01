# TechLoungeOS Builder desktop

Open **TechLoungeOS Builder** from Start. The Windows 11 x64 app uses WPF, the .NET 10 Desktop Runtime and WebView2. Its interface is embedded in the desktop package.

## Install or remove Builder

1. Close Builder and open **TechLoungeOS-Builder-Setup-x64.exe** from [release 0.2.4](https://github.com/RaheemC4/TechLoungeOS-Builder/releases/tag/v0.2.4). The download is unsigned. Compare its SHA-256 with `SHA256SUMS.txt` before opening it. This installs the app for your Windows account.
2. Use **Browse** or enter a new or empty folder on a local fixed drive. When you browse to a folder that contains files, setup suggests a Builder subfolder. Check the full path before selecting **Install**.
3. **Space needed** includes the app and uninstaller on the selected drive. Setup refreshes the free space every two seconds. If it falls short, free the indicated amount or change drives. Windows image builds need separate temporary space.
4. Choose **Open Builder** when setup finishes. An older, unregistered copy keeps its files and Start shortcut. If that shortcut already exists, the new one is **TechLoungeOS Builder (Desktop)**.

To remove this installation, open **Settings > Apps > Installed apps**, find **TechLoungeOS Builder** and choose **Uninstall**. Check the folder in the removal window. Uninstall leaves your ISOs, downloads, logs, settings and any changed files in place. To switch folders, uninstall the registered copy and run setup again.

## Make media

1. Choose an existing Windows 11 x64 ISO or select **Download Windows 11**. Pick your language and a new filename on a local NTFS drive. Allow about 20 GB free for the UK download. Builder checks the Microsoft files, makes the ISO and opens it for you. If Microsoft declines the request, use **Open Microsoft** and open the downloaded ISO, or choose **Use a Microsoft link** for a direct 64-bit download link.
2. Choose the Windows edition you want. **Check this ISO for updates** leaves your PC and original ISO unchanged. Review the suggested build, then add it or leave it out. **Undo** removes it. Checking again keeps the same verified choice. Changing edition clears the selection. **Keeping your original Windows build** means you can continue customising the current version without that update.
3. At Finish, pick **Save ISO**, **Setup USB** or **USB + ISO**. Give a saved ISO a different name or folder from the input. Builder adds the .iso extension for you. **Save ISO** skips extra compression, so you may need a larger USB later. Choose **USB + ISO** to keep a copy and let Builder compress the files if needed for your drive. **Setup USB** writes the customised files without making an ISO. If there is no suitable USB drive, **Save ISO instead** keeps your selections.
4. Review the targets. After Windows administrator approval, a new ISO starts automatically. The helper asks separately before replacing a file or erasing a USB disk. Confirming a USB job authorises deletion of every partition on that drive after preparation and the final identity checks.
5. Keep the app open and the drive connected until verification completes. The large percentage estimates progress across the job. The smaller one tracks the numbered stage. **Activity** lists all stages. An operation can remain at 99% while Windows finishes its checks.
6. Read the result before installing. **Optional update skipped** means Builder kept the original Windows version and applied your other choices. If Builder cannot restore a clean copy or verify the setup files, it stops. If the ISO was saved but writing the USB failed, select **Retry USB from saved ISO**. You can also use **Create USB** beside the last saved ISO when you next open Builder. Always check the drive again.

For an existing finished ISO, **Choose ISO for USB** retains the original Windows and boot images. This skips customisation and places the verified TechLoungeTweaks installer separately on the USB. Run that installer after Windows setup. Use a custom build to integrate the new WinPE shell and first-login setup.

## Temporary storage

Builder needs a working copy to service Windows and check the finished media. It prefers a suitable local NVMe drive with enough space and a 32 GiB reserve. For a new ISO saved to a different drive, it budgets for the temporary files and the finished image on their respective drives. The size varies with the source, update packages, installers, Windows servicing and output mode. Keep the work folder in place during the build.

After a normal success, cancellation or failure, the desktop worker saves a ZIP of diagnostic logs under `%LOCALAPPDATA%\TechLoungeOS\Builder\Logs` and removes its own temporary files. Open **Activity** for the location. If Windows needs mount recovery, leave the indicated folder intact. A locked file can remain after other files are removed. Builder never sweeps other builds, including workspaces from older versions or abruptly terminated workers.

## Plain COMPACT and 26H2

With the tested Windows 11 IoT Enterprise COMPACT 25H2 build 26200.9457, use **Check this ISO for updates** and **Add 26H2 to build**. The reviewed target is 26300.9725. You can leave COMPACT selected. The update adds one offline scanner file and one outbound firewall rule for File Explorer. Defender Antivirus stayed absent in the first-boot test. Builder verifies the original installation image and update files when you build. See [compatibility](../COMPATIBILITY.md) and [test results](../TEST-RESULTS.md).

## Local development

From this directory, use PowerShell 7.2 or later with Node, npm and the .NET 10 SDK. Local build files belong outside synced folders. The current machine has the SDK and verified setup dependencies under `%LOCALAPPDATA%\TechLoungeOS\MediaLab`. Packaging requires the stable signed `builder-update.json` envelope and its matching extracted `support\integration` tree. Only the files listed under integration are taken from that release. Rebuild the native payload using [the WinPE instructions](../PeBackground/README.md) if it changes.

    $lab = "$env:LOCALAPPDATA\TechLoungeOS\MediaLab"
    $sdk = "$lab\dotnet\dotnet.exe"
    npm ci --ignore-scripts
    ./Package.ps1 -Dotnet $sdk

Add `-Installer` to create `TechLoungeOS Builder Setup.exe` in the lab folder. Packaging also requires the .NET Framework 4.8 targeting pack and NSIS 3. The normal desktop package uses its existing .NET 10 runtime requirements. Windows removal runs the same WPF interface from a temporary directory so it can release the installed files. Building the installer does not install the app or schedule an update.

Use `-Queue` on the packaging command to submit a complete local package to the existing per-user background updater. The sign-in and hourly task waits for Builder to close and checks hashes before replacing changed files. Keep the package intact while `%LOCALAPPDATA%\TechLoungeOS\BuilderUpdater\pending-desktop.json` exists. The task records its result in `last-check.json`. This local channel does not fetch public releases of the older interface.

## Checks

From this folder, build `../Installer/tests/SetupChecks.csproj` in Release with `--artifacts-path "$lab\SetupLab"`. Run `SetupChecks.exe` with the full setup EXE path and a new local evidence folder. It checks both offscreen windows, installs the embedded payload under that folder, uses an isolated per-user registry key and shortcut directory, and removes the app files. Run `StudioChecks.exe --install-update <new-test-folder>` separately to check the local update worker with small test files. The registered local task must run the matching worker before using `-Queue` with a custom installation.

Run `StudioChecks.exe --progress-ui <local-test-directory>` for the isolated workspace, progress and live language list checks. The progress scenarios replay worker reports without servicing Windows. See the [timing and storage report](../../docs/Builder-0.2.1-performance.md).

The following opt-in tests require local disk space. Keep the original ISO outside the test folder.

* `--transfer-fixture <source.iso> <unused-copy.iso>` runs the downloader against a local response, checks the saved file and reopens it. A successful test removes the copy.
* `--prepare-only <source.iso> <unused-local-folder>` prepares setup files and checks a simulated USB layout. It never formats or writes a USB. The temporary files are removed on exit and a diagnostic ZIP is kept.
* `--build-new-iso <source.iso> <index> <empty-local-folder>` requires administrator approval. It builds with the selected source version and writes a new ISO, then reopens it. It cannot replace an existing output or write a USB. A cleanup warning returns exit code 5 separately from an invalid output.

Build `tests/StudioChecks.csproj` in Release for `win-x64` with `--artifacts-path "$lab\artifacts"`. Place a copy of the verified integration directory beside StudioChecks.exe. Run the checks as an ordinary user with a read-only source ISO path and a dedicated local test directory as separate arguments. The offscreen interface uses an isolated profile. A separate test worker can only decline the final confirmation.

The optional arguments `--readback <source.iso> <new-scratch-path> <approved-oscdimg.exe>` prepare actual setup files, plan a fixture disk and export and verify a temporary ISO. Check free space first. No physical disk is selected or written. Keep the source, logs and evidence, then verify the temporary image is detached and unused before clearing the disposable workspace. See [the test record](../TEST-RESULTS.md) for the four-core installation results and the checks that still need physical hardware.
