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
    public string OverlayText { get; set; } = string.Empty;
    public int OverlayFontSize { get; set; } = 48;
    // Supported values: None, Fade. Fade transitions fade to/from black at clip boundaries.
    public string TransitionType { get; set; } = "None";
    public double TransitionDuration { get; set; } = 0.5;
}
