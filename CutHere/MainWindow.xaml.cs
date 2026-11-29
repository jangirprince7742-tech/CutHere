using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using CutHere.Models;
using CutHere.Services;

namespace CutHere;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<MediaClip> _clips = [];
    private readonly ThumbnailService _thumbnailService = new();
    private readonly DispatcherTimer _autosaveTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private string? _projectPath;
    private string? _subtitlePath;
    private string? _voiceOverPath;
    private CancellationTokenSource? _exportCancellation;
    private static string AutosavePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CutHere", "autosave.cuthere");

    public MainWindow()
    {
        InitializeComponent();
        TimelineGrid.ItemsSource = _clips;
        _autosaveTimer.Tick += AutosaveTimer_Tick;
        _autosaveTimer.Start();
        Loaded += MainWindow_Loaded;
        Closed += (_, _) => _autosaveTimer.Stop();
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(AutosavePath)) return;
        if (MessageBox.Show(this, "A local autosaved session was found. Recover it?", "Recover autosave", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            LoadProjectFile(AutosavePath, isAutosave: true);
    }

    private void AutosaveTimer_Tick(object? sender, EventArgs e)
    {
        if (_clips.Count == 0) return;
        try
        {
            CommitTimelineEdits();
            Directory.CreateDirectory(Path.GetDirectoryName(AutosavePath)!);
            File.WriteAllText(AutosavePath, JsonSerializer.Serialize(CreateProjectDocument(), new JsonSerializerOptions { WriteIndented = true }));
            StatusLabel.Text = "Autosaved locally · " + DateTime.Now.ToString("HH:mm");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            StatusLabel.Text = "Autosave unavailable: " + ex.Message;
        }
    }

    private void ImportMedia_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Import video or audio", Multiselect = true,
            Filter = "Media files|*.mp4;*.mov;*.m4v;*.avi;*.mkv;*.wmv;*.mp3;*.wav;*.m4a;*.aac;*.wma|All files|*.*" };
        if (dialog.ShowDialog(this) == true) AddMediaFiles(dialog.FileNames);
    }

    private void AddMediaFiles(IEnumerable<string> paths)
    {
        var added = 0;
        foreach (var path in paths.Where(File.Exists))
        {
            if (_clips.Any(c => string.Equals(c.SourcePath, path, StringComparison.OrdinalIgnoreCase))) continue;
            var extension = Path.GetExtension(path).ToLowerInvariant();
            var isAudio = extension is ".mp3" or ".wav" or ".m4a" or ".aac" or ".wma" or ".flac" or ".ogg";
            var clip = new MediaClip { Index = _clips.Count + 1, DisplayName = Path.GetFileName(path), SourcePath = path, MediaType = isAudio ? "Audio" : "Video" };
            _clips.Add(clip);
            if (!isAudio) _ = LoadThumbnailAsync(clip);
            added++;
        }
        StatusLabel.Text = added == 0 ? "No new supported files were added." : $"Imported {added} media file(s).";
        if (TimelineGrid.SelectedItem is null && _clips.Count > 0) TimelineGrid.SelectedIndex = 0;
    }

    private async Task LoadThumbnailAsync(MediaClip clip)
    {
        var thumbnail = await _thumbnailService.CreateAsync(clip.SourcePath, Math.Max(0, clip.StartSeconds + 1));
        if (thumbnail is null || !IsLoaded) return;
        clip.ThumbnailPath = thumbnail;
        TimelineGrid.Items.Refresh();
    }

    private void ImportSubtitles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Import subtitle file", Filter = "SubRip subtitles|*.srt" };
        if (dialog.ShowDialog(this) != true) return;
        _subtitlePath = dialog.FileName;
        UpdateAssetsLabel();
        StatusLabel.Text = "Subtitle track selected: " + Path.GetFileName(_subtitlePath);
    }

    private void ImportVoiceOver_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Import voice-over audio", Filter = "Audio files|*.wav;*.mp3;*.m4a;*.aac;*.ogg;*.flac|All files|*.*" };
        if (dialog.ShowDialog(this) != true) return;
        _voiceOverPath = dialog.FileName;
        UpdateAssetsLabel();
        StatusLabel.Text = "Voice-over selected: " + Path.GetFileName(_voiceOverPath);
    }

    private void UpdateAssetsLabel() => AssetsLabel.Text = $"Subtitles: {(_subtitlePath is null ? "none" : Path.GetFileName(_subtitlePath))} · Voice-over: {(_voiceOverPath is null ? "none" : Path.GetFileName(_voiceOverPath))}";

    private void ApplyTemplate_Click(object sender, RoutedEventArgs e)
    {
        var index = Math.Clamp(TemplateBox.SelectedIndex, 0, 2);
        AspectRatioBox.SelectedIndex = index;
        ResolutionBox.SelectedIndex = 1;
        foreach (var clip in _clips)
        {
            clip.TransitionType = "Fade";
            clip.TransitionDuration = 0.35;
            if (string.IsNullOrWhiteSpace(clip.OverlayText)) clip.OverlayFontSize = 48;
        }
        TimelineGrid.Items.Refresh();
        StatusLabel.Text = $"Applied {((ComboBoxItem)TemplateBox.SelectedItem).Content} template defaults. Edit clip titles and effects as needed.";
    }

    private void TimelineGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TimelineGrid.SelectedItem is not MediaClip clip) return;
        SelectedClipLabel.Text = clip.DisplayName;
        PreviewHint.Visibility = Visibility.Visible;
        PreviewPlayer.Stop();
        try
        {
            PreviewPlayer.Source = new Uri(clip.SourcePath, UriKind.Absolute);
            PreviewPlayer.Play();
            PreviewHint.Visibility = Visibility.Collapsed;
            StatusLabel.Text = $"Previewing {clip.DisplayName}";
        }
        catch (Exception ex) { StatusLabel.Text = $"Could not preview this file: {ex.Message}"; }
    }

    private void PreviewPlayer_MediaOpened(object sender, RoutedEventArgs e)
    {
        if (!PreviewPlayer.NaturalDuration.HasTimeSpan || TimelineGrid.SelectedItem is not MediaClip clip) return;
        clip.DurationText = PreviewPlayer.NaturalDuration.TimeSpan.ToString(@"mm\:ss");
        if (clip.EndSeconds <= 0) clip.EndSeconds = PreviewPlayer.NaturalDuration.TimeSpan.TotalSeconds;
        TimelineGrid.Items.Refresh();
        DurationLabel.Text = clip.DurationText;
    }

    private void PreviewPlayer_MediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        PreviewHint.Visibility = Visibility.Visible;
        StatusLabel.Text = $"Preview unavailable: {e.ErrorException?.Message ?? "unsupported media format"}";
    }

    private void Play_Click(object sender, RoutedEventArgs e) => PreviewPlayer.Play();
    private void Pause_Click(object sender, RoutedEventArgs e) => PreviewPlayer.Pause();

    private void SplitClip_Click(object sender, RoutedEventArgs e)
    {
        if (TimelineGrid.SelectedItem is not MediaClip clip || !PreviewPlayer.NaturalDuration.HasTimeSpan)
        { StatusLabel.Text = "Select a video clip and wait for preview to load before splitting."; return; }
        CommitTimelineEdits();
        var splitAt = PreviewPlayer.Position.TotalSeconds;
        var start = clip.StartSeconds;
        var end = clip.EndSeconds > 0 ? clip.EndSeconds : PreviewPlayer.NaturalDuration.TimeSpan.TotalSeconds;
        if (splitAt <= start + 0.05 || splitAt >= end - 0.05)
        { StatusLabel.Text = "Move the playhead inside the selected clip to split it."; return; }
        var index = _clips.IndexOf(clip);
        var right = new MediaClip
        {
            DisplayName = clip.DisplayName + " (split)", SourcePath = clip.SourcePath, MediaType = clip.MediaType,
            StartSeconds = splitAt, EndSeconds = end, RotationDegrees = clip.RotationDegrees,
            CropX = clip.CropX, CropY = clip.CropY, CropWidth = clip.CropWidth, CropHeight = clip.CropHeight,
            DurationText = clip.DurationText, ThumbnailPath = clip.ThumbnailPath, OverlayText = clip.OverlayText,
            OverlayFontSize = clip.OverlayFontSize, TransitionType = clip.TransitionType, TransitionDuration = clip.TransitionDuration
        };
        clip.EndSeconds = splitAt;
        _clips.Insert(index + 1, right); RefreshIndexes(); TimelineGrid.SelectedItem = right;
        StatusLabel.Text = $"Split at {splitAt:0.00}s. Both segments remain editable.";
    }

    private void RemoveClip_Click(object sender, RoutedEventArgs e)
    {
        if (TimelineGrid.SelectedItem is not MediaClip clip) return;
        var index = _clips.IndexOf(clip);
        _clips.Remove(clip); RefreshIndexes(); PreviewPlayer.Stop(); PreviewPlayer.Source = null;
        PreviewHint.Visibility = Visibility.Visible; SelectedClipLabel.Text = "No clip selected";
        TimelineGrid.SelectedIndex = Math.Min(index, _clips.Count - 1);
        StatusLabel.Text = "Clip removed from the project (source file was not deleted).";
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e) => MoveSelected(-1);
    private void MoveDown_Click(object sender, RoutedEventArgs e) => MoveSelected(1);
    private void MoveSelected(int offset)
    {
        if (TimelineGrid.SelectedItem is not MediaClip clip) return;
        var oldIndex = _clips.IndexOf(clip); var newIndex = oldIndex + offset;
        if (newIndex < 0 || newIndex >= _clips.Count) return;
        _clips.Move(oldIndex, newIndex); RefreshIndexes(); TimelineGrid.SelectedItem = clip;
    }

    private void RefreshIndexes()
    {
        for (var i = 0; i < _clips.Count; i++) _clips[i].Index = i + 1;
        TimelineGrid.Items.Refresh();
    }

    private void NewProject_Click(object sender, RoutedEventArgs e)
    {
        if (_clips.Count > 0 && MessageBox.Show(this, "Start a new project? Unsaved changes will be lost.", "New project", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _clips.Clear(); _projectPath = null; _subtitlePath = null; _voiceOverPath = null; UpdateAssetsLabel();
        PreviewPlayer.Stop(); PreviewPlayer.Source = null; PreviewHint.Visibility = Visibility.Visible;
        SelectedClipLabel.Text = "No clip selected"; DurationLabel.Text = "00:00"; StatusLabel.Text = "New project ready.";
    }

    private void OpenProject_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Open CutHere project", Filter = "CutHere project|*.cuthere|JSON file|*.json" };
        if (dialog.ShowDialog(this) == true) LoadProjectFile(dialog.FileName, isAutosave: false);
    }

    private void LoadProjectFile(string path, bool isAutosave)
    {
        try
        {
            var document = JsonSerializer.Deserialize<ProjectDocument>(File.ReadAllText(path)) ?? throw new InvalidDataException("The project file is empty or invalid.");
            _clips.Clear();
            var savedClips = document.Clips.Count > 0 ? document.Clips : document.MediaFiles.Select(file => new ProjectClip { SourcePath = file }).ToList();
            foreach (var item in savedClips.Where(item => File.Exists(item.SourcePath)))
            {
                var extension = Path.GetExtension(item.SourcePath).ToLowerInvariant();
                var isAudio = extension is ".mp3" or ".wav" or ".m4a" or ".aac" or ".wma" or ".flac" or ".ogg";
                var clip = new MediaClip
                {
                    Index = _clips.Count + 1, DisplayName = Path.GetFileName(item.SourcePath), SourcePath = item.SourcePath,
                    MediaType = isAudio ? "Audio" : "Video", StartSeconds = item.StartSeconds, EndSeconds = item.EndSeconds,
                    RotationDegrees = item.RotationDegrees, CropX = item.CropX, CropY = item.CropY, CropWidth = item.CropWidth, CropHeight = item.CropHeight,
                    OverlayText = item.OverlayText, OverlayFontSize = item.OverlayFontSize, TransitionType = item.TransitionType, TransitionDuration = item.TransitionDuration
                };
                _clips.Add(clip); if (!isAudio) _ = LoadThumbnailAsync(clip);
            }
            _projectPath = isAutosave ? null : path;
            _subtitlePath = File.Exists(document.SubtitlePath) ? document.SubtitlePath : null;
            _voiceOverPath = File.Exists(document.VoiceOverPath) ? document.VoiceOverPath : null;
            AspectRatioBox.SelectedIndex = Math.Clamp(document.AspectRatioIndex, 0, 2);
            ResolutionBox.SelectedIndex = Math.Clamp(document.ResolutionIndex, 0, 1);
            UpdateAssetsLabel();
            StatusLabel.Text = isAutosave ? $"Recovered autosave · {_clips.Count} media clip(s)" : $"Opened {Path.GetFileName(path)} · {_clips.Count} media file(s) available";
            if (_clips.Count > 0) TimelineGrid.SelectedIndex = 0;
        }
        catch (Exception ex) { MessageBox.Show(this, $"Could not open project: {ex.Message}", "Open project", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private ProjectDocument CreateProjectDocument()
    {
        return new ProjectDocument
        {
            MediaFiles = _clips.Select(c => c.SourcePath).ToList(),
            Clips = _clips.Select(c => new ProjectClip
            {
                SourcePath = c.SourcePath, StartSeconds = c.StartSeconds, EndSeconds = c.EndSeconds, RotationDegrees = c.RotationDegrees,
                CropX = c.CropX, CropY = c.CropY, CropWidth = c.CropWidth, CropHeight = c.CropHeight,
                OverlayText = c.OverlayText, OverlayFontSize = c.OverlayFontSize, TransitionType = c.TransitionType, TransitionDuration = c.TransitionDuration
            }).ToList(),
            AspectRatioIndex = Math.Max(0, AspectRatioBox.SelectedIndex), ResolutionIndex = Math.Max(0, ResolutionBox.SelectedIndex),
            SubtitlePath = _subtitlePath, VoiceOverPath = _voiceOverPath
        };
    }

    private void SaveProject_Click(object sender, RoutedEventArgs e) => SaveProject(saveAs: false);
    private void SaveProjectAs_Click(object sender, RoutedEventArgs e) => SaveProject(saveAs: true);
    private void SaveProject(bool saveAs)
    {
        if (saveAs || string.IsNullOrWhiteSpace(_projectPath))
        {
            var dialog = new SaveFileDialog { Title = "Save CutHere project", Filter = "CutHere project|*.cuthere", DefaultExt = ".cuthere", FileName = "Untitled.cuthere" };
            if (dialog.ShowDialog(this) != true) return;
            _projectPath = dialog.FileName;
        }
        CommitTimelineEdits();
        try
        {
            File.WriteAllText(_projectPath!, JsonSerializer.Serialize(CreateProjectDocument(), new JsonSerializerOptions { WriteIndented = true }));
            if (File.Exists(AutosavePath)) File.Delete(AutosavePath);
            StatusLabel.Text = $"Saved project: {Path.GetFileName(_projectPath)}";
        }
        catch (Exception ex) { MessageBox.Show(this, $"Could not save project: {ex.Message}", "Save project", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (_exportCancellation is not null) return;
        if (_clips.Count == 0) { MessageBox.Show(this, "Import at least one video or audio file before exporting.", "Export MP4", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        CommitTimelineEdits();
        var dialog = new SaveFileDialog { Title = "Export MP4 video", Filter = "MP4 video|*.mp4", DefaultExt = ".mp4", AddExtension = true, FileName = "CutHere-Export.mp4", OverwritePrompt = true };
        if (dialog.ShowDialog(this) != true) return;
        var (width, height) = GetOutputSize();
        var sources = _clips.Select(c => new ExportClip(c.SourcePath, c.StartSeconds, c.EndSeconds, c.RotationDegrees, c.CropX, c.CropY, c.CropWidth, c.CropHeight,
            c.OverlayText, c.OverlayFontSize, c.TransitionType, c.TransitionDuration)).ToArray();
        _exportCancellation = new CancellationTokenSource(); ExportButton.IsEnabled = false; CancelExportButton.IsEnabled = true;
        ExportProgress.Value = 0; ExportProgress.Visibility = Visibility.Visible;
        var progress = new Progress<double>(value => { ExportProgress.Value = value; StatusLabel.Text = $"Exporting MP4 · {value:0}%"; });
        try
        {
            await new FfmpegExporter().ExportAsync(sources, dialog.FileName, width, height, progress, _exportCancellation.Token, _subtitlePath, _voiceOverPath);
            StatusLabel.Text = $"Export complete: {dialog.FileName}";
            MessageBox.Show(this, $"Your MP4 was exported successfully:\n{dialog.FileName}", "Export complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException) { StatusLabel.Text = "Export cancelled."; }
        catch (Exception ex)
        {
            StatusLabel.Text = "Export failed.";
            MessageBox.Show(this, $"Could not export MP4.\n\n{ex.Message}\n\nInstall FFmpeg and FFprobe, or place ffmpeg.exe and ffprobe.exe in the app folder (or its tools folder), then try again.", "Export failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { _exportCancellation.Dispose(); _exportCancellation = null; ExportButton.IsEnabled = true; CancelExportButton.IsEnabled = false; }
    }

    private void CommitTimelineEdits() { TimelineGrid.CommitEdit(DataGridEditingUnit.Cell, true); TimelineGrid.CommitEdit(DataGridEditingUnit.Row, true); }
    private (int Width, int Height) GetOutputSize()
    {
        var resolution = ResolutionBox.SelectedIndex == 0 ? 720 : 1080;
        return AspectRatioBox.SelectedIndex switch { 1 => (resolution, resolution), 2 => (resolution * 16 / 9, resolution), _ => (resolution * 9 / 16, resolution) };
    }
    private void CancelExport_Click(object sender, RoutedEventArgs e) => _exportCancellation?.Cancel();
    private void Window_PreviewDragOver(object sender, DragEventArgs e) { e.Handled = true; e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; }
    private void Window_Drop(object sender, DragEventArgs e) { if (e.Data.GetData(DataFormats.FileDrop) is string[] files) AddMediaFiles(files); }
}
