## 0.2.4 • COMPACT 26H2 • 1 January 2027

**A full update and new ISO took 18m 46.6s.** This includes saving, verifying, cleaning the workspace and reopening the ISO in the test runner. The separate audit of the installation files and the VM test happened afterwards. The 15-minute goal remains open.

| Timed work | Earlier SATA workspace | Separate NVMe workspace |
| --- | ---: | ---: |
| Copy Windows setup media | 51.3 s | 19.0 s |
| Export selected edition | 84.7 s | 64.1 s |
| Mount the image | 59.5 s | 49.0 s |
| Check source and update packages | 130.6 s | 117.0 s |
| Apply cumulative update | 285.7 s | 257.4 s |
| Check Windows and acquire Store packages | 122.8 s | 95.5 s |
| Add apps and setup files | 41.0 s | 15.3 s |
| Save and close the Windows image | 295.5 s | 211.9 s |
| Create ISO | 60.8 s | 87.6 s |
| Verify ISO contents | 75.2 s | 49.9 s |
| **Total including other steps** | **22m 50.3s** | **18m 46.6s** |

The test used the same 25H2 COMPACT source and targeted the same 26H2 build, with output on the same SATA SSD. A separate NVMe workspace became eligible once the new ISO and a single local Office download were budgeted on the drives where they actually reside. Existing ISO replacements, supplied Office sources and USB jobs keep their conservative space checks. The full preflight, free-space reserve used for workspace preference, image health and preservation checks remain in place.

The difference was 4m 3.8s (17.8%). Current Office, Edge and Store downloads changed, host load varied and the new ISO grew from 17.60 GB to 18.67 GB. These runs measure the complete workflow. They do not isolate the effect of a single change. Another earlier NVMe run took 16m 54.1s. Timings vary by drive, configuration, connection and Windows servicing workload.

### First sign-in

First-sign-in setup completed in **17m 11s**, down from 19m 22s in the earlier run. This saved 2m 11s (11.3%) with the same four-core, 2 GiB offline VM configuration. Office began about 9m 06s into setup and had finished by 16m 05s. The original image’s setup work ran first, and all 29 planned steps completed before the final restart. Both times come from the setup window.

File preparation uses 1 MiB sequential transfers, checks the source while copying and rechecks the destination. One background reader can prepare large Office data files while the first machine installer runs, provided there are at least four processors, 384 MiB of available RAM, 512 MiB of available commit and 8 GiB of disk headroom beyond the planned files. Installers still run one at a time. A missing file, changed checksum or missing receipt cannot mark a step complete.

On the 2 GiB guest, no early Office cache was present during Edge installation. A later sample showed about 304 MiB of free RAM. The decision at startup was not logged. Tests exercised the early copy, its resource boundaries and corruption handling separately. A controlled comparison on a larger guest is still needed to measure the impact of early preparation.

### Largest remaining costs

The cumulative update plus image save and close consumed 7m 49s. The next useful comparison is to hold the exact Microsoft package versions and storage layout constant and measure the Windows service, save and unmount phases separately over repeated runs. Office package verification and deployment also take separate time. Running two installers at once or removing the verified readback would change the safety properties of the test.

# Full COMPACT update and ISO export, 15 December 2026

The input was the original 25H2 COMPACT ISO, index 1. The requested target was 26H2 build 26300.9725. Both runs read the source and saved the ISO on D. The stopwatch included reimporting the saved ISO and checking the edition and version. Separate investigative checksums after reimport, installing Windows and running desktop setup are outside the timer.

| Stage | SATA workspace | NVMe workspace |
| --- | ---: | ---: |
| Prepare, copy, export and mount | 3m 15.62s | 2m 02.61s |
| Update, check preservation and scan health | 8m 50.37s | 7m 02.39s |
| Apply settings, prepare WinPE and stage apps | 2m 55.18s | 1m 49.45s |
| Commit and close the image | 4m 39.70s | 3m 25.96s |
| Author ISO and calculate source checksums | 1m 57.81s | 0m 59.60s |
| Verify, clean up and reopen | 1m 38.26s | 1m 34.12s |
| **Total** | **23m 16.94s** | **16m 54.13s** |

