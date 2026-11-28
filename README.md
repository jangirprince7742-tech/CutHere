# CutHere

CutHere is a native Windows short-video editor starter built with C# and WPF (.NET 8).

## Current milestone

- Import common video and audio files with a file picker or drag-and-drop.
- Preview selected media using WPF's built-in media player (format support depends on Windows codecs).
- Reorder and remove imported clips in the starter timeline list.
- Split the selected clip at the preview playhead; both resulting sections remain independently editable.
- View cached video thumbnails in the media timeline.
- Set per-clip trim start/end, rotation, and normalized crop rectangle values (X/Y/width/height in the 0..1 source-frame range).
- Save and reopen `.cuthere` projects; older project files remain supported.
- Choose 9:16, 1:1, or 16:9 canvas and 720p/1080p output.
- Export MP4 using FFmpeg with trim, crop, rotation, fit-and-pad, and timeline ordering.
- See export progress and cancel an active export.

## FFmpeg setup

CutHere looks for `ffmpeg.exe` and `ffprobe.exe` beside the application executable, in an adjacent `tools` folder, or on `PATH`. The application does not currently bundle FFmpeg. Install a Windows FFmpeg build that includes both executables, and ensure its licensing terms fit your distribution. The output uses H.264 video and AAC audio in an MP4 container.

## Current limitations

This is an early MVP, not a finished video editor. Crop is currently set using normalized numeric crop controls rather than a drag-to-select overlay. Thumbnails are generated for video files only when FFmpeg is installed. There is no graphical multi-track timeline, transitions, text/title overlays, templates, autosave, subtitles, voice-over, or GPU-accelerated encoding. Preview format support may differ from FFmpeg export support.

## Requirements

- Windows 10 or 11
- .NET 8 SDK (Visual Studio 2022 with the .NET desktop development workload also works)
- FFmpeg and FFprobe for export and FFmpeg for thumbnails

## Run

```powershell
dotnet run --project .\CutHere\CutHere.csproj
```

Build using Windows Developer PowerShell:

```powershell
dotnet build .\CutHere\CutHere.csproj
```

Project files store source media paths and edits, not copies of media. Keep source files in place or re-import them if moved.
