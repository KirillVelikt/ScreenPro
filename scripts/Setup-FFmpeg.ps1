$ErrorActionPreference = "Stop"

$target = Split-Path -Parent $MyInvocation.MyCommand.Path
$tempRoot = Join-Path $env:TEMP ("ScreenPro-FFmpeg-" + [Guid]::NewGuid().ToString("N"))
$archive = Join-Path $tempRoot "ffmpeg-release-essentials.zip"
$downloadUrl = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip"
$hashUrl = "$downloadUrl.sha256"

try {
    New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null
    Write-Host "Downloading FFmpeg essentials..." -ForegroundColor Cyan
    Invoke-WebRequest -Uri $downloadUrl -OutFile $archive -UseBasicParsing

    Write-Host "Verifying archive checksum..." -ForegroundColor Cyan
    $hashText = (Invoke-WebRequest -Uri $hashUrl -UseBasicParsing).Content
    $match = [regex]::Match($hashText, "(?i)\b[0-9a-f]{64}\b")
    if (-not $match.Success) { throw "Could not read the SHA-256 checksum from the download provider." }
    $actualHash = (Get-FileHash -Path $archive -Algorithm SHA256).Hash
    if ($actualHash -ne $match.Value.ToUpperInvariant()) {
        throw "FFmpeg archive checksum mismatch. The downloaded file was not installed."
    }

    Write-Host "Extracting FFmpeg tools..." -ForegroundColor Cyan
    $extract = Join-Path $tempRoot "extracted"
    Expand-Archive -Path $archive -DestinationPath $extract -Force
    $ffmpeg = Get-ChildItem -Path $extract -Filter "ffmpeg.exe" -File -Recurse | Select-Object -First 1
    $ffprobe = Get-ChildItem -Path $extract -Filter "ffprobe.exe" -File -Recurse | Select-Object -First 1
    if (-not $ffmpeg -or -not $ffprobe) { throw "The archive does not contain ffmpeg.exe and ffprobe.exe." }

    Copy-Item $ffmpeg.FullName (Join-Path $target "ffmpeg.exe") -Force
    Copy-Item $ffprobe.FullName (Join-Path $target "ffprobe.exe") -Force
    Write-Host "FFmpeg and ffprobe installed beside ScreenPro." -ForegroundColor Green
    Write-Host "You can now start ScreenPro.exe."
}
finally {
    if (Test-Path $tempRoot) { Remove-Item $tempRoot -Recurse -Force -ErrorAction SilentlyContinue }
}
