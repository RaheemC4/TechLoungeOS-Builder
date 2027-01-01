# Native WinPE setup and tools

`SetupPreview.c` now builds the embedded `PeBackground.exe`: a persistent native Win32 shell with an animated background, account form and original-image tools panel. Normal desktop mode previews the interface without deploying Windows or accounts. Deployment requires explicit `--pe` and genuine WinPE checks. The PE shell has no browser, network, service or .NET dependency; the installed Windows account helper separately requires retained .NET Framework 4.

Custom builds use the boot index declared by the source boot.wim. The recognised Ghost layout replaces its single LaunchBar entry in `[LaunchApps]` at the original foreground launch point. The standard path without an INI requires the recognised wpeinit script and setup registry values. Keep the shell in the foreground because exiting winpeshl can reboot WinPE. Unknown layouts, encodings, missing prerequisites and existing integrations stop the private build. The direct finished-ISO shortcut keeps the original boot image.

The copied boot image gains the executable, an original INI backup or standard-startup record, two inert account templates, media identity, two fonts and their licence. A matching marker is added to copied installation media. Per-install credentials are rendered only on the WinPE RAM drive when the user continues. All inherited tool files must match their captured hashes. The source ISO stays read-only. The themed catalogue resolves existing shortcuts, including their arguments and valid working folders. Third-party tool windows retain their own interfaces.

Build from this directory with the x64 MSVCRT variant of LLVM MinGW (tested with 20261202, Clang 23.1.7). The resource holds separate premultiplied disc and drive layers. When the logo changes, first install the locked dependencies in `../Studio` and run `node ../Studio/boot-mark.mjs` from this directory.

    windres Brand.rc -O coff -o Brand.o
    clang -Os -Wall -Wextra -Werror -mwindows -municode -static -s SetupPreview.c Brand.o -o PeBackground.exe -lmsimg32 -lgdi32 -luser32 -lshell32 -ladvapi32 -lole32 -luuid -lm

Recompile the embedded asset after native source changes. Place the Fonts directory beside it for desktop checks. The older `Background.c` and RenderChecks exercise the shared ambient renderer only. Fresh1263 booted the exact ISO1250/USB1255 with Secure Boot/TPM, discovered 21 original shortcuts, exercised the live account form and completed installation without the remaining setup questionnaires. Automatic sign-in passed after recovery and an ordinary restart. Legacy1300 separately booted that USB without UEFI/TPM and opened the original CPU-Z at 1024x768; it was not a full legacy installation. See ../TEST-RESULTS.md and ../WINPE-TOOLS.md for evidence and limits.

No Ghost Spectre executable, tool, archive or branding was copied into this program. No third-party shader/image assets were used. The compiler was downloaded/extracted locally; the WSL system package database was not modified.

## Interface checks

The startup picture and the live background share the renderer in `Ambient.h`. From this directory, run `./GenerateStartupArtwork.ps1 -OutputDirectory <new-folder>` with the same MinGW compiler on PATH. Review both full-HD files, then copy only `startup.bmp` and `startup.jpg` into `Artwork`. Keep the disc resource in place. Rebuild the native shell and then the Builder package. The PE shell animates the ribbons and status while launching Setup. This does not add an overlay to Windows dialogs. Native Windows screens can use the still, embedded resources or their own colours. No earlier ISO changes in place.

Desktop preview and check modes never install Windows, execute source tools or
change account/security settings. Full accessible labelling and fresh-install
acceptance remain incomplete. `--handofftest` checks account validation, generated
PC names, XML escaping and Windows password encoding without installing Windows.

The revision uses privately loaded, bundled Manrope Regular and Semibold static
fonts, rounded controls, one persistent icon toolbar and violet accents. The
disc floats above the drive with moving lights. High contrast and reduced motion
remain available. `Fonts/OFL.txt` retains the SIL Open Font License and `Fonts/REVISION.txt`
identifies the upstream googlefonts/manrope source revision. No system fonts are
installed. Native `GetTextFaceW` readback verifies the selected family.

Build from this directory with MinGW-w64, placing the executable and a copy of
the `Fonts` directory together in the output directory:

    PeBackground.exe --handofftest
    PeBackground.exe --selftest
    PeBackground.exe --formtest
    PeBackground.exe --motiontest

`--render <new-home.bmp> <new-account.bmp>` renders 1280x800 views;
`--compact <new-account.bmp>` renders 800x600. Output files must not already
exist. `--selftest` checks transition reversal, zero-time continuity and compact
control bounds. A missing bundled font causes a visible error; a substituted
family causes render verification to fail.

