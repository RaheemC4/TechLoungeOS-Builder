; Windows normally locks a running EXE. Use NSIS's temporary uninstall
; process so the WPF screen can remove the original files and exit cleanly.
Unicode true
RequestExecutionLevel user
SilentInstall silent
SilentUnInstall silent
SetCompressor zlib
Name "TechLoungeOS Builder"
OutFile "${Out}\MakeRemoval.exe"
Icon "..\Builder\Assets\TechLoungeOS-Builder-v3.ico"
UninstallIcon "..\Builder\Assets\TechLoungeOS-Builder-v3.ico"

Section
  WriteUninstaller "$EXEDIR\Uninstall.exe"
  IfErrors 0 +2
  SetErrorLevel 1
SectionEnd

Section "Uninstall"
  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  File "/oname=Removal.exe" "${Panel}"
  ExecWait '"$PLUGINSDIR\Removal.exe" --uninstall' $0
  IfErrors 0 +2
  SetErrorLevel 1
SectionEnd
