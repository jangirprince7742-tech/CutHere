namespace CutHere.Models;

public sealed class ProjectDocument
{
    public int SchemaVersion { get; set; } = 1;
    public List<string> MediaFiles { get; set; } = [];
    public int AspectRatioIndex { get; set; }
    public int ResolutionIndex { get; set; } = 1;
}
