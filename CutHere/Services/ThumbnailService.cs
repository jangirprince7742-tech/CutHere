using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace CutHere.Services;

public sealed class ThumbnailService
{
    private readonly string _ffmpeg;

    public ThumbnailService()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe"),
            Path.Combine(AppContext.BaseDirectory, "tools", "ffmpeg.exe")
        };
        _ffmpeg = candidates.FirstOrDefault(File.Exists) ?? "ffmpeg";
    }

    public async Task<string?> CreateAsync(string sourcePath, double timeSeconds, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(sourcePath))
            return null;
        var cacheDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CutHere", "Thumbnails");
        Directory.CreateDirectory(cacheDirectory);
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sourcePath + "|" + File.GetLastWriteTimeUtc(sourcePath).Ticks + "|" + timeSeconds.ToString("0.0"))));
        var thumbnail = Path.Combine(cacheDirectory, key + ".jpg");
        if (File.Exists(thumbnail))
            return thumbnail;

        var startInfo = new ProcessStartInfo(_ffmpeg)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in new[] { "-hide_banner", "-loglevel", "error", "-y", "-ss", Math.Max(0, timeSeconds).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture), "-i", sourcePath, "-frames:v", "1", "-vf", "scale=160:90:force_original_aspect_ratio=decrease,pad=160:90:(ow-iw)/2:(oh-ih)/2", "-q:v", "4", thumbnail })
            startInfo.ArgumentList.Add(argument);

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
                return null;
            var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            _ = await errorTask;
            return process.ExitCode == 0 && File.Exists(thumbnail) ? thumbnail : null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