The second run saved 6m 22.80s (27.4%). Servicing saved 1m 47.97s. Saving the image took 109.96s for the write and 96.00s for closing. Creating the ISO moved data between separate physical drives. Cache state, system load and the updated desktop payload also varied. These are single runs and cannot isolate the effect of the storage change. The faster run still needed 114.13s less work to meet 15 minutes. It used three health scans, the approved package list, the preservation checks, an integrity-checked commit and complete ISO readback.

The NVMe drive missed the old selection threshold by 320,575,488 bytes. That threshold included space for an ISO being written to a different drive. For a fresh standalone ISO, selection now accounts for the location of that file. The separate workspace must still have its full working allowance and 32 GiB spare to qualify for preference. The destination must pass its own capacity check. Equal-drive, replacement and USB cases retain the conservative threshold.

# Windows image mounting, 15 December 2026

The deferred DISM mount trial took 106.47 seconds. Its first preservation check rejected a link at Windows\System32\Tasks before the first package operation. Discarding and remounting cost a further 180.52 seconds. The fallback finished in 16m 38.62s and reported the original build 26200.9457. The acceptance test rejected it on re-import as intended because it requested 26300.9725. The original ISO was untouched. The workspace was automatically removed. After recording the diagnostics, file identity and SHA-256, the unmounted disposable fallback was removed, restoring 15,212,445,696 bytes on D.

The next normal mount took 44.13 seconds and passed that check. The implementation retains DISM integrity checks and link rejection on both the first mount and the fallback. These are single observations. They cannot establish a general mount speed ratio.

# ISO progress, 15 December 2026

Windows PowerShell verified the same 307 installed files (763,216,213 bytes) against one SHA-256 manifest. The old code reported 42 percentages. The revised loop reuses a 1 MiB buffer across files, reports progress inside large files and emitted all 100 percentages. Both checked all files. The two paired runs used opposite ordering.

| Warm directory check | Earlier code | Revised loop |
| --- | ---: | ---: |
| New, old, old, new | 629, 636 ms | 551, 535 ms |
| Old, new, new, old | 642, 646 ms | 533, 539 ms |

These timings cover the verification loop with warm files. They exclude process startup, mounting and disk latency. They do not measure a complete ISO export. The desktop estimates stage weights separately for updated images. An ISO without a USB target reserves no progress for USB compression.

# Virtual USB, 15 December 2026

The four-core Windows guest prepared the same 1,115-file COMPACT tree for the same 32 GB virtual USB twice. Preparation with a split WIM took 6m 44.37s, including 4m 23.37s in DISM. The intact WIM with separate FAT32 and NTFS volumes took 3m 25.71s. That saved 3m 18.66s (49.1%) in preparation. Recovery, disk cache and VM load varied between these single runs. The split run stopped at the blank disk, so only the second run has a total.

Preparation, writing and verification took 29m 52.58s on the virtual USB. The guest recorded disk I/O retries during readback. This measures the media engine on an emulated USB after staging the files. It excludes the ISO build, menu selections, Windows installation and any physical USB transfer. Both pre-erase content checks and the final readback remain required.

# Full COMPACT update and ISO export, 14 December 2026

Plain Windows 11 IoT Enterprise COMPACT, index 1, went from 26200.9457 to 26300.9725. Both timed runs used the same source and destination drive (D, SATA), software choices and three Microsoft packages. The first used D for temporary files. The second used C (NVMe), verified the private downloads alongside the first scan and used XPRESS for the writable installation image.

| Time on the critical path | Previous | Revised |
| --- | ---: | ---: |
| Select source, check updates, copy files, export and mount | 4m 00.96s | 2m 13.74s |
| Update Windows and check preservation and health | 9m 44.56s | 7m 32.29s |
| Customise Windows, prepare WinPE and stage apps | 3m 14.19s | 2m 04.32s |
| Save and close the Windows image | 4m 54.18s | 3m 49.24s |
| Create ISO, including the source file checksums | 3m 02.91s | 2m 23.31s |
| Verify, finalise, clean up and reopen | 1m 31.84s | 1m 47.22s |
| **Total** | **26m 28.64s** | **19m 50.12s** |

The difference was 398.52 seconds (25.1%). The two servicing rows saved 202.14 seconds in total. Each configuration ran once. Storage, compression and scheduling changed together and download times vary. This measures elapsed time in the desktop worker, including its final re-import. Separate post-run checksums and the administrator prompt are outside the timer. The earlier sub-10-minute result used 25H2 without an upgrade.

