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
}
