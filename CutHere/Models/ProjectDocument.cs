namespace CutHere.Models;

public sealed class ProjectDocument
{
    public int SchemaVersion { get; set; } = 4;
    // Retained for compatibility with projects created by the first MVP.
    public List<string> MediaFiles { get; set; } = [];
    public List<ProjectClip> Clips { get; set; } = [];
    public int AspectRatioIndex { get; set; }
    public int ResolutionIndex { get; set; } = 1;
}

public sealed class ProjectClip
{
    public string SourcePath { get; set; } = string.Empty;
    public double StartSeconds { get; set; }
    public double EndSeconds { get; set; }
    public int RotationDegrees { get; set; }
    public double CropX { get; set; }
    public double CropY { get; set; }
    public double CropWidth { get; set; } = 1;
    public double CropHeight { get; set; } = 1;
    public string OverlayText { get; set; } = string.Empty;
    public int OverlayFontSize { get; set; } = 48;
    public string TransitionType { get; set; } = "None";
    public double TransitionDuration { get; set; } = 0.5;
}
