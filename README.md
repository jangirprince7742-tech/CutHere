# CutHere

CutHere is a native Windows short-video editor starter built with C# and WPF (.NET 8).

## Current milestone

- Import and preview common video/audio files; reorder, remove, and split clips at the preview playhead.
- View cached thumbnails and edit trim, rotation, normalized crop, per-clip title, and fade effects.
- Apply starter project templates for vertical social, square post, and landscape output.
- Recover a local autosave snapshot after restarting; manual save writes a `.cuthere` project.
- Import an SRT subtitle track and a voice-over audio file. Export muxes subtitles as an MP4 `mov_text` track and mixes voice-over with clip audio.
- Export MP4 at 720p/1080p in 9:16, 1:1, or 16:9 with progress/cancellation.

## Templates

The three starter templates set the canvas ratio and 1080p output and apply a short fade default to clips. They are editable starting points, not preset graphics or a full template marketplace.

## Autosave

Every minute, CutHere writes a recovery snapshot to `%LOCALAPPDATA%\\CutHere\\autosave.cuthere`. On next launch it offers to recover it. The snapshot references original media and assets by path; it does not duplicate those files. Manual project save clears the recovery snapshot.

## Subtitles and voice-over

Import an `.srt` file to mux it as a soft subtitle stream (`mov_text`) in the exported MP4. Subtitle cue times should already correspond to the final timeline. Import one audio file as a voice-over; it starts at the beginning and is mixed with the clip audio. This MVP does not provide waveform editing, recording, cue authoring, or per-clip voice-over placement.

## FFmpeg setup

CutHere looks for `ffmpeg.exe` and `ffprobe.exe` beside the application executable, in an adjacent `tools` folder, or on `PATH`. Use an FFmpeg build with `drawtext` support for titles. The app does not bundle FFmpeg; check FFmpeg licensing terms before redistribution.

## Requirements and run

- Windows 10 or 11
- .NET 8 SDK (Visual Studio 2022 with the .NET desktop development workload also works)
- FFmpeg/FFprobe for export; FFmpeg for thumbnails

```powershell
dotnet run --project .\\CutHere\\CutHere.csproj
dotnet build .\\CutHere\\CutHere.csproj
```

Projects store media paths and edits, not copies of source assets. Keep the original media, subtitle, and voice-over files in place or relink them after moving.

## Current limitations

This is an early MVP. Crop uses numeric normalized controls, transitions are fade-to/from-black (not cross-dissolves), and templates are simple presets. Autosave is a single local recovery snapshot. Subtitle timing is not adjusted automatically if trims or clip order change. Voice-over playback/edit controls are not provided.
