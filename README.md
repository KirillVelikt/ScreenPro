# ScreenPro

A Windows screen recorder with a clean light interface.

## Features
- Full desktop capture using FFmpeg (gdigrab).
- Configurable 24 / 30 / 60 FPS and encoding quality.
- Optional DirectShow microphone input.
- Output folder settings and recording library.
- Self-contained Windows x64 build via GitHub Actions.

## Requirements
- Windows 10/11 x64.
- FFmpeg: put `ffmpeg.exe` beside ScreenPro.exe or add it to PATH.
- .NET 8 SDK for local development.

## Build
```powershell
dotnet restore ScreenPro.sln
dotnet publish src/ScreenPro/ScreenPro.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

Microphone device names can be listed with:
```powershell
ffmpeg -list_devices true -f dshow -i dummy
```

The first release targets reliable full-desktop capture. Region/window capture and system-audio loopback are planned follow-ups.

## Release
Push a tag such as `v0.1.0` to build a ZIP and publish a GitHub Release.

## License
MIT
