# TechLoungeOS Builder identity

The v3 Builder icon shows a violet disc over the drive. The ICO contains 17 sizes from 16 to 256 pixels. Sizes below 64 pixels use the simplified contours in `TechLoungeOS-Builder-v3-small.svg` so the centre hole and rim remain legible at taskbar sizes. Larger frames use `TechLoungeOS-Builder-v3.svg`. The download animation uses `DownloadDisc.png` for the finished disc.

The earlier icon files below remain as the unchanged installed-Windows helper inputs; updating the Builder's branding does not rebuild the tested first-login payload merely to change its icon.

## Earlier helper identity

The approved icon is setup-window refinement A, selected on 22 October 2026, with ice-blue colour treatment 1 approved subsequently: a crisp dark setup-window silhouette with ice-blue panes and detail lines, four-pane Windows motif, image-detail lines and ISO lettering. The SVG is the editable vector source; no generated raster artwork, shadow, gradient, slider or floating part remains in the selected icon. The Windows motif identifies the target platform and does not imply Microsoft endorsement.

The 1024px transparent PNG is rendered from the SVG. The ICO contains 16/20/24/32/40/48/64/128/256 pixel frames. The executable and WPF window embed the ICO; the header uses the PNG. Create-Shortcut.ps1 uses the executable's icon for the current-user Start menu link. Windows controls search indexing and pinned-icon caching.
