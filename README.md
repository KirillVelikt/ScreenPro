# ScreenPro Studio

ScreenPro is a Windows desktop screen recorder with a built-in starter video editor.

## Recording
- Full desktop capture to MP4 using FFmpeg (gdigrab).
- Configurable 24 / 30 / 60 FPS and encoding quality.
- Optional DirectShow microphone input.
- Output folder settings and recording library.

## Video editor
- Import several MP4, MOV, MKV, AVI or WebM clips.
- Arrange the clip order on a video timeline.
- Preview a selected source clip.
- Set an in-point and out-point (seconds) for each clip.
- Add a looping background-music bed and adjust its level.\n- Add a separate voice-over track and adjust its level.
- Add a title overlay over the opening seconds.
- Export a normalized 1920×1080, 30 FPS MP4 (H.264 video + AAC audio).
- Save and reopen a `.screenpro` project. Source media remains at its original file paths.

The editor currently uses one linear video track, one looping music bed and one voice-over track, both mixed with the source audio. It is an initial nonlinear editor: clip transitions, multiple overlapping video layers, subtitles, keyframes and advanced effects are not included yet.

## Requirements
- Windows 10/11 x64.
- .NET 8 is included in the self-contained Windows build.
- `ffmpeg.exe` and `ffprobe.exe` are required for recording and editing.

### FFmpeg setup
1. Extract the ScreenPro package to a normal folder (not inside a ZIP).
2. Right-click `Setup-FFmpeg.ps1` and choose **Run with PowerShell**, or run it from PowerShell.
3. The script downloads the FFmpeg Essentials ZIP from [gyan.dev](https://www.gyan.dev/ffmpeg/builds/), verifies its SHA-256 checksum, and copies `ffmpeg.exe` and `ffprobe.exe` beside ScreenPro.
4. Start `ScreenPro.exe`.

The FFmpeg Essentials build is a third-party GPLv3 build. ScreenPro does not bundle it; the setup script retrieves it directly from its publisher. Review the [FFmpeg build page](https://www.gyan.dev/ffmpeg/builds/) and its licensing notes.

## Build from source
```powershell
dotnet restore ScreenPro.sln
dotnet publish src/ScreenPro/ScreenPro.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

## License
ScreenPro application source: MIT. FFmpeg is a separate third-party component with its own license.
