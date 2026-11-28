# CutHere

CutHere is a native Windows short-video editor starter built with C# and WPF (.NET 8).

## Current milestone

- Import common video and audio files with a file picker or drag-and-drop.
- Preview selected media using WPF's built-in media player (format support depends on Windows codecs).
- Reorder and remove imported clips in the starter timeline list.
- Edit per-clip trim start/end values in seconds (End `0` means source end) and rotation (0°, 90°, 180°, 270°).
- Save and reopen `.cuthere` project files; project files store source paths and clip edit settings, not copies of media. Projects from the initial MVP remain supported.
- Choose a target canvas preset (9:16, 1:1, 16:9) and resolution (720p/1080p).
- Export MP4 using FFmpeg: clips are encoded in timeline order, trimmed, rotated, scaled to fit the chosen canvas with black padding, and joined. Audio-only items are rendered over a black background; silent video receives a silent audio track for reliable joining.
- See export progress and cancel an active export.

## FFmpeg setup

CutHere looks for `ffmpeg.exe` and `ffprobe.exe` beside the application executable, in an adjacent `tools` folder, or on `PATH`. The application does not currently bundle FFmpeg. Install a Windows FFmpeg build that includes both executables, and ensure its licensing terms fit your distribution. The output uses H.264 video and AAC audio in an MP4 container.

## Current limitations

This is an early MVP, not a finished video editor. The timeline is a media list with editable trim and rotation values, not a graphical multi-track timeline. Crop controls/thumbnails, split, transitions, text/title overlays, beat markers, templates, autosave, subtitles, voice-over, and GPU-accelerated encoding are not implemented yet. Aspect-ratio changes use fit-and-pad rather than crop. Preview format support may differ from FFmpeg export support.

## Requirements

- Windows 10 or 11
- .NET 8 SDK (Visual Studio 2022 with the .NET desktop development workload also works)
- FFmpeg and FFprobe for MP4 export

## Run

From the repository root:

```powershell
dotnet run --project .\CutHere\CutHere.csproj
```

Open `CutHere.sln` in Visual Studio, or build from a Windows Developer PowerShell:

```powershell
dotnet build .\CutHere\CutHere.csproj
```

## Project format

A `.cuthere` file is JSON containing a schema version, media source paths, clip trim/rotation values, canvas preset, and resolution choice. Keep the original media files in place; moving them will require re-importing them in a future relinking workflow.
