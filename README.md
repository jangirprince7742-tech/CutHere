# CutHere

CutHere is a native Windows short-video editor starter built with C# and WPF (.NET 8).

## Current milestone

- Import common video and audio files with a file picker or drag-and-drop; preview selected media.
- Reorder/remove clips, split a clip at the preview playhead, and see cached video thumbnails.
- Edit trim, rotation, normalized crop, per-clip title text/font size, and transition type/duration in the timeline grid.
- Save/reopen `.cuthere` projects; older project files remain supported.
- Export MP4 at 720p/1080p in 9:16, 1:1, or 16:9 using FFmpeg; export supports crop, rotation, titles, and fade effects.
- See export progress and cancel an active export.

## Titles and transitions

Titles are rendered near the lower center of each clip using FFmpeg `drawtext`, white text, and a semi-transparent dark box. Text is stored in a temporary UTF-8 file during export. Windows Arial is used when available. Set title text in the clip's `Title overlay` cell and font size in `Font`.

Set `Transition (None/Fade)` to `Fade` and adjust `Fade sec`. The current fade effect fades the clip video and audio in from black/silence and out to black/silence. It is not a cross-dissolve between adjacent clips.

## FFmpeg setup

CutHere looks for `ffmpeg.exe` and `ffprobe.exe` beside the application executable, in an adjacent `tools` folder, or on `PATH`. The application does not currently bundle FFmpeg. Use an FFmpeg build with `drawtext` support for titles; check its licensing terms before distributing it.

## Limitations

This is an early MVP, not a finished video editor. Crop uses normalized numeric controls, not a drag-to-select overlay. Titles and transitions are per clip; graphical multi-track editing, cross-dissolves, transitions beyond fade-to/from-black, templates, autosave, subtitles, voice-over, and GPU-accelerated encoding are not included. Thumbnails require FFmpeg.

## Requirements and run

- Windows 10 or 11
- .NET 8 SDK (Visual Studio 2022 with the .NET desktop development workload also works)
- FFmpeg/FFprobe for export; FFmpeg for thumbnails

```powershell
dotnet run --project .\CutHere\CutHere.csproj
```

Build using Windows Developer PowerShell:

```powershell
dotnet build .\CutHere\CutHere.csproj
```

Project files store original media paths and edits, not copies of media. Keep source files in place or re-import them if moved.
