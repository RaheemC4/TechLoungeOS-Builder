# TechLoungeOS Builder

Choose the Windows edition, apps and desktop you want, then save a Windows 11 ISO or create a bootable USB.

[**Download Builder 0.2.4 for Windows x64**](https://github.com/RaheemC4/TechLoungeOS-Builder/releases/download/v0.2.4/TechLoungeOS-Builder-Setup-x64.exe) · [Release notes and SHA-256](https://github.com/RaheemC4/TechLoungeOS-Builder/releases/tag/v0.2.4) · [Setup guide](TechLoungeOS/Studio/README.md)

https://github.com/user-attachments/assets/c3f4e3e5-64e8-4bd2-96bd-f185bae94ec5

[Watch the walkthrough in HD](https://raw.githubusercontent.com/RaheemC4/TechLoungeOS-Builder/main/docs/preview.mp4) · [What the video shows](docs/VIDEO-CREDITS.md)

## Before you start

**The 0.2.4 installer is unsigned.** Compare the SHA-256 of the downloaded file with [SHA256SUMS.txt](https://github.com/RaheemC4/TechLoungeOS-Builder/releases/download/v0.2.4/SHA256SUMS.txt) before opening it.

- Use Windows 11 x64 with [Microsoft .NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and [WebView2 Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/). Install Builder in a new or empty folder. Setup checks the space available at that location.
- Creating media requires administrator approval, internet access and additional working space on a local NTFS drive. Keep Builder open until verification finishes. Microsoft 365 and Windows require your own licences.
- **Back up the target PC and USB first.** Writing a setup USB erases all its partitions. To try Builder without touching a USB, choose **Save ISO** and give it a new name.
- **Review the deployment defaults.** Custom installations include changes to UAC, Internet launch prompts and legacy file sharing that can reduce protection. Read the [setup details](TechLoungeOS/README.md) before using this media on a work or shared PC.

## Create your installer

1. **Choose Windows.** Import a Windows 11 x64 ISO or download one from Microsoft. If Microsoft declines a download, select **Open Microsoft** or use a direct Microsoft download link.
2. **Review updates.** Select an edition, then **Check this ISO for updates**. Read the changes before adding an update. You can keep the original version. **Upgrade this PC** is a separate action for the computer running Builder.
3. **Choose apps and a desktop.** Review the built-in apps, select extra software and choose a wallpaper. Custom builds include Microsoft 365, Edge, runtime libraries, Store and Xbox setup, HatchZip, Shiftd and TechLoungeTweaks.
4. **Choose an output.** **Save ISO** creates a file. **Setup USB** writes directly to a drive. **USB + ISO** does both. For a finished ISO that needs no customisation, use **Create USB from ISO**.
5. **Follow the build.** The large percentage covers estimated progress across the whole job. The smaller percentage and stage number show the current step. Open **Activity** for details. Check the Windows version shown at the end, especially if an optional update was skipped.

When you boot the customised media, the setup wizard asks for a local username. A password and PC name are optional. Keep the PC on and connected while the first sign-in window finishes installing apps. If setup needs attention, **View activity** explains what stopped and **Retry setup** keeps completed steps.

## What we tested

The 25H2 to 26H2 COMPACT export took **18m 47s**, down from 22m 50s. First sign-in took **17m 11s**, down from 19m 22s. A fresh four-core VM finished all 29 setup steps and returned to the desktop after three restarts. The source and update target matched the previous test. Workspace placement, downloaded packages and host load varied. Physical USB boot and Office activation were outside this test.

[Build and install timings](TechLoungeOS/PERFORMANCE.md) · [Test results](TechLoungeOS/TEST-RESULTS.md) · [Compatibility](TechLoungeOS/COMPATIBILITY.md) · [Changes](RELEASE-NOTES.md)

The [classic ZIP release](https://github.com/RaheemC4/TechLoungeOS-Builder/releases/tag/v0.1.46.0) stays on its existing update channel. Use the **0.2.4 installer** above for the redesigned desktop app.
