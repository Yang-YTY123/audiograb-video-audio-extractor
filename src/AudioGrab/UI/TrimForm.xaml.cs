using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AudioGrab.Controls;
using AudioGrab.Core;
using AudioGrab.Localization;
using WinForms = System.Windows.Forms;

namespace AudioGrab.UI;

public partial class TrimForm : Window
{
    private const double SegmentEndMargin = 0.03;

    private readonly MediaInfo _info;
    private readonly PreviewService _previewService;
    private readonly AppSettings _settings;
    private readonly MediaElement _mediaElement;
    private readonly TrimTimeline _timeline;
    private readonly DispatcherTimer _playTimer;
    private readonly Stack<EditSnapshot> _undoStack = new();
    private readonly Stack<EditSnapshot> _redoStack = new();

    private List<TimeSegment>? _pendingSavedSegments;
    private TrimProject? _project;
    private CancellationTokenSource? _loadCts;
    private string? _tempPreviewPath;
    private EditSnapshot? _pendingDragSnapshot;

    private double _duration;
    private double _playheadSource;
    private double? _waitingForSeekTarget;
    private DateTime _waitingSeekDeadline;
    private int _playingSegmentIndex;
    private bool _previewReady;
    private bool _isPlaying;
    private bool _closed;
    private bool _loadStarted;
    private bool _syncingSelection;
    private LocalizedText? _statusOverride;
    private LocalizedText? _previewMessage = new("Trim.Preview.Preparing");
    private bool _previewMessageIsError;

    public bool Confirmed { get; private set; }
    public List<TimeSegment>? ConfirmedSegments { get; private set; }

    public TrimForm(MediaInfo info, IReadOnlyList<TimeSegment>? segments, PreviewService previewService, AppSettings settings)
    {
        _info = info;
        _previewService = previewService;
        _settings = settings;
        _duration = info.DurationSeconds > 0 ? info.DurationSeconds : 0;
        _pendingSavedSegments = segments?.ToList();

        InitializeComponent();
        Width = Math.Min(Width, System.Windows.SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, System.Windows.SystemParameters.WorkArea.Height);

        _timeline = new TrimTimeline
        {
            Dock = WinForms.DockStyle.Fill
        };
        TimelineHost.Child = _timeline;
        _timeline.SeekSourceRequested += OnTimelineSeekSourceRequested;
        _timeline.SelectionChanged += OnTimelineSelectionChanged;
        _timeline.ProjectChanged += OnTimelineProjectChanged;
        _timeline.HandleDragStarting += OnTimelineHandleDragStarting;
        _timeline.HandleDragCompleted += OnTimelineHandleDragCompleted;

        _mediaElement = new MediaElement
        {
            LoadedBehavior = MediaState.Manual,
            UnloadedBehavior = MediaState.Manual,
            ScrubbingEnabled = true,
            Stretch = Stretch.Uniform,
            Volume = 0,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            VerticalAlignment = System.Windows.VerticalAlignment.Stretch,
            IsHitTestVisible = false
        };
        _mediaElement.MediaOpened += OnMediaOpened;
        _mediaElement.MediaEnded += OnMediaEnded;
        _mediaElement.MediaFailed += OnMediaFailed;
        PreviewHost.Children.Add(_mediaElement);

        _playTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(25)
        };
        _playTimer.Tick += OnPlayTimerTick;

        if (_duration > 0)
        {
            InitializeProjectForDuration();
        }

