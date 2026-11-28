using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using CutHere.Models;
using CutHere.Services;

namespace CutHere;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<MediaClip> _clips = [];
    private string? _projectPath;
    private CancellationTokenSource? _exportCancellation;

    public MainWindow()
    {
        InitializeComponent();
        TimelineGrid.ItemsSource = _clips;
    }

    private void ImportMedia_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import video or audio",
            Multiselect = true,
            Filter = "Media files|*.mp4;*.mov;*.m4v;*.avi;*.mkv;*.wmv;*.mp3;*.wav;*.m4a;*.aac;*.wma|All files|*.*"
        };
        if (dialog.ShowDialog(this) == true)
            AddMediaFiles(dialog.FileNames);
    }

    private void AddMediaFiles(IEnumerable<string> paths)
    {
        var added = 0;
        foreach (var path in paths.Where(File.Exists))
        {
            if (_clips.Any(c => string.Equals(c.SourcePath, path, StringComparison.OrdinalIgnoreCase)))
                continue;
            var extension = Path.GetExtension(path).ToLowerInvariant();
            var isAudio = extension is ".mp3" or ".wav" or ".m4a" or ".aac" or ".wma" or ".flac" or ".ogg";
            _clips.Add(new MediaClip
            {
                Index = _clips.Count + 1,
                DisplayName = Path.GetFileName(path),
                SourcePath = path,
                MediaType = isAudio ? "Audio" : "Video"
            });
            added++;
        }
        StatusLabel.Text = added == 0 ? "No new supported files were added." : $"Imported {added} media file(s).";
        if (TimelineGrid.SelectedItem is null && _clips.Count > 0)
            TimelineGrid.SelectedIndex = 0;
    }

    private void TimelineGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TimelineGrid.SelectedItem is not MediaClip clip)
            return;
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
        catch (Exception ex)
        {
            StatusLabel.Text = $"Could not preview this file: {ex.Message}";
        }
    }

    private void PreviewPlayer_MediaOpened(object sender, RoutedEventArgs e)
    {
        if (PreviewPlayer.NaturalDuration.HasTimeSpan && TimelineGrid.SelectedItem is MediaClip clip)
        {
            clip.DurationText = PreviewPlayer.NaturalDuration.TimeSpan.ToString(@"mm\:ss");
            if (clip.EndSeconds <= 0)
                clip.EndSeconds = PreviewPlayer.NaturalDuration.TimeSpan.TotalSeconds;
            TimelineGrid.Items.Refresh();
            DurationLabel.Text = clip.DurationText;
        }
    }

    private void PreviewPlayer_MediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        PreviewHint.Visibility = Visibility.Visible;
        StatusLabel.Text = $"Preview unavailable: {e.ErrorException?.Message ?? "unsupported media format"}";
    }

    private void Play_Click(object sender, RoutedEventArgs e) => PreviewPlayer.Play();
    private void Pause_Click(object sender, RoutedEventArgs e) => PreviewPlayer.Pause();

    private void RemoveClip_Click(object sender, RoutedEventArgs e)
    {
        if (TimelineGrid.SelectedItem is not MediaClip clip)
            return;
        var index = _clips.IndexOf(clip);
        _clips.Remove(clip);
        RefreshIndexes();
        PreviewPlayer.Stop();
        PreviewPlayer.Source = null;
        PreviewHint.Visibility = Visibility.Visible;
        SelectedClipLabel.Text = "No clip selected";
        TimelineGrid.SelectedIndex = Math.Min(index, _clips.Count - 1);
        StatusLabel.Text = "Clip removed from the project (source file was not deleted).";
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e) => MoveSelected(-1);
    private void MoveDown_Click(object sender, RoutedEventArgs e) => MoveSelected(1);

    private void MoveSelected(int offset)
    {
        if (TimelineGrid.SelectedItem is not MediaClip clip)
            return;
        var oldIndex = _clips.IndexOf(clip);
        var newIndex = oldIndex + offset;
        if (newIndex < 0 || newIndex >= _clips.Count)
            return;
        _clips.Move(oldIndex, newIndex);
        RefreshIndexes();
        TimelineGrid.SelectedItem = clip;
    }

    private void RefreshIndexes()
    {
        for (var i = 0; i < _clips.Count; i++)
            _clips[i].Index = i + 1;
        TimelineGrid.Items.Refresh();
    }

    private void NewProject_Click(object sender, RoutedEventArgs e)
    {
        if (_clips.Count > 0 && MessageBox.Show(this, "Start a new project? Unsaved changes will be lost.", "New project",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        _clips.Clear();
        _projectPath = null;
        PreviewPlayer.Stop();
        PreviewPlayer.Source = null;
        PreviewHint.Visibility = Visibility.Visible;
        SelectedClipLabel.Text = "No clip selected";
        DurationLabel.Text = "00:00";
        StatusLabel.Text = "New project ready.";
    }

    private void OpenProject_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Open CutHere project", Filter = "CutHere project|*.cuthere|JSON file|*.json" };
        if (dialog.ShowDialog(this) != true)
            return;
        try
        {
            var document = JsonSerializer.Deserialize<ProjectDocument>(File.ReadAllText(dialog.FileName));
            if (document is null)
                throw new InvalidDataException("The project file is empty or invalid.");
            _clips.Clear();
            var savedClips = document.Clips.Count > 0
                ? document.Clips
                : document.MediaFiles.Select(path => new ProjectClip { SourcePath = path }).ToList();
            foreach (var item in savedClips.Where(item => File.Exists(item.SourcePath)))
            {
                var extension = Path.GetExtension(item.SourcePath).ToLowerInvariant();
                var isAudio = extension is ".mp3" or ".wav" or ".m4a" or ".aac" or ".wma" or ".flac" or ".ogg";
                _clips.Add(new MediaClip
                {
                    Index = _clips.Count + 1,
                    DisplayName = Path.GetFileName(item.SourcePath),
                    SourcePath = item.SourcePath,
                    MediaType = isAudio ? "Audio" : "Video",
                    StartSeconds = item.StartSeconds,
                    EndSeconds = item.EndSeconds,
                    RotationDegrees = item.RotationDegrees
                });
            }
            _projectPath = dialog.FileName;
            AspectRatioBox.SelectedIndex = Math.Clamp(document.AspectRatioIndex, 0, 2);
            ResolutionBox.SelectedIndex = Math.Clamp(document.ResolutionIndex, 0, 1);
            StatusLabel.Text = $"Opened {Path.GetFileName(_projectPath)} · {_clips.Count} media file(s) available";
            if (_clips.Count > 0)
                TimelineGrid.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not open project: {ex.Message}", "Open project", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SaveProject_Click(object sender, RoutedEventArgs e) => SaveProject(saveAs: false);
    private void SaveProjectAs_Click(object sender, RoutedEventArgs e) => SaveProject(saveAs: true);

    private void SaveProject(bool saveAs)
    {
        if (saveAs || string.IsNullOrWhiteSpace(_projectPath))
        {
            var dialog = new SaveFileDialog
            {
                Title = "Save CutHere project",
                Filter = "CutHere project|*.cuthere",
                DefaultExt = ".cuthere",
                FileName = "Untitled.cuthere"
            };
            if (dialog.ShowDialog(this) != true)
                return;
            _projectPath = dialog.FileName;
        }

        TimelineGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        TimelineGrid.CommitEdit(DataGridEditingUnit.Row, true);
        var document = new ProjectDocument
        {
            MediaFiles = _clips.Select(c => c.SourcePath).ToList(),
            Clips = _clips.Select(c => new ProjectClip
            {
                SourcePath = c.SourcePath,
                StartSeconds = c.StartSeconds,
                EndSeconds = c.EndSeconds,
                RotationDegrees = c.RotationDegrees
            }).ToList(),
            AspectRatioIndex = Math.Max(0, AspectRatioBox.SelectedIndex),
            ResolutionIndex = Math.Max(0, ResolutionBox.SelectedIndex)
        };
        try
        {
            File.WriteAllText(_projectPath!, JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true }));
            StatusLabel.Text = $"Saved project: {Path.GetFileName(_projectPath)}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not save project: {ex.Message}", "Save project", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (_exportCancellation is not null)
            return;
        if (_clips.Count == 0)
        {
            MessageBox.Show(this, "Import at least one video or audio file before exporting.", "Export MP4", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        TimelineGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        TimelineGrid.CommitEdit(DataGridEditingUnit.Row, true);
        var dialog = new SaveFileDialog
        {
            Title = "Export MP4 video", Filter = "MP4 video|*.mp4", DefaultExt = ".mp4",
            AddExtension = true, FileName = "CutHere-Export.mp4", OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true)
            return;

        var (width, height) = GetOutputSize();
        var sources = _clips.Select(clip => new ExportClip(clip.SourcePath, clip.StartSeconds, clip.EndSeconds, clip.RotationDegrees)).ToArray();
        _exportCancellation = new CancellationTokenSource();
        ExportButton.IsEnabled = false;
        CancelExportButton.IsEnabled = true;
        ExportProgress.Value = 0;
        ExportProgress.Visibility = Visibility.Visible;
        var progress = new Progress<double>(value =>
        {
            ExportProgress.Value = value;
            StatusLabel.Text = $"Exporting MP4 · {value:0}%";
        });

        try
        {
            var exporter = new FfmpegExporter();
            await exporter.ExportAsync(sources, dialog.FileName, width, height, progress, _exportCancellation.Token);
            StatusLabel.Text = $"Export complete: {dialog.FileName}";
            MessageBox.Show(this, $"Your MP4 was exported successfully:\n{dialog.FileName}", "Export complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            StatusLabel.Text = "Export cancelled.";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "Export failed.";
            MessageBox.Show(this, $"Could not export MP4.\n\n{ex.Message}\n\nInstall FFmpeg and FFprobe, or place ffmpeg.exe and ffprobe.exe in the app folder (or its tools folder), then try again.",
                "Export failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _exportCancellation.Dispose();
            _exportCancellation = null;
            ExportButton.IsEnabled = true;
            CancelExportButton.IsEnabled = false;
        }
    }

    private (int Width, int Height) GetOutputSize()
    {
        var resolution = ResolutionBox.SelectedIndex == 0 ? 720 : 1080;
        return AspectRatioBox.SelectedIndex switch
        {
            1 => (resolution, resolution),
            2 => (resolution * 16 / 9, resolution),
            _ => (resolution * 9 / 16, resolution)
        };
    }

    private void CancelExport_Click(object sender, RoutedEventArgs e) => _exportCancellation?.Cancel();

    private void Window_PreviewDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
            AddMediaFiles(files);
    }
}