`--formtest` creates hidden native edit controls. It checks blank passwords,
matching entries, differences in case or length, changes to a matched password,
Windows Hello and immediate removal of confirmation when the password is cleared.
Continue is unavailable until both entries match. A blank password is allowed
with Windows Hello off. The handoff validates all fields again before deployment.
The desktop preview validates the form and stops at “Preview complete”.

Empty, unfocused fields show hints even without Windows visual styles.
The PC name example never becomes a value. Leaving the box blank keeps the
existing automatic naming rule. The native typing cursor scales with the form
and follows the Windows blink preference. Ctrl+A selects all text. Clicking
the panel background releases input focus. The preview saves no typed values.

`InputEditing.h` adds consistent Ctrl+A/C/V/X and Ctrl+Backspace handling to
all four edit fields. Password text remains masked, but explicitly copying a
selection puts that selected text on the Windows clipboard as requested.
Temporary password buffers are cleared. Copy retries brief clipboard contention;
failed cut never removes the selection. Word deletion handles whitespace,
punctuation, accented letters and UTF-16 pairs without inserting DEL glyphs.

Switches toggle from their whole 53 or 60 unit row. The preview animates
switch state, row hover, button hover/press
and field hover/focus/typing feedback from their current pose. Text entry itself
is immediate; it does not delay or reveal password characters. Rounded keyboard
focus rings follow button/row corners and remain distinct from pointer feedback.
Transitions read current field values (masked for passwords); they never paint
sample credentials before swapping to native edit controls. No fields are
prefilled when opening a new live preview.

The dock, fields and menu actions share their layout and hit targets in
`SetupViews.h`. The shell scales both the native edit controls and its drawing
coordinates. `SetupSkin.h` supplies original icons and rounded backgrounds
using a reusable bitmap. Preview exports must be opaque. Windows drawing
operations can leave zero alpha on readable text, so set the final alpha bytes
before writing a bitmap and use RGB rather than RGBA for PNG previews.

Use Tab or Shift+Tab to navigate. Left and Right move along the dock. Enter or
Space selects a button. Escape goes back. Power opens a confirmation with
Cancel selected, and holding Enter cannot accept the next action. The desktop
preview keeps power actions, file browsing and deployment inert. Panel transitions fade
through the background to avoid overlapping text, with exponential state-following
that retargets from the current pose. Double buffering prevents erase flashes.
Background drawing stops when minimized/hidden. Windows animation/high-contrast
preferences suppress motion. `--demo` cycles the two views for recording;
`--demo-static` exercises the same layout with reduced motion without changing
host preferences. An optional second argument to either mode writes a new JSON
paint-timing receipt on normal close. Timings measure desktop painting, not
compositor presentation, booted WinPE frame pacing or low-end hardware support.

Desktop captures and compact renders are design evidence only. Native Ghost
setup handoff and automatic sign-in have the installation evidence above. Generic
boot integration, full accessible field/button semantics, physical-device behaviour
and Windows Hello/passkey enrolment remain separate gates.

### Fluid motion refinement

`Motion.h` uses exact critically damped motion, retaining velocity when an action
reverses. Hover, focus, switches and button-pressure feedback share this treatment.
Typing remains immediate. Panel opacity has a smooth start/finish without drawing
outgoing and incoming text over each other. Current values remain masked during
transitions. Tab/Shift+Tab follows visible fields, switches, footer and
toolbar controls. It skips hidden confirmation and disabled Continue.
Opening setup with the keyboard focuses Username. Opening it with a pointer
shows every available hint until a field is selected.

`PreviewSurface.h` retains drawing surfaces until the window size changes and
releases them on exit. The ambient image is cached at 30 updates/second, while
controls can update faster. `FrameClock.h` optionally uses a high-resolution
waitable timer, paced to the display up to 120 Hz for previews and 60 Hz in WinPE.
Input continues to be processed between frames. It changes no global timer or
power policy. Unsupported timer creation/arming retains the WM_TIMER fallback.
Window dragging/resizing uses the fallback during the native modal move loop.

`--motiontest` checks analytic spring response, frame subdivision, reversal,
bounded repeated retargeting, actual pixel preservation, surface reuse, resize
and GDI handle cleanup. `--measure <new.json>` cycles the same pages for 16 seconds
and closes itself. `--measure-fallback` forces the legacy timer;
`--measure-static` exercises reduced motion. Receipts include drawing durations
and paint-start intervals. They measure desktop paint work, not physical display
presentation or booted WinPE performance. Reduced motion suppresses continuous
painting while preserving input feedback; hidden/minimized windows stop drawing.
