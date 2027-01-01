# TechLoungeOS Builder 0.2.1 | Build time and temporary storage

13 December 2026 · Local Windows desktop · Windows 11 x64

## What happened

Builder 0.2.0 spent **19 minutes 29 seconds** on screen before it returned to review. The worker log covers **19 minutes 18 seconds**, including the discard. It starts at 01:47:18 UTC and ends at 02:06:36 UTC. The source had six editions. The selected IoT Enterprise COMPACT image was on build 26200.9457.

The Microsoft packages successfully reached build 26300.10253. The installed configuration no longer matched the source. The preservation report contains **51 differences**. There are 47 configuration changes, including 41 service definitions, scheduled tasks, the default profile and an Explorer preference. The Windows Defender directory appeared where it had been absent. Three system app entries changed. A change in directory presence alone does not establish that a service was running.

The previously reviewed migration ends at 26300.9725. It cannot cover a different set of packages and system changes. Builder refused the commit and DISM confirmed a successful discard. The run never reached ISO creation. Keep the original **26200.9457** build to customise this source with 0.2.1. Selecting a different edition or obtaining a later Microsoft update requires its own checks.

## Where the time went

Measured from the job's stage journal, command timings and final discard. The screen clock also includes time outside the worker. Durations are rounded.

| Completed work before stopping | Seconds | Change in 0.2.1 |
| --- | ---: | --- |
| Preparation and Microsoft version check | 0.2 | Reject unsupported custom migrations here when the source metadata identifies them. Repeat the gate on mounted evidence. |
| Release packages | 28.0 | Only download an eligible release. Report package transfer progress. |
| Required installers | 69.3 | On machines with at least four logical processors and 4 GiB of available memory, overlap these with media preparation. Keep bounded concurrency and join all work before mounting or returning. |
| Copy setup files | 29.4 | Report byte-based copy progress. Keep the source read-only. |
| Export selected edition | 184.3 | Use a tested native export path on suitable solid images. Release the workspace copy of the multi-edition file as soon as export succeeds. |
| Mount selected Windows image | 68.5 | Keep integrity checking and a single owner for servicing. |
| WinPE preparation | 118.2 | Defer until the Windows update and source checks pass. This avoids editing two boot images if Windows cannot be preserved. |
| Apply Windows updates and check the image | 568.9 | Move the preservation verdict ahead of the last full health scan. Every accepted update still requires a healthy final scan. |
| Discard uncommitted mount | 91.5 | Wait for Windows to finish. Keep recovery evidence and any unresolved mount intact. |

**Inside the 568.9 seconds**, the initial full scan took 135.2 seconds, cumulative update KB5143899 took 256.5 seconds and the second full scan took 102.7 seconds. The remaining time included inventories, the approved artwork repair, payload and signature checks, the enablement package and version readback. The differences were recorded around 02:03:22. The earlier code still ran the final scan before rejecting them. The new order saves that scan on a detected conflict. Time savings in this table overlap and must not be added together.

The high-value change for this failure is the early compatibility check. It prevents the known incompatible route from entering the expensive stages. A compatible build still needs the work that applies to the chosen media. No end-to-end duration for a successful 0.2.1 production build has been measured.

## Export measurements