        Loc.LanguageChanged += OnLanguageChanged;
        ApplyLanguage();
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (_closed)
        {
            return;
        }

        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(ApplyLanguage));
            return;
        }

        ApplyLanguage();
    }

    private void OnLanguageClick(object sender, RoutedEventArgs e)
    {
        _statusOverride = null;
        string language = Loc.Toggle(_settings);
        if (language.Length == 0)
        {
            _statusOverride = Loc.Message("Error.SettingsSaveFailed");
            RefreshStatus();
        }
    }

    private void ApplyLanguage()
    {
        Title = Loc.T("Trim.Title", Path.GetFileName(_info.SourcePath));

        PlayPauseButton.Content = Loc.T(_isPlaying ? "Trim.Button.Pause" : "Trim.Button.Play");
        BackButton.Content = Loc.T("Trim.Button.Back");
        BackButton.ToolTip = Loc.T("Trim.Tooltip.Back");
        ForwardButton.Content = Loc.T("Trim.Button.Forward");
        ForwardButton.ToolTip = Loc.T("Trim.Tooltip.Forward");
        SplitButton.Content = Loc.T("Trim.Button.Split");
        SplitButton.ToolTip = Loc.T("Trim.Tooltip.Split");
        DeleteButton.Content = Loc.T("Trim.Button.Delete");
        DeleteButton.ToolTip = Loc.T("Trim.Tooltip.Delete");
        UndoButton.Content = Loc.T("Trim.Button.Undo");
        UndoButton.ToolTip = Loc.T("Trim.Tooltip.Undo");
        RedoButton.Content = Loc.T("Trim.Button.Redo");
        RedoButton.ToolTip = Loc.T("Trim.Tooltip.Redo");
        ResetButton.Content = Loc.T("Trim.Button.Reset");
        ResetButton.ToolTip = Loc.T("Trim.Tooltip.Reset");

        LanguageButton.Content = Loc.T("Language.Switch");
        LanguageButton.ToolTip = Loc.T("Language.Tooltip");
        CancelButton.Content = Loc.T("Trim.Button.Cancel");
        ConfirmButton.Content = Loc.T("Trim.Button.Confirm");
        TimelineHelpText.Text = Loc.T("Trim.Help.Timeline");
        SegmentsHelpText.Text = Loc.T("Trim.Help.Segments");

        _timeline.ApplyLanguage();
        UpdatePreviewMessage();
        RefreshSegmentsUi();
    }

    private void InitializeProjectForDuration()
    {
        List<TimeSegment>? pending = _pendingSavedSegments;
        _pendingSavedSegments = null;
        _project = TrimProject.Create(_duration, pending);
        _playheadSource = _project.Segments[0].SourceStart;
        _timeline.Project = _project;
        RefreshSegmentsUi(Array.Empty<int>());
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (_loadStarted)
        {
            return;
        }

        _loadStarted = true;
        _loadCts = new CancellationTokenSource();
        CancellationToken cancellationToken = _loadCts.Token;

        try
        {
            PreviewResult result = await _previewService.PrepareAsync(_info.SourcePath, _info, cancellationToken);
            if (_closed || cancellationToken.IsCancellationRequested)
            {
                if (result.IsTemporary)
                {
                    PreviewService.TryDelete(result.Path);
                }

                return;
            }

            if (result.IsTemporary)
            {
                _tempPreviewPath = result.Path;
            }

            SetPreviewMessage(Loc.Message("Trim.Preview.Opening"));

            // Manual mode does not open the file until Play/Resume is called. Open it muted so
            // MediaOpened fires without a burst of audio, then pause immediately in the handler.
            _mediaElement.Volume = 0;
            _mediaElement.Source = new Uri(result.Path, UriKind.Absolute);
            _mediaElement.Play();
        }
        catch (OperationCanceledException)
        {
        }
        catch (PreviewException ex)
        {
            if (!_closed)
            {
                ShowPreviewError(ex.LocalizedMessage);
            }
        }
        catch (Exception ex)
        {
            if (!_closed)
            {
                ShowPreviewError(Loc.Message("Trim.Preview.PrepareFailed", ex.Message));
            }
        }
    }

    private void OnMediaOpened(object sender, RoutedEventArgs e)
    {
        if (_closed)
        {
            return;
        }

        try
        {
            _mediaElement.Pause();
            _mediaElement.Volume = 0.85;
        }
        catch
        {
            // The preview can still be seeked without audio.
        }

        if (_project is null)
        {
            if (_duration <= 0)
            {
                if (!_mediaElement.NaturalDuration.HasTimeSpan ||
                    _mediaElement.NaturalDuration.TimeSpan.TotalSeconds <= 0.01)
                {
                    ShowPreviewError(new LocalizedText("Trim.Preview.DurationUnreadable"));
                    return;
                }

                _duration = _mediaElement.NaturalDuration.TimeSpan.TotalSeconds;
            }

            List<TimeSegment>? pending = _pendingSavedSegments;
            _pendingSavedSegments = null;
            _project = TrimProject.Create(_duration, pending);
            _playheadSource = _project.Segments[0].SourceStart;
            _timeline.Project = _project;
            RefreshSegmentsUi(Array.Empty<int>());
        }

        _previewReady = true;
        SetPreviewMessage(null);

        SeekPreview(_playheadSource);
        UpdateButtons();
    }

    private void OnMediaFailed(object? sender, ExceptionRoutedEventArgs e)
    {
        if (_closed)
        {
            return;
        }

        LocalizedText detail = string.IsNullOrWhiteSpace(e.ErrorException?.Message)
            ? new LocalizedText("Trim.Preview.MediaCannotPlay")
            : LocalizedText.Raw(e.ErrorException!.Message);
        ShowPreviewError(detail);
    }

    private void SetPreviewMessage(LocalizedText? message, bool isError = false)
    {
        _previewMessage = message;
        _previewMessageIsError = isError;
        UpdatePreviewMessage();
    }

    private void UpdatePreviewMessage()
    {
        if (_previewMessage is null)
        {
            PreviewMessageText.Visibility = Visibility.Collapsed;
            PreviewMessageText.Text = string.Empty;
            PreviewMessageText.ToolTip = null;
            return;
        }

        string text = _previewMessage.Resolve();
        PreviewMessageText.Visibility = Visibility.Visible;
        PreviewMessageText.Text = text;
        PreviewMessageText.ToolTip = _previewMessageIsError ? text : null;
    }

    private void ShowPreviewError(LocalizedText message)
    {
        _previewReady = false;
        _isPlaying = false;
        _playTimer.Stop();
        _waitingForSeekTarget = null;

        try
        {
            _mediaElement.Stop();
            _mediaElement.Close();
        }
        catch
        {
            // Ignore teardown failures.
        }

        SetPreviewMessage(
            _project is null
                ? Loc.Message("Trim.Preview.LoadErrorNoDuration", message)
                : Loc.Message("Trim.Preview.LoadErrorCanEdit", message),
            isError: true);
        UpdateButtons();
    }

    private void OnMediaEnded(object sender, RoutedEventArgs e)
    {
        if (_closed || !_isPlaying || _project is null)
        {
            return;
        }

        _isPlaying = false;
        _playTimer.Stop();
        _waitingForSeekTarget = null;
        int index = Math.Clamp(_playingSegmentIndex, 0, _project.Count - 1);
        _playheadSource = Math.Min(_project.Segments[index].SourceEnd, _project.SourceDuration);
        _timeline.PlayheadSourceSeconds = _playheadSource;
        _statusOverride = Loc.Message("Trim.Status.PlaybackEnded");
        UpdateTimeText();
        RefreshStatus();
        UpdateButtons();
    }

    private void OnPlayPauseClick(object sender, RoutedEventArgs e)
    {
        if (!_previewReady || _project is null)
        {
            return;
        }

        if (_isPlaying)
        {
            PausePreview(updatePlayheadFromMedia: true);
            _statusOverride = null;
            RefreshStatus();
        }
        else
        {
            StartPlayback();
        }
    }

    private void StartPlayback()
    {
        if (!_previewReady || _project is null)
        {
            return;
        }

        double start = NormalizePlayStart(_playheadSource, out int segmentIndex);
        _playingSegmentIndex = segmentIndex;
        _playheadSource = start;
        _timeline.PlayheadSourceSeconds = start;
        _waitingForSeekTarget = start;
        _waitingSeekDeadline = DateTime.UtcNow.AddSeconds(1.2);

        try
        {
            _mediaElement.Position = TimeSpan.FromSeconds(start);
        }
        catch
        {
            // Play() below will report a failure through MediaFailed if playback is impossible.
        }

        _isPlaying = true;
        _statusOverride = null;

        try
        {
            _mediaElement.Play();
        }
        catch (Exception ex)
        {
            _isPlaying = false;
            _waitingForSeekTarget = null;
            _statusOverride = Loc.Message("Trim.Status.PlayFailed", ex.Message);
            UpdateTimeText();
            RefreshStatus();
            UpdateButtons();
            return;
        }

        _playTimer.Start();
        UpdateTimeText();
        RefreshStatus();
        UpdateButtons();
    }

    private void PausePreview(bool updatePlayheadFromMedia)
    {
        try
        {
            _mediaElement.Pause();
        }
        catch
        {
            // Not all MediaElement states allow Pause.
        }

        _playTimer.Stop();
        _isPlaying = false;
        _waitingForSeekTarget = null;

        if (updatePlayheadFromMedia && _previewReady)
        {
            try
            {
                double position = _mediaElement.Position.TotalSeconds;
                if (double.IsFinite(position))
                {
                    double max = _project?.SourceDuration ?? _duration;
                    _playheadSource = Math.Clamp(position, 0, Math.Max(0, max));
                    _timeline.PlayheadSourceSeconds = _playheadSource;
                    UpdateTimeText();
                }
            }
            catch
            {
                // Keep the last known playhead position.
            }
        }

        UpdateButtons();
    }

    private void OnPlayTimerTick(object? sender, EventArgs e)
    {
        if (_closed || !_isPlaying || !_previewReady || _project is null)
        {
            return;
        }

        int segmentCount = _project.Count;
        if (_playingSegmentIndex < 0 || _playingSegmentIndex >= segmentCount)
        {
            _playingSegmentIndex = segmentCount - 1;
        }

        double position;
        try
        {
            position = _mediaElement.Position.TotalSeconds;
        }
        catch
        {
            return;
        }

        if (_waitingForSeekTarget is double target)
        {
            if (position >= target - 0.3)
            {
                _waitingForSeekTarget = null;
            }
            else if (DateTime.UtcNow < _waitingSeekDeadline)
            {
                return;
            }
            else
            {
                _waitingForSeekTarget = null;
            }
        }

        TrimSegment current = _project.Segments[_playingSegmentIndex];
        if (position >= current.SourceEnd - SegmentEndMargin || position < current.SourceStart - 0.5)
        {
            if (_playingSegmentIndex + 1 < segmentCount)
            {
                _playingSegmentIndex++;
                double nextStart = _project.Segments[_playingSegmentIndex].SourceStart;
                _playheadSource = nextStart;
                _timeline.PlayheadSourceSeconds = nextStart;

                try
                {
                    _mediaElement.Position = TimeSpan.FromSeconds(nextStart);
                }
                catch
                {
                    // The next tick retries naturally if the position did not change.
                }

                _waitingForSeekTarget = nextStart;
                _waitingSeekDeadline = DateTime.UtcNow.AddSeconds(1.2);
                UpdateTimeText();
                return;
            }

            _isPlaying = false;
            _playTimer.Stop();
            _waitingForSeekTarget = null;

            try
            {
                _mediaElement.Pause();
            }
            catch
            {
                // Ignore paused-state failures at the end.
            }

            _playheadSource = Math.Min(current.SourceEnd, _project.SourceDuration);
            _timeline.PlayheadSourceSeconds = _playheadSource;
            _statusOverride = Loc.Message("Trim.Status.PlaybackEnded");
            UpdateTimeText();
            RefreshStatus();
            UpdateButtons();
            return;
        }

        if (Math.Abs(position - _playheadSource) > 0.0005)
        {
            _playheadSource = position;
            _timeline.PlayheadSourceSeconds = position;
            UpdateTimeText();
        }
    }

    private double NormalizePlayStart(double sourceSeconds, out int segmentIndex)
    {
        TrimProject? project = _project;
        if (project is null)
        {
            segmentIndex = 0;
            return 0;
        }

        for (int i = 0; i < project.Count; i++)
        {
            TrimSegment segment = project.Segments[i];
            if (sourceSeconds >= segment.SourceStart - 0.01 &&
                sourceSeconds < segment.SourceEnd - SegmentEndMargin)
            {
                segmentIndex = i;
                return Math.Max(sourceSeconds, segment.SourceStart);
            }
        }

        for (int i = 0; i < project.Count; i++)
        {
            TrimSegment segment = project.Segments[i];
            if (segment.SourceStart >= sourceSeconds - 0.0005)
            {
                segmentIndex = i;
                return segment.SourceStart;
            }
        }

        segmentIndex = 0;
        return project.Segments[0].SourceStart;
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        StepPlayhead(-1);
    }

    private void OnForwardClick(object sender, RoutedEventArgs e)
    {
        StepPlayhead(1);
    }

    private void StepPlayhead(int direction)
    {
        if (_project is null)
        {
            return;
        }

        PausePreview(updatePlayheadFromMedia: true);
        _statusOverride = null;
        double target = SnapToPlayable(_playheadSource + direction, forward: direction > 0);
        SeekPreview(target);
        RefreshStatus();
        UpdateButtons();
    }

    private double SnapToPlayable(double sourceSeconds, bool forward)
    {
        TrimProject? project = _project;
        if (project is null)
        {
            return sourceSeconds;
        }

        sourceSeconds = Math.Clamp(sourceSeconds, 0, project.SourceDuration);
        for (int i = 0; i < project.Count; i++)
        {
            TrimSegment segment = project.Segments[i];
            if (sourceSeconds >= segment.SourceStart - 0.0005 &&
                sourceSeconds <= segment.SourceEnd + 0.0005)
            {
                return Math.Clamp(sourceSeconds, segment.SourceStart, segment.SourceEnd);
            }
        }

        if (forward)
        {
            for (int i = 0; i < project.Count; i++)
            {
                if (project.Segments[i].SourceStart > sourceSeconds)
                {
                    return project.Segments[i].SourceStart;
                }
            }

            return project.Segments[^1].SourceEnd;
        }

        for (int i = project.Count - 1; i >= 0; i--)
        {
            if (project.Segments[i].SourceEnd < sourceSeconds)
            {
                return project.Segments[i].SourceEnd;
            }
        }

        return project.Segments[0].SourceStart;
    }

    private void SeekPreview(double sourceSeconds)
    {
        double max = _project?.SourceDuration ?? _duration;
        double target = Math.Clamp(sourceSeconds, 0, Math.Max(0, max));
        _playheadSource = target;
        _timeline.PlayheadSourceSeconds = target;

        if (_previewReady)
        {
            try
            {
                _mediaElement.Position = TimeSpan.FromSeconds(target);
            }
            catch
            {
                // Seeking failure is reported by MediaFailed when it matters.
            }
        }

        UpdateTimeText();
    }

    private void OnTimelineSeekSourceRequested(object? sender, double sourceSeconds)
    {
        PausePreview(updatePlayheadFromMedia: false);
        _statusOverride = null;
        SeekPreview(sourceSeconds);
        RefreshStatus();
        UpdateButtons();
    }

    private void OnTimelineSelectionChanged(object? sender, EventArgs e)
    {
        List<int> selected = _timeline.SelectedIndices.ToList();
        _syncingSelection = true;
        SegmentList.SelectedItems.Clear();
        foreach (int index in selected)
        {
            if (index >= 0 && index < SegmentList.Items.Count)
            {
                SegmentList.SelectedItems.Add(SegmentList.Items[index]);
            }
        }

        _syncingSelection = false;
        _statusOverride = null;
        RefreshStatus();
        UpdateButtons();
    }

    private void OnTimelineHandleDragStarting(object? sender, EventArgs e)
    {
        if (_project is null)
        {
            return;
        }

        PausePreview(updatePlayheadFromMedia: true);
        _pendingDragSnapshot = CaptureSnapshot();
        _statusOverride = null;
        RefreshStatus();
    }

    private void OnTimelineProjectChanged(object? sender, EventArgs e)
    {
        if (_pendingDragSnapshot is not null)
        {
            PushUndo(_pendingDragSnapshot);
            _pendingDragSnapshot = null;
        }

        _statusOverride = null;
        RefreshSegmentsUi(GetSelectedSegmentIndices());
    }

    private void OnTimelineHandleDragCompleted(object? sender, EventArgs e)
    {
        _statusOverride = null;
        RefreshStatus();
        UpdateButtons();
    }

    private void OnSplitClick(object sender, RoutedEventArgs e)
    {
        if (_project is null)
        {
            return;
        }

        PausePreview(updatePlayheadFromMedia: true);
        EditSnapshot snapshot = CaptureSnapshot();

        if (!_project.TrySplitAtSource(_playheadSource, out TrimSplitInfo? splitInfo, out LocalizedText? error) ||
            splitInfo is null)
        {
            _statusOverride = Loc.Message("Trim.Status.SplitFailed", error ?? Loc.Message("Trim.Error.Unknown"));
            RefreshStatus();
            UpdateButtons();
            return;
        }

        PushUndo(snapshot);
        _playheadSource = splitInfo.SourceSplitTime;
        RefreshSegmentsUi(new[] { splitInfo.SegmentIndex });
        _statusOverride = Loc.Message("Trim.Status.SplitDone", AudioTask.FormatTimePrecise(_playheadSource));
        RefreshStatus();
        UpdateButtons();
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        DeleteSelectedSegments();
    }

    private void DeleteSelectedSegments()
    {
        if (_project is null)
        {
            return;
        }

        List<int> selected = GetSelectedSegmentIndices();
        if (selected.Count == 0)
        {
            _statusOverride = Loc.Message("Trim.Status.SelectToDelete");
            RefreshStatus();
            UpdateButtons();
            return;
        }

        if (selected.Count >= _project.Count)
        {
            _statusOverride = Loc.Message("Trim.Status.KeepOne");
            RefreshStatus();
            UpdateButtons();
            return;
        }

        PausePreview(updatePlayheadFromMedia: true);
        EditSnapshot snapshot = CaptureSnapshot();
        int removed = selected.Count;

        if (!_project.DeleteSegments(selected))
        {
            _statusOverride = Loc.Message("Trim.Status.DeleteFailed");
            RefreshStatus();
            return;
        }

        _playheadSource = SnapToPlayable(_playheadSource, forward: true);
        int nextSelection = Math.Min(selected.Min(), _project.Count - 1);
        PushUndo(snapshot);
        RefreshSegmentsUi(new[] { nextSelection });
        SeekPreview(_playheadSource);
        _statusOverride = removed == 1
            ? Loc.Message("Trim.Status.DeletedOne")
            : Loc.Message("Trim.Status.DeletedMany", removed);
        RefreshStatus();
        UpdateButtons();
    }

    private void OnSegmentKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Delete)
        {
            e.Handled = true;
            DeleteSelectedSegments();
        }
        else if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            Undo();
        }
        else if (e.Key == Key.Y && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            Redo();
        }
    }

    private void OnSegmentSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection)
        {
            return;
        }

        List<int> selected = GetSelectedSegmentIndices();
        _timeline.SetSelectedIndices(selected, raiseEvent: false);
        _statusOverride = null;

        if (selected.Count == 1 && _project is not null)
        {
            PausePreview(updatePlayheadFromMedia: false);
            SeekPreview(_project.Segments[selected[0]].SourceStart);
        }

        RefreshStatus();
        UpdateButtons();
    }

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        Undo();
    }

    private void Undo()
    {
        if (_project is null || _undoStack.Count == 0)
        {
            return;
        }

        PausePreview(updatePlayheadFromMedia: true);
        EditSnapshot current = CaptureSnapshot();
        EditSnapshot previous = _undoStack.Pop();
        _redoStack.Push(current);
        RestoreSnapshot(previous);
        _statusOverride = Loc.Message("Trim.Status.Undone");
        RefreshStatus();
    }

    private void OnRedoClick(object sender, RoutedEventArgs e)
    {
        Redo();
    }

    private void Redo()
    {
        if (_project is null || _redoStack.Count == 0)
        {
            return;
        }

        PausePreview(updatePlayheadFromMedia: true);
        EditSnapshot current = CaptureSnapshot();
        EditSnapshot next = _redoStack.Pop();
        _undoStack.Push(current);
        RestoreSnapshot(next);
        _statusOverride = Loc.Message("Trim.Status.Redone");
        RefreshStatus();
    }

    private void OnResetClick(object sender, RoutedEventArgs e)
    {
        if (_project is null || (_project.Count == 1 && _project.IsUntrimmed))
        {
            return;
        }

        PausePreview(updatePlayheadFromMedia: true);
        EditSnapshot snapshot = CaptureSnapshot();
        _project.Reset();
        PushUndo(snapshot);
        _playheadSource = _project.Segments[0].SourceStart;
        RefreshSegmentsUi(new[] { 0 });
        SeekPreview(_playheadSource);
        _statusOverride = Loc.Message("Trim.Status.Reset");
        RefreshStatus();
        UpdateButtons();
    }

    private EditSnapshot CaptureSnapshot()
    {
        return new EditSnapshot(
            _project?.ExportState() ?? new List<TrimSegment>(),
            GetSelectedSegmentIndices(),
            _playheadSource);
    }

    private void RestoreSnapshot(EditSnapshot snapshot)
    {
        if (_project is null)
        {
            return;
        }

        _project.LoadState(snapshot.Segments);
        _pendingDragSnapshot = null;
        _playheadSource = Math.Clamp(snapshot.PlayheadSource, 0, _project.SourceDuration);
        _statusOverride = null;
        RefreshSegmentsUi(snapshot.SelectedIndices);
        SeekPreview(_playheadSource);
        _statusOverride = null;
        RefreshStatus();
        UpdateButtons();
    }

    private void PushUndo(EditSnapshot snapshot)
    {
        _undoStack.Push(snapshot);
        _redoStack.Clear();
    }

    private List<int> GetSelectedSegmentIndices()
    {
        List<int> selected = SegmentList.SelectedItems
            .Cast<object>()
            .Select(item => SegmentList.Items.IndexOf(item))
            .Where(index => index >= 0)
            .ToList();
        selected.Sort();
        return selected;
    }

    private void RefreshSegmentsUi(IEnumerable<int>? selectIndices = null)
    {
        if (_project is null)
        {
            _syncingSelection = true;
            SegmentList.Items.Clear();
            SegmentList.SelectedItems.Clear();
            _syncingSelection = false;
            _timeline.Project = null;
            UpdateTimeText();
            RefreshStatus();
            UpdateButtons();
            return;
        }

        List<int> selected = (selectIndices ?? GetSelectedSegmentIndices())
            .Distinct()
            .Where(i => i >= 0 && i < _project.Count)
            .OrderBy(i => i)
            .ToList();

        _syncingSelection = true;
        SegmentList.Items.Clear();
        for (int i = 0; i < _project.Count; i++)
        {
            TrimSegment segment = _project.Segments[i];
            string duration = segment.Duration.ToString("0.0", CultureInfo.InvariantCulture);
            SegmentList.Items.Add(
                Loc.T(
                    "Trim.Segment.Item",
                    i + 1,
                    AudioTask.FormatTimePrecise(segment.SourceStart),
                    AudioTask.FormatTimePrecise(segment.SourceEnd),
                    duration));
        }

        SegmentList.SelectedItems.Clear();
        foreach (int index in selected)
        {
            SegmentList.SelectedItems.Add(SegmentList.Items[index]);
        }

        _syncingSelection = false;

        _timeline.Project = _project;
        _playheadSource = Math.Clamp(_playheadSource, 0, _project.SourceDuration);
        _timeline.PlayheadSourceSeconds = _playheadSource;
        _timeline.SetSelectedIndices(selected, raiseEvent: false);

        UpdateTimeText();
        RefreshStatus();
        UpdateButtons();
    }

    private void UpdateTimeText()
    {
        if (_project is null)
        {
            TimeText.Text = Loc.T("Trim.Time.Reading");
            return;
        }

        double total = _duration > 0 ? _duration : _project.SourceDuration;
        TimeText.Text = Loc.T(
            "Trim.Time.Summary",
            AudioTask.FormatTimePrecise(_playheadSource),
            AudioTask.FormatTimePrecise(total),
            AudioTask.FormatTimePrecise(_project.TotalDuration),
            _project.Count);
    }

    private void RefreshStatus()
    {
        if (_statusOverride is not null)
        {
            StatusText.Text = _statusOverride.Resolve();
            return;
        }

        if (_project is null)
        {
            StatusText.Text = _duration > 0
                ? Loc.T("Trim.Preview.Preparing")
                : Loc.T("Trim.Time.Reading");
            return;
        }

        double total = _duration > 0 ? _duration : _project.SourceDuration;
        StatusText.Text = Loc.T(
            "Trim.Status.Summary",
            _project.Count,
            AudioTask.FormatTimePrecise(_project.TotalDuration),
            AudioTask.FormatTimePrecise(total));
    }

    private void UpdateButtons()
    {
        bool hasProject = _project is not null;
        int selectedCount = SegmentList.SelectedItems.Count;

        PlayPauseButton.Content = Loc.T(_isPlaying ? "Trim.Button.Pause" : "Trim.Button.Play");
        PlayPauseButton.IsEnabled = _previewReady && hasProject;
        BackButton.IsEnabled = hasProject;
        ForwardButton.IsEnabled = hasProject;
        SplitButton.IsEnabled = hasProject;
        DeleteButton.IsEnabled = hasProject && selectedCount > 0 && selectedCount < _project!.Count;
        UndoButton.IsEnabled = _undoStack.Count > 0;
        RedoButton.IsEnabled = _redoStack.Count > 0;
        ResetButton.IsEnabled = hasProject && !(_project!.Count == 1 && _project.IsUntrimmed);
        ConfirmButton.IsEnabled = hasProject;
        _timeline.Enabled = hasProject;
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        if (_project is null)
        {
            return;
        }

        PausePreview(updatePlayheadFromMedia: false);
        ConfirmedSegments = _project.GetConfirmedSegments();
        Confirmed = true;
        DialogResult = true;
    }

    private void OnWindowClosing(object sender, CancelEventArgs e)
    {
        _closed = true;
        Loc.LanguageChanged -= OnLanguageChanged;

        try
        {
            _loadCts?.Cancel();
        }
        catch
        {
            // Already cancelled.
        }

        _playTimer.Stop();
        _isPlaying = false;
        _waitingForSeekTarget = null;

        try
        {
            _mediaElement.Stop();
            _mediaElement.Close();
        }
        catch
        {
            // The preview may not have opened.
        }

        string? tempPath = _tempPreviewPath;
        _tempPreviewPath = null;
        if (!string.IsNullOrEmpty(tempPath))
        {
            SchedulePreviewCleanup(tempPath);
        }
    }

    private static void SchedulePreviewCleanup(string path)
    {
        PreviewService.TryDelete(path);
        if (!File.Exists(path))
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            await Task.Delay(1200).ConfigureAwait(false);
            PreviewService.TryDelete(path);
            if (File.Exists(path))
            {
                await Task.Delay(3000).ConfigureAwait(false);
                PreviewService.TryDelete(path);
            }
        });
    }

    private sealed record EditSnapshot(
        List<TrimSegment> Segments,
        List<int> SelectedIndices,
        double PlayheadSource);
}
