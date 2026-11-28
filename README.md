# CutHere

CutHere is a native Windows short-video editor starter built with C# and WPF (.NET 8).

## Current starter milestone

- Import common video and audio files with a file picker or drag-and-drop.
- Preview the selected media using WPF's built-in media player (format support depends on Windows codecs).
- Reorder and remove imported clips in the starter timeline list.
- Save and reopen `.cuthere` project files; project files store source paths, not copies of media.
- Choose a target canvas preset (9:16, 1:1, 16:9) and resolution (720p/1080p).

## Not implemented yet

This is the initial app shell, not a finished video editor. Trimming, multi-track editing, text/title overlays, transitions, beat markers, templates, autosave, subtitles, voice-over, and FFmpeg MP4 rendering are follow-up milestones. The Export MP4 button currently reports that rendering is not available yet; it does not create an output file.

## Requirements

- Windows 10 or 11
- .NET 8 SDK (Visual Studio 2022 with the .NET desktop development workload also works)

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

A `.cuthere` file is JSON containing the schema version, media source paths, canvas preset, and resolution choice. Keep the original media files in place; moving them will require re-importing them in a future relinking workflow.
