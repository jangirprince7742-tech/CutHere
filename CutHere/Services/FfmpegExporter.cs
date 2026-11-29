using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CutHere.Services;

public sealed record ExportClip(string SourcePath, double StartSeconds, double EndSeconds, int RotationDegrees,
    double CropX = 0, double CropY = 0, double CropWidth = 1, double CropHeight = 1,
    string OverlayText = "", int OverlayFontSize = 48, string TransitionType = "None", double TransitionDuration = 0.5);

public sealed class FfmpegExporter
{
    private static readonly Regex ProgressTime = new(@"^out_time_(?:us|ms)=(\d+)$", RegexOptions.Compiled);
    private readonly string _ffmpeg;
    private readonly string _ffprobe;

    public FfmpegExporter()
    {
        _ffmpeg = ResolveExecutable("ffmpeg.exe", "ffmpeg");
        _ffprobe = ResolveExecutable("ffprobe.exe", "ffprobe");
    }

    public async Task ExportAsync(IReadOnlyList<ExportClip> sourceClips, string outputPath, int width, int height,
        IProgress<double>? progress, CancellationToken cancellationToken, string? subtitlePath = null, string? voiceOverPath = null)
    {
        if (sourceClips.Count == 0) throw new InvalidOperationException("Import at least one video or audio file before exporting.");
        if (File.Exists(outputPath)) throw new IOException("The selected output file already exists. Choose another name or remove the existing file.");
        if (subtitlePath is not null && !File.Exists(subtitlePath)) throw new FileNotFoundException("Subtitle file not found.", subtitlePath);
        if (voiceOverPath is not null && !File.Exists(voiceOverPath)) throw new FileNotFoundException("Voice-over file not found.", voiceOverPath);

        var media = new List<MediaInfo>();
        foreach (var clip in sourceClips)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(clip.SourcePath)) throw new FileNotFoundException("A source media file could not be found.", clip.SourcePath);
            var probed = await ProbeAsync(clip.SourcePath, cancellationToken);
            var start = Math.Max(0, clip.StartSeconds);
            var end = clip.EndSeconds <= 0 ? probed.Duration.TotalSeconds : Math.Min(clip.EndSeconds, probed.Duration.TotalSeconds);
            if (!double.IsFinite(start) || !double.IsFinite(end) || start >= end)
                throw new InvalidDataException($"Invalid trim range for '{Path.GetFileName(clip.SourcePath)}'.");
            ValidateCrop(clip);
            if (!double.IsFinite(clip.TransitionDuration) || clip.TransitionDuration < 0) throw new InvalidDataException("Transition duration must be non-negative.");
            media.Add(probed with
            {
                StartSeconds = start, Duration = TimeSpan.FromSeconds(end - start), RotationDegrees = NormalizeRotation(clip.RotationDegrees),
                CropX = clip.CropX, CropY = clip.CropY, CropWidth = clip.CropWidth, CropHeight = clip.CropHeight,
                OverlayText = clip.OverlayText ?? string.Empty, OverlayFontSize = Math.Clamp(clip.OverlayFontSize, 12, 160),
                TransitionType = clip.TransitionType.Equals("Fade", StringComparison.OrdinalIgnoreCase) ? "Fade" : "None",
                TransitionDuration = clip.TransitionDuration
            });
        }

        var totalDuration = media.Sum(item => item.Duration.TotalSeconds);
        var tempDirectory = Path.Combine(Path.GetTempPath(), "CutHere-Export-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        try
        {
            var completedSeconds = 0d;
            var segments = new List<string>();
            for (var index = 0; index < media.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var item = media[index];
                var segment = Path.Combine(tempDirectory, $"segment-{index:D5}.mp4");
                segments.Add(segment);
                var duration = item.Duration.TotalSeconds;
                var textFile = string.IsNullOrWhiteSpace(item.OverlayText) ? null : Path.Combine(tempDirectory, $"title-{index:D5}.txt");
                if (textFile is not null) await File.WriteAllTextAsync(textFile, item.OverlayText, new System.Text.UTF8Encoding(false), cancellationToken);
                var offset = completedSeconds;
                await RunFfmpegAsync(BuildSegmentArguments(item, segment, width, height, textFile), duration,
                    time => progress?.Report(Math.Clamp((offset + Math.Min(time, duration)) / totalDuration * 88d, 0, 88)), cancellationToken);
                completedSeconds += duration;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var concatFile = Path.Combine(tempDirectory, "concat-list.txt");
            await File.WriteAllLinesAsync(concatFile, segments.Select(path => "file '" + EscapeConcatPath(path) + "'"), cancellationToken);
            var joinedPath = subtitlePath is null && voiceOverPath is null ? outputPath : Path.Combine(tempDirectory, "joined.mp4");
            await RunFfmpegAsync(["-hide_banner", "-y", "-f", "concat", "-safe", "0", "-i", concatFile,
                "-c", "copy", "-movflags", "+faststart", joinedPath], 0, _ => { }, cancellationToken);

            if (joinedPath != outputPath)
                await MuxAssetsAsync(joinedPath, outputPath, subtitlePath, voiceOverPath, cancellationToken);
            progress?.Report(100);
        }
        catch
        {
            TryDelete(outputPath);
            throw;
        }
        finally { TryDeleteDirectory(tempDirectory); }
    }

    private async Task MuxAssetsAsync(string videoPath, string outputPath, string? subtitlePath, string? voiceOverPath, CancellationToken cancellationToken)
    {
        var args = new List<string> { "-hide_banner", "-y", "-i", videoPath };
        var voiceIndex = -1;
        var subtitleIndex = -1;
        if (voiceOverPath is not null) { voiceIndex = 1; args.AddRange(["-i", voiceOverPath]); }
        if (subtitlePath is not null) { subtitleIndex = voiceOverPath is null ? 1 : 2; args.AddRange(["-i", subtitlePath]); }
        args.AddRange(["-map", "0:v:0"]);
        if (voiceIndex >= 0)
        {
            args.AddRange(["-filter_complex", $"[0:a:0][{voiceIndex}:a:0]amix=inputs=2:duration=first:dropout_transition=2[aout]", "-map", "[aout]"]);
        }
        else args.AddRange(["-map", "0:a:0"]);
        if (subtitleIndex >= 0) args.AddRange(["-map", $"{subtitleIndex}:s:0"]);
        args.AddRange(["-c:v", "copy", "-c:a", "aac", "-b:a", "192k"]);
        if (subtitleIndex >= 0) args.AddRange(["-c:s", "mov_text"]);
        args.AddRange(["-movflags", "+faststart", outputPath]);
        await RunFfmpegAsync(args, 0, _ => { }, cancellationToken);
    }

    private static List<string> BuildSegmentArguments(MediaInfo media, string output, int width, int height, string? textFile)
    {
        var args = new List<string> { "-hide_banner", "-y", "-i", media.Path, "-ss", FormatSeconds(media.StartSeconds) };
        if (!media.HasVideo)
        {
            args.AddRange(["-f", "lavfi", "-i", $"color=c=black:s={width}x{height}:r=30"]);
            args.AddRange(["-map", "1:v:0", "-map", "0:a:0"]);
        }
        else if (media.HasAudio) args.AddRange(["-map", "0:v:0", "-map", "0:a:0"]);
        else
        {
            args.AddRange(["-f", "lavfi", "-t", FormatSeconds(media.Duration.TotalSeconds), "-i", "anullsrc=channel_layout=stereo:sample_rate=48000"]);
            args.AddRange(["-map", "0:v:0", "-map", "1:a:0"]);
        }
        var filters = new List<string>();
        if (media.HasVideo)
        {
            if (media.CropWidth < 0.999999 || media.CropHeight < 0.999999 || media.CropX > 0 || media.CropY > 0)
                filters.Add($"crop=iw*{FormatSeconds(media.CropWidth)}:ih*{FormatSeconds(media.CropHeight)}:iw*{FormatSeconds(media.CropX)}:ih*{FormatSeconds(media.CropY)}");
            filters.AddRange(media.RotationDegrees switch { 90 => ["transpose=clock"], 180 => ["hflip", "vflip"], 270 => ["transpose=cclock"], _ => [] });
            filters.Add($"scale={width}:{height}:force_original_aspect_ratio=decrease");
            filters.Add($"pad={width}:{height}:(ow-iw)/2:(oh-ih)/2"); filters.Add("setsar=1");
        }
        if (textFile is not null)
        {
            var font = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", "arial.ttf");
            var fontOption = File.Exists(font) ? $"fontfile='{EscapeFilterPath(font)}':" : string.Empty;
            filters.Add($"drawtext={fontOption}textfile='{EscapeFilterPath(textFile)}':fontcolor=white:fontsize={media.OverlayFontSize}:x=(w-text_w)/2:y=h*0.78:box=1:boxcolor=black@0.55:boxborderw=16:fix_bounds=1");
        }
        var fade = media.TransitionType == "Fade" ? Math.Min(media.TransitionDuration, media.Duration.TotalSeconds / 2) : 0;
        if (fade > 0) { filters.Add($"fade=t=in:st=0:d={FormatSeconds(fade)}"); filters.Add($"fade=t=out:st={FormatSeconds(Math.Max(0, media.Duration.TotalSeconds - fade))}:d={FormatSeconds(fade)}"); }
        if (filters.Count > 0) args.AddRange(["-vf", string.Join(',', filters)]);
        if (media.HasAudio && fade > 0) args.AddRange(["-af", $"afade=t=in:st=0:d={FormatSeconds(fade)},afade=t=out:st={FormatSeconds(Math.Max(0, media.Duration.TotalSeconds - fade))}:d={FormatSeconds(fade)}"]);
        args.AddRange(["-t", FormatSeconds(media.Duration.TotalSeconds), "-r", "30", "-c:v", "libx264", "-preset", "veryfast", "-crf", "23", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2", "-shortest", "-movflags", "+faststart", output]);
        return args;
    }

    private async Task<MediaInfo> ProbeAsync(string path, CancellationToken cancellationToken)
    {
        var result = await RunProcessAsync(_ffprobe, ["-v", "error", "-show_entries", "format=duration:stream=codec_type", "-of", "json", path], cancellationToken);
        if (result.ExitCode != 0) throw new InvalidDataException($"FFprobe could not read '{Path.GetFileName(path)}'. {result.Error.Trim()}");
        using var document = JsonDocument.Parse(result.Output);
        var root = document.RootElement;
        var duration = root.TryGetProperty("format", out var format) && format.TryGetProperty("duration", out var value) && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) ? TimeSpan.FromSeconds(seconds) : TimeSpan.Zero;
        var hasVideo = false; var hasAudio = false;
        if (root.TryGetProperty("streams", out var streams)) foreach (var stream in streams.EnumerateArray()) if (stream.TryGetProperty("codec_type", out var type)) { hasVideo |= type.GetString() == "video"; hasAudio |= type.GetString() == "audio"; }
        if (duration <= TimeSpan.Zero || (!hasVideo && !hasAudio)) throw new InvalidDataException($"'{Path.GetFileName(path)}' has no supported audio/video stream or readable duration.");
        return new MediaInfo(path, duration, hasVideo, hasAudio, 0, 0, 0, 0, 1, 1, "", 48, "None", 0.5);
    }

    private async Task RunFfmpegAsync(IReadOnlyList<string> arguments, double duration, Action<double> onTime, CancellationToken cancellationToken)
    {
        var args = new List<string>(arguments); var outputPath = args[^1]; args.RemoveAt(args.Count - 1); args.AddRange(["-progress", "pipe:1", "-nostats", outputPath]);
        using var process = new Process { StartInfo = CreateStartInfo(_ffmpeg, args), EnableRaisingEvents = true };
        if (!process.Start()) throw new InvalidOperationException("Could not start FFmpeg.");
        using var registration = cancellationToken.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } });
        var stderrTask = process.StandardError.ReadToEndAsync();
        while (await process.StandardOutput.ReadLineAsync(cancellationToken) is { } line) { var match = ProgressTime.Match(line); if (match.Success && duration > 0 && long.TryParse(match.Groups[1].Value, out var us)) onTime(us / 1_000_000d); }
        await process.WaitForExitAsync(cancellationToken); var error = await stderrTask; cancellationToken.ThrowIfCancellationRequested();
        if (process.ExitCode != 0) throw new InvalidOperationException($"FFmpeg export failed (code {process.ExitCode}).\n{Tail(error, 1800)}");
    }

    private static async Task<ProcessResult> RunProcessAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        using var process = new Process { StartInfo = CreateStartInfo(executable, arguments) };
        if (!process.Start()) throw new InvalidOperationException($"Could not start {Path.GetFileName(executable)}.");
        using var registration = cancellationToken.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } });
        var outputTask = process.StandardOutput.ReadToEndAsync(); var errorTask = process.StandardError.ReadToEndAsync(); await process.WaitForExitAsync(cancellationToken);
        var output = await outputTask; var error = await errorTask; cancellationToken.ThrowIfCancellationRequested(); return new ProcessResult(process.ExitCode, output, error);
    }

    private static ProcessStartInfo CreateStartInfo(string executable, IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument); return info;
    }
    private static string ResolveExecutable(string fileName, string commandName) { var candidates = new[] { Path.Combine(AppContext.BaseDirectory, fileName), Path.Combine(AppContext.BaseDirectory, "tools", fileName) }; return candidates.FirstOrDefault(File.Exists) ?? commandName; }
    private static void ValidateCrop(ExportClip c) { if (!double.IsFinite(c.CropX) || !double.IsFinite(c.CropY) || !double.IsFinite(c.CropWidth) || !double.IsFinite(c.CropHeight) || c.CropX < 0 || c.CropY < 0 || c.CropWidth <= 0 || c.CropHeight <= 0 || c.CropX + c.CropWidth > 1.000001 || c.CropY + c.CropHeight > 1.000001) throw new InvalidDataException($"Crop values for '{Path.GetFileName(c.SourcePath)}' must stay within the 0..1 source-frame bounds."); }
    private static int NormalizeRotation(int degrees) { var value = ((degrees % 360) + 360) % 360; if (value is not (0 or 90 or 180 or 270)) throw new InvalidDataException("Rotation must be 0, 90, 180, or 270 degrees."); return value; }
    private static string EscapeFilterPath(string path) => path.Replace('\\', '/').Replace(":", "\\:", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal);
    private static string FormatSeconds(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    private static string EscapeConcatPath(string path) => path.Replace("'", "'\\''", StringComparison.Ordinal);
    private static string Tail(string value, int length) => value.Length <= length ? value : value[^length..];
    private static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    private static void TryDeleteDirectory(string path) { try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    private sealed record MediaInfo(string Path, TimeSpan Duration, bool HasVideo, bool HasAudio, double StartSeconds, int RotationDegrees, double CropX, double CropY, double CropWidth, double CropHeight, string OverlayText, int OverlayFontSize, string TransitionType, double TransitionDuration);
    private sealed record ProcessResult(int ExitCode, string Output, string Error);
}