The two new trials used the same copied installation file and edition index 1 from the failed job. Each wrote a new, disposable WIM. Both used the bundled wimlib 1.14.5 executable and library, eight threads, LZX level 30 and integrity checking. The [wimexport manual](https://manpages.debian.org/testing/wimtools/wimexport.1.en.html) describes exporting a solid image into an ordinary LZX WIM.

| Path | Export time | Output bytes | Additional independent verification |
| --- | ---: | ---: | --- |
| Original DISM maximum compression, original job on D | 184.319 s | 6,050,685,671 | Original mount completed with integrity checking |
| Native trial 1, scratch on C | 59.195 s | 6,098,629,167 | Passed in 26.524 s |
| Native trial 2, scratch on C | 56.852 s | 6,098,629,167 | Passed in 25.905 s |

The observed export time fell by about **68 to 69%**. The output grew by 47,943,496 bytes, about 0.8%. The old result is a historical stage measurement and the trials used a different output drive, potentially different cache conditions and no concurrent installer downloads. The additional independent verification times are separate. This comparison cannot predict total build time.

The first trial's detailed file listing matched the source edition across 168,174 entries and 168,187 stream hashes. The comparison included paths, attributes, security descriptors, timestamps and hard links. The SHA-256 of the selected listing records was `6ad429389e37b64dbc16b169a36b2456183c48b40ed9da8e94501051a2db81ad`. Both temporary trial images were removed. The product additionally checks tool hashes, reads back single-edition metadata through Windows and retains the DISM mount integrity check. Non-solid sources and machines below 2 GiB available memory use DISM export.

## Why the failed folder reached 26.7 GiB

The folder contained **28,750,347,830 bytes**, or 28.75 decimal GB, after discard. This is an inventory of retained files, not an observation of peak disk allocation. Windows needs working space to modify and verify an offline image while leaving the original ISO intact. The old worker also kept files whose job had finished.

| Files from the failed build | Bytes | New lifetime |
| --- | ---: | --- |
| Copied installation media | 5,927,958,773 | Release the multi-edition install.wim portion, 4,945,311,108 bytes, after export. Keep the setup tree until ISO or USB verification finishes. |
| Exported selected edition | 6,050,685,671 | Service this one image and move it into the setup tree. Repack only if projection requires it. |
| Update download folder | 5,303,236,052 | Move private downloads into the verified folder on the same volume. Preserve user-supplied packages separately. |
| Update verification and evidence | 5,304,470,351 | Hold packages against modification through checks and release private MSUs after successful readback. Keep the plan, results and diagnostics. |
| Office preparation | 3,853,141,824 | Move private Office data files into the setup tree. Fall back to copying when an open handle prevents a rename. Preserve an external cache. |
| Original boot image copy | 665,413,106 | Prepare later. Release temporary boot data when all mounts are safely closed. |
| Remainder | 1,645,442,053 | Includes other installers, logs, artwork and metadata. Archive diagnostics and release temporary data. |

The copied installation file and redundant MSUs alone total **10,248,546,003 bytes** which no longer need to coexist at the preservation check. The Office copy would have happened later, so it is excluded from this number. A successful ISO, saved replacement backup, servicing scratch files and split USB files can still increase disk use. The original 26.7 GiB is neither a required minimum nor a guaranteed maximum.

### Cleanup rules

The desktop worker reserves a fresh job directory and holds an exclusive marker. It checks mount state, known mount directories, recovery reports and linked paths before any cleanup. It archives logs in `%LOCALAPPDATA%\TechLoungeOS\Builder\Logs`. A locked payload leaves a warning while independent files can still be released. If log archiving fails, original logs stay available. An unresolved mount stops cleanup. The worker removes its newly created parent only if empty. It does not sweep older jobs, assume a foreign directory is disposable, or remove a chosen ISO or recovery backup.

The old failed job remains separate. Forty diagnostic files were checked against a 22,524,112-byte ZIP. The first collection attempt encountered a protected WinPE wallpaper backup. The archive excludes the ordinary picture backups and keeps the audited artwork repair evidence. One protected temporary wallpaper denied a normal-user access check. Automatic approval review subsequently blocked the proposed old-job cleanup before execution. The one-off review script passed its read-only inventory and archive checks. No disk space has been credited for deleting that job.

### Other performance options

| Candidate | Evaluation |
| --- | --- |
| Skip customisation for an existing finished ISO | The existing ISO-to-USB route already avoids export, offline Windows edits and new WinPE integration. Use this route when the finished image already contains the desired customisations. |
| Mount with DISM /Optimize | [Microsoft documents deferred work on first directory access](https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/mount-and-modify-a-windows-image-using-dism). Time mount plus the first full inventory and servicing pass before changing the default. |
| Export directly from the mounted source | Could avoid copying the large installation file in the first place. Requires one continuous, read-only, identity-checked mount through copy and export, guaranteed dismount on cancellation and tests for existing mounts, missing letters and external media. |
| Reuse downloads on retry | Prefer verified, version-specific, byte-limited caching with explicit eviction if repeat-build data demonstrates a benefit. An unlimited retained installer cache would recreate the space problem. |
| Parallelise more work | Two independent prerequisite slots already reduce the synthetic scheduling sample from about 638 to 317 ms. This synthetic test says nothing about Internet throughput. Keep a single mutating servicing operation on an image. Test resource contention on slower disks and lower-memory machines. |
| Reuse a service-health result | Only a successful, same-image, single-use handoff can cover the immediately adjacent scan. Keep final image checks, hashes, signatures, USB readback and the original recovery paths. |
| Port additional code | The measured long stages run in Windows servicing, native image compression and external downloads. No separate managed CPU hotspot justified a Rust port. Further native changes need repeatable complete-job measurements. |
| Stream multiple output copies or reuse failed images | Protect against target changes, preserve atomic replacement and independently verify the final media. An image rejected by source preservation is not a retry checkpoint. |

## Remaining validation

Use the same disposable source, options, storage volumes and resource limits for comparison. Measure cold and warm runs separately for stock and customised media, with and without an eligible update. Record elapsed time and peak allocated bytes on both working and output volumes from start through cleanup. Include a failed update, cancellation while downloading, low space, a locked file, recovery on failed dismount and an interrupted worker. For an accepted build verify the saved ISO, boot it in an isolated VM and exercise the updated WinPE shell and first login. Test USB writes only on an explicitly owned disposable virtual USB in the isolated VM. The [test record](../TechLoungeOS/TEST-RESULTS.md) distinguishes completed checks from these open gates.