The three full Windows health scans took 100.56, 67.82 and 78.62 seconds in the new run. The cumulative package took 253.49 seconds. Setup preparation ran concurrently with the final checks. WinPE itself took 107.34 seconds, up from 78.96 seconds. These overlapping tasks are already in the table. The output grew by 606,791,680 bytes (3.6%). The file-by-file ISO check took 78.49 seconds, up from 75.65 seconds. Remaining verification time includes the saved file checksum, cleanup and re-import.

The faster encoding is limited to the identified plain COMPACT source with an automatic Windows update, standalone ISO output and sufficient free disk space. USB builds and other images keep the existing path. See the [wimlib compression options](https://manpages.debian.org/testing/wimtools/wimcapture.1.en.html) and [Microsoft's DISM export options](https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/dism-image-management-command-line-options-s14?view=windows-11#export-image).

After the timed run, drive ranking was refined to count one copy of Builder's downloaded update packages when saving the ISO elsewhere. The packages move within the same workspace. The initial drive eligibility test, full preflight and 32 GiB preference reserve remain. With 118.9 GiB free on C, the revised selector chose the same NVMe workspace as the timed run. This last selection change was checked against live disk inventory and boundary cases separately.

# Local full-build timings, 13 December 2026

The same Windows 11 IoT Enterprise 25H2 COMPACT source was used for the three runs. Each finished by reopening the saved ISO. They include setup customisation, verification and temporary workspace cleanup. None include a Windows upgrade, a USB write or a boot test. Times on other hardware and images will vary.

| Run | Elapsed | Main difference |
| --- | ---: | --- |
| Previous local worker | 29m 23s | The saved media narrowly exceeded the 16 GB target before solid compression. |
| Revised worker on SATA SSD | 14m 18s | A denser first export fit the target, avoiding the full solid export. |
| Revised worker using NVMe for temporary files and output | 9m 58s | Independent tasks overlapped and verification ran alongside hashing. The final ISO was later copied to the validation drive and checked separately. |

These are end-to-end observations. The storage location and software changed between runs, so the difference cannot be attributed to a single change. The output sizes differ because the compression paths differ. The fastest run used a Core i9-14900K and 32 GB of RAM.

| Part of the fastest run | Elapsed |
| --- | ---: |
| Copy media and export the selected edition | 102 s |
| Mount the image | 45 s |
| Service Windows, prepare WinPE and stage the apps | 212 s |
| Commit and unmount | 185 s |
| Create ISO and verify setup contents | 40 s |
| Other checks, final file verification, cleanup and re-import | 14 s |

Two Windows health scans took 121 s and 59 s within the servicing interval. Preparing WinPE and collecting Store packages overlapped those checks. With the 185 s commit, the scans alone account for over six minutes of this run. A five-minute full custom build plus USB verification remains unproven. For repeated writes of the same setup, choose **Create a bootable USB** using the finished ISO to skip image servicing.

These timings preceded the change to USB sizing. A standalone ISO now skips the USB projection, repack and solid compression. A USB build with or without a saved copy uses the selected drive’s capacity, including headroom. Small drives can still require a slower repack or solid compression. All routes keep the final file verification. Machines with limited memory or processors use less concurrency.

## Variability during the 26H2 upgrade

In a separate COMPACT + DEF run, preparing Microsoft 365 took 447.578 seconds. The Office Deployment Tool recorded two transfers with delays of about 180 seconds each before falling back from BITS. Both transfers recovered. The download overlapped the setup copy and export, so its entire duration cannot be added to those stages. The progress panel now names the prerequisites still being prepared. Builder leaves Windows transfer settings unchanged.

The former ISO-only rule spent another 51.6 s repacking and 799.8 s compressing, then rejected a 14.24 GB result against a USB size limit. The corrected **Save ISO** path omitted both passes. A new full COMPACT + DEF run finished in **18m 57.331s**, including 489.9 s for the Windows upgrade and preservation checks, 224.3 s saving and closing Windows, 46.1 s creating the ISO and 73.6 s for content verification. Office completed in 37.0 s during export on this run. The difference between runs includes that network variation.

This 16.84 GB ISO used more space and requires a larger USB as saved. The earlier 9m 58s run was for a different edition without the upgrade. Build, download and USB preparation measurements are separate. USB file preparation from the saved ISO took 171.4 s for 17.19 GB of setup files against a simulated 64 GB drive. Physical writing and booting were outside this test.

# ISO and USB performance review - 8 November 2026

The app now avoids repeated work in USB-only, ISO-plus-USB and same-session saved-ISO-to-USB paths. This does not establish a hardware ceiling or guarantee speed on every PC.

| Stage | Evidence and finding | Result |
| --- | --- | --- |
| ISO import | WIM metadata is queried once, without mounting each edition. | Existing fast path retained. |
| Prerequisites and downloads | Office took about29seconds; sixteen runtime downloads about36seconds in build-3103. Current-version resolution and Microsoft signature checks are required. | Up to two independent prerequisite jobs overlap, backing off to one below2GiB available RAM. WinGet runtime downloads remain serial within their job. A checked same-session Office cache can seed a fresh Current-channel ODT resolution. |
| Source copying and edition export | Source ISO was copied before a roughly199second selected-edition export. Changing the temporary compression or ISO mount lifetime could change disk requirements and recovery behaviour. | Current compression retained; not changed without a representative native Windows-image comparison. |
| Main image servicing | Full before/after health scans and configuration checks occupy substantial time. | Reuse only the immediately preceding successful update transaction's full healthy scan, once on the same unchanged mount. Initial update and final servicing scans and preservation checks remain; no quick-health substitute or broad repair. |
| WinPE preparation | Interface pass plus separate compatibility pass previously mounted/saved the selected boot image twice. | One private transaction, one mount/commit per index, one shared before/after file snapshot per index. Services, original tools, compatibility values and boot metadata remain verified. |
| Payload staging | An intermediate complete hash inventory was repeated before the final inventory. | Removed the redundant intermediate inventory; final complete payload hashes remain. |
| Final ESD compression | Fixed two-thread setting underused this host. Pinned source documents about640MiB per default solid-compression thread. | Select1-8threads from CPU count and current available RAM, with reserved headroom; fail before compression below1GiB free. Same format, chunk size, integrity checks and16GB budget. |
| USB-only output | Previously exported, read back and extracted a temporary ISO. | Writes checked build files directly. No temporary ISO or second media copy. |
| ISO plus USB | Previously extracted the ISO just produced. | Uses the completed private media. Saved ISO is checked against its accepted hash before reuse. |
| Saved ISO then USB in the same session | Previously re-extracted unchanged exported media. | Reuses its recorded workspace/hash while the user's choices still match; changed ISO is rejected. Unrelated existing ISOs retain normal extraction. |
| FAT32 splitting | Necessary on small drives with large WIMs, but wasteful for full-capacity NTFS data volumes. | Large devices retain the WIM and use native FAT32 boot plus maximum-size NTFS data. Small devices retain checked WIM splitting. |
| Physical USB writing | Live samples showed16-20MB/s writing and around83MB/s verification reads. No comparative device benchmark or negotiated-link query establishes the exact hardware ceiling. | Sequential chunked copying and real byte progress retained. No global write-cache, antivirus or buffer-flush changes. |
| Verification | Source hashes before erase, target hashes after writing, complete ISO readback and protected replacement cost time. | Preserved. No success before verification. |
| Diagnostics and UI | Earlier logs lacked consistent per-command/stage durations. Completion was buried among controls. | Stage timings in state/log plus command durations/exit codes; dedicated completion screen, large checkmark and bounded background taskbar flash. |

## Results actually measured

- Original user run: about26minutes preparing/customising/exporting Windows,4.5minutes additional USB preparation, then about18minutes writing/verifying after confirmation. Those intervals have different workloads and are not isolated hardware measurements.
- The cached0.1.43 full-capacity rewrite finished in20:19 in the actual UI. It reused the earlier Windows build; this is not a fresh-build speed comparison. All1,117files plus66boot-file copies verified. Physical read-only partition inspection confirmed one visible61,198,041,088byte NTFS volume and an active792,723,456byte unlettered EFI boot partition(type239). Replug/firmware boot remains separate.
- Native256MiB synthetic archive, alternating order, two samples each:2threads averaged12.612seconds, selected8threads averaged7.839seconds, about37.8% less compression time. All four exports were135,539,802bytes; every extracted file matched its SHA256. This is warm local archive evidence, not a Windows or whole-USB speed claim.
- Native inert two-image WIM: actual DISM, Offline Registry and WIMGAPI preparation passed with exactly2mounts/2commits in18.74seconds. Independent native extraction verified all original tools/services, all three compatibility values on both images, the interface only on boot index2 and the unchanged original backup. This tiny fixture was never booted and contains no installable Windows.
-1,027ordinary regression checks passed before the final native-fixture CLI addition, which compiled separately. Final WPF completion/activity/minimum-layout and Unicode checks passed. No fresh installation or automated physical USB write was performed.

Evidence: artifacts/pipeline3024-baseline.json, pipeline3024-compression.json, archive-perf3018/results.json, pe-native3023/result.json, perf3021-regression.log, output3022-checks.log, completion3022-checks.log, copy3022-checks.log and physical3017-full-capacity.json.

A fresh real Windows build with0.1.44 has not been timed. The new timings provide that comparison on the next requested build without repeating installation tests. No universal compatibility or bottleneck-free claim is made.

## 8 November: cached physical rewrite observation

The repaired cached-media rewrite completed verification in about 19 minutes 20 seconds after writing began. Bounded observations found approximately16-20MB/s writes and87MB/s verification reads; source SSD activity was low while writing. This locates the observed wait on the USB write path, but does not establish a hardware-only cause, negotiated USB mode or maximum achievable speed. No antivirus, write-cache or removal-policy settings were changed. The prepared payload is13.56GB including mandatory Office files, rather than just the5.91GB source ISO. Skipping repeat customisation/export/extraction saves preparation work; the physical copy engine itself was unchanged for this rewrite.

## 8 November: actual 26H2 compression and larger-USB capacity

The native build-3103 updated Ghost COMPACT + DEF from 26200.9457 to 26300.9725 and passed servicing, health and preservation checks. Solid ESD compression then took 822.558 seconds with eight threads, producing 9,414,583,416 bytes from a 12,071,782,285-byte accepted WIM. This host has an i9-14900K and had about13.8GiB available memory when compression began; CPU model alone does not establish usable compressor concurrency.

A read-only native LZX export comparison took193.128seconds and produced11,981,695,507bytes. That is not a whole-build comparison. Keeping the accepted WIM avoids solid recompression but increases the bytes to copy; small USBs and conservative saved-ISO output can still require compression.

USB-only preparation now passes the selected device's actual capacity through to the packing decision. It retains existing image compression when the complete media and boot-layout allowance fit. Saved ISO output retains the conservative16GB target. Required payloads, health checks, preservation checks and file verification are retained.

The completed3103 payload exceeded the conservative15.5GB budget:14,183,706,101 media bytes require15,717,072,142bytes including layout/headroom. No ISO was exported. A guarded private recovery retained that failure journal and reused the committed media for the actual61,991,813,120-byte Kingston. Normal preparation checked all1,115files and created prepared.json; the original ISO hash was unchanged. This establishes prepared-media readiness for that larger USB, not a physical write or fresh installation pass. Evidence: artifacts/handoff3114-proof.json and build-3103/image-packing.json, windows-update/result.json and fast-export3113-result.json.

## 8 November: 0.1.46 performance candidate

The prerequisite batch now runs at most two independent jobs together. Each writes to a separate workspace folder. Runtime WinGet downloads remain serial; servicing, image commit, compression and USB writes remain serial. Failure/cancellation joins active peers before returning. Below2GiB free RAM only one download job runs. Four inert150ms jobs measured approximately632ms serial and315ms paired; this demonstrates scheduling, not a real network or whole-build improvement.

Within the same app session, a completed Office workspace may seed a later build. Every cached Office file is checked against its Builder receipt and held read-only until copying finishes; corruption, incomplete data or an invalid receipt falls back to fresh acquisition. No extra persistent cache is created. The signed Microsoft ODT is refreshed and unpinned Current-channel resolution runs again, so reuse does not pin an old Office release. A cache on the selected USB volume is excluded. Real ODT network reuse was not retimed for this candidate.

After a verified Windows update, the next servicing stage consumes that exact mount's healthy full scan once. Only read-only recovery/feature validation occurs between the scan and consumption. Before-update and final post-provisioning scans and every preservation gate remain. The redundant scan took98.990seconds in build-3103; that is avoided work from the recorded run, not a newly timed whole build.

Large-file checksums now reuse the1MiB sequential reader, with cancellation between chunks. Export readback uses a1MiB stream for files of16MiB or larger. Alternating warm256MiB fixture samples measured C# checksum averages201.47ms before versus126.88ms after (about37% less time), and Windows PowerShell5.1 averages194.24ms versus133.92ms (about31%). Digests matched. Real PowerShell readback also rejected a one-bit mutation beyond16MiB. Every source/target byte still gets hashed; no verification was removed.

Increasing LZMS from8 to12threads did not help the native1GiB inert archive:8 averaged23.197seconds,12 averaged23.664seconds. All four outputs were542,254,538bytes and extracted file digests matched. Production remains capped at8 with its existing memory budget. Larger USB-only builds can avoid the822.558second solid recompression when their complete uncompressed media fits; small USB/saved ISO budgets may still require it, and larger files add transfer time.

The user's already prepared26H2 Kingston USB subsequently completed full file readback (build-3103/usb-write.log). It was produced before these performance changes and is not a fresh0.1.46 timing result. A compression comparison briefly shared D: with its write and may have added contention; further native benchmarks were stopped while it finished. No original ISO, physical partition, write-cache setting or antivirus setting was changed by these performance checks.

Validation:1,078 ordinary regression checks; compiled WPF output-flow, Unicode and minimum-size USB completion/activity checks; Release and self-contained publish with zero warnings/errors. Evidence: artifacts/perf3126-*, hash3123-dotnet.log, hash3123-proof.json, and compression-scaling3121/results.json. These are logic, native inert-file and interface checks, not a fresh Windows installation or proof of faster physical USB writes on every machine.
## 12 December 2026 · Media preparation and Rust comparison

Keep the C# media engine. The isolated Rust SHA-256 trial did not produce a consistent speed advantage across workloads. No Rust library or build dependency was added to Builder.

### Existing pipeline improvements

Two alternating comparisons each used one warm-up and five measured pairs, a private local directory with 1,053 files totalling 476,921,473 bytes, the previous and revised compiled methods and Windows PowerShell readback. Times are medians of the summed stages within each trial. Each trial checked names, lengths, content hashes and copied timestamps.

| Timed stages | First run, before → after | Repeat, before → after | Repeat time saved |
| --- | ---: | ---: | ---: |
| ISO file manifest and directory readback | 1,332 → 666 ms | 1,346 → 674 ms | 49.9% |
| Staged scan, file copy and full verification | 903 → 687 ms | 907 → 700 ms | 22.8% |

Builder shares a size-ordered scan between the ISO and USB paths. At most two workers hash staged files and the limit drops to one on a single logical processor or below 2 GiB available memory. Readback enumerates entries directly and reuses the SHA-256 provider. The copy path avoids repeated folder setup and file reopens. Device writes and readback stay sequential. USB preparation reads the image directory once for all editions.

### Isolated Rust trial

The .NET 10 Release harness called Builder's managed file functions and a separate Release Rust library using sha2 0.11.1. Only the hashing implementation changed. Six measured pairs in alternating order followed a warm-up. Each variant ran in a fresh process using the same warm files, 1 MiB buffers, cancellation and progress semantics. Numbers below are medians. Peak working set is cumulative for the test process at each stage.

| Work | C# elapsed | Rust elapsed | C# / Rust CPU time | C# / Rust peak MiB |
| --- | ---: | ---: | ---: | ---: |
| Hash 4,945,311,108-byte install.wim | 2,191.5 ms | 2,188 ms | 2,188 / 2,164 ms | 27.42 / 24.63 |
| Two-worker scan of 1,053 files | 140 ms | 141 ms | 250 / 242 ms | 30.86 / 28.97 |
| Copy and read back those files | 581.5 ms | 574 ms | 633 / 594 ms | 34.61 / 33.86 |

All digests agreed. Checks covered Unicode, empty files, sizes around block boundaries, altered bytes, missing files, cancellation and progress callbacks. Copy and verification took 580–588 ms in C# and 568–606 ms with Rust. The 7.5 ms median difference sits inside ordinary variation. Memory differences of 0.75–2.79 MiB apply only to the harness.

### Interface timing

In the compiled WPF window at 1280 × 800, 100 measured page changes after one warm cycle took a median 0.87 ms for selection and layout at idle and 0.76 ms during a background image hash. Including a wait for the dispatcher to reach background priority raised the 95th percentile to 26.64 ms and 27.32 ms respectively. Profile frame delivery on-screen before changing animation code based on these figures.

Measurements cover warm local files and offscreen layout. They exclude ISO authoring, DISM servicing, downloads, real USB throughput, display latency, and a full Rust UI rewrite.
