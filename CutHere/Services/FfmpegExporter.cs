using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CutHere.Services;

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

    public async Task ExportAsync(
        IReadOnlyList<string> sourceFiles,
        string outputPath,
        int width,
        int height,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        if (sourceFiles.Count == 0)
            throw new InvalidOperationException("Import at least one video or audio file before exporting.");
        if (File.Exists(outputPath))
            throw new IOException("The selected output file already exists. Choose another name or remove the existing file.");

        var media = new List<MediaInfo>();
        foreach (var source in sourceFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(source))
                throw new FileNotFoundException("A source media file could not be found.", source);
            media.Add(await ProbeAsync(source, cancellationToken));
        }

        var totalDuration = media.Sum(item => item.Duration.TotalSeconds);
        if (totalDuration <= 0)
            throw new InvalidDataException("Could not determine the duration of the selected media.");

        var outputDirectory = Path.GetDirectoryName(Path.GetFullPath(outputPath))!;
        Directory.CreateDirectory(outputDirectory);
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
                var segmentDuration = item.Duration.TotalSeconds;
                var args = BuildSegmentArguments(item, segment, width, height);
                var startSeconds = completedSeconds;
                await RunFfmpegAsync(args, segmentDuration, time =>
                {
                    var percent = (startSeconds + Math.Min(time, segmentDuration)) / totalDuration * 95d;
                    progress?.Report(Math.Clamp(percent, 0, 95));
                }, cancellationToken);
                completedSeconds += segmentDuration;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var concatFile = Path.Combine(tempDirectory, "concat-list.txt");
            await File.WriteAllLinesAsync(concatFile, segments.Select(path => "file '" + EscapeConcatPath(path) + "'"), cancellationToken);
            var concatArgs = new List<string>
            {
                "-hide_banner", "-y", "-f", "concat", "-safe", "0", "-i", concatFile,
                "-c", "copy", "-movflags", "+faststart", outputPath
            };
            await RunFfmpegAsync(concatArgs, 0, _ => { }, cancellationToken);
            progress?.Report(100);
        }
        catch
        {
            TryDelete(outputPath);
            throw;
        }
        finally
        {
            TryDeleteDirectory(tempDirectory);
        }
    }

    private static List<string> BuildSegmentArguments(MediaInfo media, string output, int width, int height)
    {
        var args = new List<string> { "-hide_banner", "-y", "-i", media.Path };
        if (!media.HasVideo)
        {
            args.AddRange(["-f", "lavfi", "-i", $"color=c=black:s={width}x{height}:r=30"]);
            args.AddRange(["-map", "1:v:0", "-map", "0:a:0"]);
        }
        else if (media.HasAudio)
        {
            args.AddRange(["-map", "0:v:0", "-map", "0:a:0"]);
        }
        else
        {
            args.AddRange(["-f", "lavfi", "-t", FormatSeconds(media.Duration.TotalSeconds), "-i", "anullsrc=channel_layout=stereo:sample_rate=48000"]);
            args.AddRange(["-map", "0:v:0", "-map", "1:a:0"]);
        }

        if (media.HasVideo)
            args.AddRange(["-vf", $"scale={width}:{height}:force_original_aspect_ratio=decrease,pad={width}:{height}:(ow-iw)/2:(oh-ih)/2,setsar=1"]);

        args.AddRange([
            "-t", FormatSeconds(media.Duration.TotalSeconds), "-r", "30",
            "-c:v", "libx264", "-preset", "veryfast", "-crf", "23", "-pix_fmt", "yuv420p",
            "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2",
            "-shortest", "-movflags", "+faststart", output
        ]);
        return args;
    }

    private async Task<MediaInfo> ProbeAsync(string path, CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "-v", "error", "-show_entries", "format=duration:stream=codec_type", "-of", "json", path
        };
        var result = await RunProcessAsync(_ffprobe, args, captureOutput: true, cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidDataException($"FFprobe could not read '{Path.GetFileName(path)}'. {result.Error.Trim()}");

        using var document = JsonDocument.Parse(result.Output);
        var root = document.RootElement;
        var duration = root.TryGetProperty("format", out var format) &&
                       format.TryGetProperty("duration", out var durationElement) &&
                       double.TryParse(durationElement.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            ? TimeSpan.FromSeconds(seconds)
            : TimeSpan.Zero;
        var hasVideo = false;
        var hasAudio = false;
        if (root.TryGetProperty("streams", out var streams))
        {
            foreach (var stream in streams.EnumerateArray())
            {
                if (!stream.TryGetProperty("codec_type", out var type))
                    continue;
                hasVideo |= type.GetString() == "video";
                hasAudio |= type.GetString() == "audio";
            }
        }

        if (duration <= TimeSpan.Zero || (!hasVideo && !hasAudio))
            throw new InvalidDataException($"'{Path.GetFileName(path)}' has no supported audio/video stream or a readable duration.");
        return new MediaInfo(path, duration, hasVideo, hasAudio);
    }

    private async Task RunFfmpegAsync(IReadOnlyList<string> arguments, double duration, Action<double> onTime, CancellationToken cancellationToken)
    {
        var args = new List<string>(arguments);
        var outputPath = args[^1];
        args.RemoveAt(args.Count - 1);
        args.AddRange(["-progress", "pipe:1", "-nostats", outputPath]);

        var startInfo = CreateStartInfo(_ffmpeg, args);
        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        if (!process.Start())
            throw new InvalidOperationException("Could not start FFmpeg.");
        using var registration = cancellationToken.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        });
        var stderrTask = process.StandardError.ReadToEndAsync();
        while (await process.StandardOutput.ReadLineAsync(cancellationToken) is { } line)
        {
            var match = ProgressTime.Match(line);
            if (match.Success && duration > 0 && long.TryParse(match.Groups[1].Value, out var microseconds))
                onTime(microseconds / 1_000_000d);
        }
        await process.WaitForExitAsync(cancellationToken);
        var error = await stderrTask;
        cancellationToken.ThrowIfCancellationRequested();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"FFmpeg export failed (code {process.ExitCode}).\n{Tail(error, 1800)}");
    }

    private static async Task<ProcessResult> RunProcessAsync(string executable, IReadOnlyList<string> arguments, bool captureOutput, CancellationToken cancellationToken)
    {
        var startInfo = CreateStartInfo(executable, arguments);
        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
            throw new InvalidOperationException($"Could not start {Path.GetFileName(executable)}.");
        using var registration = cancellationToken.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        });
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync(cancellationToken);
        var output = await outputTask;
        var error = await errorTask;
        cancellationToken.ThrowIfCancellationRequested();
        return new ProcessResult(process.ExitCode, captureOutput ? output : string.Empty, error);
    }

    private static ProcessStartInfo CreateStartInfo(string executable, IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);
        return info;
    }

    private static string ResolveExecutable(string fileName, string commandName)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, fileName),
            Path.Combine(AppContext.BaseDirectory, "tools", fileName)
        };
        return candidates.FirstOrDefault(File.Exists) ?? commandName;
    }

    private static string FormatSeconds(double seconds) => seconds.ToString("0.###", CultureInfo.InvariantCulture);
    private static string EscapeConcatPath(string path) => path.Replace("'", "'\\''", StringComparison.Ordinal);
    private static string Tail(string value, int length) => value.Length <= length ? value : value[^length..];

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed record MediaInfo(string Path, TimeSpan Duration, bool HasVideo, bool HasAudio);
    private sealed record ProcessResult(int ExitCode, string Output, string Error);
}
