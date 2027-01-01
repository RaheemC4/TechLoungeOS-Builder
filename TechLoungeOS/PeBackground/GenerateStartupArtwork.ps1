param(
    [string]$Compiler='x86_64-w64-mingw32-clang.exe',
    [string]$OutputDirectory=(Join-Path $PSScriptRoot 'Artwork')
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$folder=[IO.Directory]::CreateDirectory($OutputDirectory).FullName
$bitmap=Join-Path $folder 'startup.bmp'
$photo=Join-Path $folder 'startup.jpg'
if((Test-Path -LiteralPath $bitmap) -or (Test-Path -LiteralPath $photo)){
    throw 'Generate into an empty output folder and review the artwork before replacing it.'
}
# Render with the actual native code to keep setup and its still fallback in sync.
$temp=[IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N')))).FullName
$renderer=Join-Path $temp 'render.exe'
$frame=Join-Path $temp 'first-frame.bmp'
try {
    & $Compiler -O2 -DRW=1920 -DRH=1080 -municode -static (Join-Path $PSScriptRoot 'RenderChecks.c') -o $renderer -lm
    if($LASTEXITCODE){throw 'Failed to compile startup artwork renderer.'}
    & $renderer $temp --still
    if($LASTEXITCODE){throw 'Failed to render the startup frame.'}
    $source=[Drawing.Bitmap]::new($frame)
    try {
        $rgb=$source.Clone([Drawing.Rectangle]::new(0,0,1920,1080),[Drawing.Imaging.PixelFormat]::Format24bppRgb)
        try {
            $rgb.Save($bitmap,[Drawing.Imaging.ImageFormat]::Bmp)
            $codec=[Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
            $options=[Drawing.Imaging.EncoderParameters]::new(1)
            try {
                $options.Param[0]=[Drawing.Imaging.EncoderParameter]::new([Drawing.Imaging.Encoder]::Quality,100L)
                $rgb.Save($photo,$codec,$options)
            } finally { $options.Dispose() }
        } finally { $rgb.Dispose() }
    } finally { $source.Dispose() }
} finally {
    foreach($file in $renderer,$frame){[IO.File]::Delete($file)}
    [IO.Directory]::Delete($temp,$false)
}
