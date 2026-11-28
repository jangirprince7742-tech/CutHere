namespace CutHere.Models;

public sealed class MediaClip
{
    public int Index { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string SourcePath { get; set; } = string.Empty;
    public string MediaType { get; set; } = "Video";
    public string DurationText { get; set; } = "—";
    public double StartSeconds { get; set; }
    // Zero means use the source media's full duration.
    public double EndSeconds { get; set; }
    public int RotationDegrees { get; set; }
    // Crop is stored as normalized source-frame fractions (0..1).
    public double CropX { get; set; }
    public double CropY { get; set; }
    public double CropWidth { get; set; } = 1;
    public double CropHeight { get; set; } = 1;
    public string? ThumbnailPath { get; set; }
}
