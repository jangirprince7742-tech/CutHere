namespace CutHere.Models;

public sealed class MediaClip
{
    public int Index { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string SourcePath { get; set; } = string.Empty;
    public string MediaType { get; set; } = "Video";
    public string DurationText { get; set; } = "—";
}
