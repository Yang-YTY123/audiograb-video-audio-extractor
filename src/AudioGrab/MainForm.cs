using System.Diagnostics;
using System.Drawing;
using System.Text;
using AudioGrab.Controls;
using AudioGrab.Core;
using AudioGrab.Localization;
using AudioGrab.UI;

namespace AudioGrab;

public sealed class MainForm : Form
{
    private readonly string _ffmpegPath;
    private readonly AppSettings _settings;
    private readonly PreviewService _previewService;
    private readonly string[] _startupFiles;
    private readonly List<AudioTask> _tasks = new();
    private readonly Dictionary<Guid, ListViewItem> _items = new();
    private readonly Dictionary<Guid, Task> _workerTasks = new();
    private readonly Dictionary<Guid, int> _generations = new();
    private readonly System.Windows.Forms.Timer _resourceTimer;

    private DropZonePanel _dropZone = null!;
    private Label _outputLabel = null!;
    private TextBox _outputTextBox = null!;
    private Button _chooseOutputButton = null!;
    private Button _defaultOutputButton = null!;
    private Button _openOutputButton = null!;
    private Label _concurrencyLabel = null!;
    private NumericUpDown _concurrencyInput = null!;
    private Label _concurrencyUnit = null!;
    private Button _languageButton = null!;
    private Button _trimButton = null!;
    private Button _retryButton = null!;
    private Button _locateButton = null!;
    private ListView _taskList = null!;
    private TextBox _detailsBox = null!;
    private ToolStripStatusLabel _resourceLabel = null!;
    private ToolStripStatusLabel _messageLabel = null!;
    private ToolTip _toolTip = null!;
    private LocalizedText _statusMessage = new("Main.Message.Ready");

    private int _running;
    private bool _trimBusy;
    private bool _closing;

    public MainForm(string ffmpegPath, AppSettings settings, string[] args)
    {
        _ffmpegPath = ffmpegPath;
        _settings = settings;
        _previewService = new PreviewService(ffmpegPath);
        _startupFiles = args ?? Array.Empty<string>();

        BuildUi();
        TextBoxMenu.Attach(_concurrencyInput.Controls.OfType<TextBox>().FirstOrDefault());
        EnableFileDrop(this);
        Loc.LanguageChanged += OnLanguageChanged;
        ApplyLanguage();

        _resourceTimer = new System.Windows.Forms.Timer
        {
            Interval = 1000
        };
        _resourceTimer.Tick += (_, _) => UpdateResourceLabel();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        LayoutColumns();
        _resourceTimer.Start();
        if (_startupFiles.Length > 0)
        {
            AddFiles(_startupFiles);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_closing)
        {
            int pending = 0;
            foreach (AudioTask task in _tasks)
            {
                if (task.Status is AudioTaskStatus.Queued or AudioTaskStatus.Held or AudioTaskStatus.Processing)
                {
                    pending++;
                }
            }

            if (pending > 0)
            {
                if (!MessageDialog.AskYesNo(this, Loc.T("Main.Dialog.ExitPending", pending)))
                {
                    e.Cancel = true;
                    return;
                }
            }

            _closing = true;
            _resourceTimer.Stop();
            foreach (AudioTask task in _tasks)
            {
                if (task.Status == AudioTaskStatus.Processing)
                {
                    try
                    {
                        task.Cancellation?.Cancel();
                    }
                    catch
                    {
                        // The worker may already have finished.
                    }
                }
            }

            ProcessTracker.KillAll();
        }

        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Loc.LanguageChanged -= OnLanguageChanged;
        _resourceTimer.Stop();
        _resourceTimer.Dispose();
        base.OnFormClosed(e);
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (_closing || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(new Action(ApplyLanguage));
            return;
        }

        ApplyLanguage();
    }

    private void OnLanguageClick(object? sender, EventArgs e)
    {
        if (_closing || IsDisposed)
        {
            return;
        }

        if (Loc.Toggle(_settings).Length == 0)
        {
            ShowWarning(Loc.T("Error.SettingsSaveFailed"));
        }
    }

    private void ApplyLanguage()
    {
        Text = Loc.T("App.Name");

        _outputLabel.Text = Loc.T("Main.Settings.OutputLabel");
        _chooseOutputButton.Text = Loc.T("Main.Settings.Choose");
        _defaultOutputButton.Text = Loc.T("Main.Settings.Default");
        _openOutputButton.Text = Loc.T("Main.Settings.OpenOutput");
        _concurrencyLabel.Text = Loc.T("Main.Settings.ConcurrencyLabel");
        _concurrencyUnit.Text = Loc.T("Main.Settings.ConcurrencyUnit");
        _languageButton.Text = Loc.T("Language.Switch");

        _outputTextBox.AccessibleName = Loc.T("Main.Settings.OutputAccessible");
        _concurrencyInput.AccessibleName = Loc.T("Main.Settings.ConcurrencyAccessible");

        _trimButton.Text = Loc.T("Main.Action.Trim");
        _retryButton.Text = Loc.T("Main.Action.Retry");
        _locateButton.Text = Loc.T("Main.Action.Locate");

        _taskList.AccessibleName = Loc.T("Main.TaskList.AccessibleName");
        _taskList.Columns[0].Text = Loc.T("Main.Column.FileName");
        _taskList.Columns[1].Text = Loc.T("Main.Column.Status");
        _taskList.Columns[2].Text = Loc.T("Main.Column.Progress");
        _taskList.Columns[3].Text = Loc.T("Main.Column.Trim");
        _taskList.Columns[4].Text = Loc.T("Main.Column.Output");
        _detailsBox.AccessibleName = Loc.T("Main.Details.AccessibleName");

        _toolTip.SetToolTip(_outputTextBox, Loc.T("Main.Tooltip.Output"));
        _toolTip.SetToolTip(_chooseOutputButton, Loc.T("Main.Tooltip.ChooseOutput"));
        _toolTip.SetToolTip(_defaultOutputButton, Loc.T("Main.Tooltip.DefaultOutput"));
        _toolTip.SetToolTip(_openOutputButton, Loc.T("Main.Tooltip.OpenOutput"));
        _toolTip.SetToolTip(_concurrencyInput, Loc.T("Main.Tooltip.Concurrency"));
        _toolTip.SetToolTip(_languageButton, Loc.T("Language.Tooltip"));
        _toolTip.SetToolTip(_trimButton, Loc.T("Main.Tooltip.Trim"));
        _toolTip.SetToolTip(_retryButton, Loc.T("Main.Tooltip.Retry"));
        _toolTip.SetToolTip(_locateButton, Loc.T("Main.Tooltip.Locate"));

        _dropZone.ApplyLanguage();
        UpdateOutputDisplay();
        foreach (AudioTask task in _tasks)
        {
            UpdateTaskItem(task);
        }

        UpdateSelectedDetails();
        UpdateResourceLabel();
        UpdateMessageLabel();
        UpdateActionButtons();
        LayoutColumns();
    }

    private AudioTask? SelectedTask
    {
        get
        {
            if (_taskList.SelectedItems.Count == 0)
            {
                return null;
            }

            return _taskList.SelectedItems[0].Tag as AudioTask;
        }
    }

    private void BuildUi()
    {
        SuspendLayout();

        AutoScaleMode = AutoScaleMode.Font;
        Text = Loc.T("App.Name");
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(840, 620);
        ClientSize = new Size(1000, 700);
        BackColor = SystemColors.Control;
        AllowDrop = true;

        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            // The application icon is optional.
        }

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 10, 10, 0),
            ColumnCount = 1,
            RowCount = 6,
            BackColor = SystemColors.Control
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 170f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _toolTip = new ToolTip();
        _dropZone = new DropZonePanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 8)
        };
        _dropZone.Click += (_, _) => BrowseForFiles();

        TableLayoutPanel settingsPanel = BuildSettingsPanel();
        FlowLayoutPanel taskToolbar = BuildTaskToolbar();

        _taskList = new BufferedListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            ShowItemToolTips = true,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.ControlText,
            UseCompatibleStateImageBehavior = false,
            Margin = new Padding(0, 0, 0, 4),
            AccessibleName = string.Empty
        };
        _taskList.Columns.Add("", 280);
        _taskList.Columns.Add("", 88);
        _taskList.Columns.Add("", 64);
        _taskList.Columns.Add("", 118);
        _taskList.Columns.Add("", 400);
        _taskList.Columns[2].TextAlign = HorizontalAlignment.Right;
        _taskList.SelectedIndexChanged += (_, _) =>
        {
            UpdateSelectedDetails();
            UpdateActionButtons();
        };
        _taskList.Resize += (_, _) => LayoutColumns();
        _taskList.ClientSizeChanged += (_, _) => LayoutColumns();
        _taskList.KeyDown += OnTaskListKeyDown;

        _detailsBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.ControlText,
            WordWrap = true,
            TabStop = false,
            Margin = new Padding(0, 0, 0, 4),
            Text = string.Empty,
            AccessibleName = string.Empty
        };
        TextBoxMenu.Attach(_detailsBox);

        var statusStrip = new StatusStrip
        {
            Dock = DockStyle.Fill,
            SizingGrip = false,
            ShowItemToolTips = true,
            BackColor = SystemColors.Control,
            Margin = new Padding(0),
            AutoSize = true
        };
        _resourceLabel = new ToolStripStatusLabel
        {
            AutoSize = true,
            Margin = new Padding(0, 0, 8, 0),
            Text = string.Empty
        };
        _messageLabel = new ToolStripStatusLabel
        {
            Spring = true,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoSize = true,
            Text = string.Empty
        };
        statusStrip.Items.Add(_resourceLabel);
        statusStrip.Items.Add(new ToolStripSeparator());
        statusStrip.Items.Add(_messageLabel);

        root.Controls.Add(_dropZone, 0, 0);
        root.Controls.Add(settingsPanel, 0, 1);
        root.Controls.Add(taskToolbar, 0, 2);
        root.Controls.Add(_taskList, 0, 3);
        root.Controls.Add(_detailsBox, 0, 4);
        root.Controls.Add(statusStrip, 0, 5);
        Controls.Add(root);

        ResumeLayout(true);
    }

    private TableLayoutPanel BuildSettingsPanel()
    {
        var panel = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            ColumnCount = 6,
            RowCount = 2,
            Margin = new Padding(0, 0, 0, 5),
            BackColor = SystemColors.Control
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _outputLabel = new Label
        {
            AutoSize = true,
            Text = string.Empty,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 2, 4)
        };

        _outputTextBox = new TextBox
        {
            ReadOnly = true,
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.ControlText,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 0, 6, 4),
            TabStop = false
        };
        TextBoxMenu.Attach(_outputTextBox);

        _chooseOutputButton = new Button
        {
            Text = string.Empty,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(64, 27),
            Margin = new Padding(0, 0, 4, 4),
            Anchor = AnchorStyles.Left
        };
        _chooseOutputButton.Click += OnChooseOutputClick;

        _defaultOutputButton = new Button
        {
            Text = string.Empty,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(64, 27),
            Margin = new Padding(0, 0, 4, 4),
            Anchor = AnchorStyles.Left
        };
        _defaultOutputButton.Click += OnDefaultOutputClick;

        _openOutputButton = new Button
        {
            Text = string.Empty,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(64, 27),
            Margin = new Padding(0, 0, 8, 4),
            Anchor = AnchorStyles.Left
        };
        _openOutputButton.Click += OnOpenOutputClick;

        _languageButton = new Button
        {
            Text = string.Empty,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(120, 27),
            Margin = new Padding(8, 0, 0, 4),
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        _languageButton.Click += OnLanguageClick;

        _concurrencyLabel = new Label
        {
            AutoSize = true,
            Text = string.Empty,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 2, 0)
        };

        _concurrencyInput = new NumericUpDown
        {
            Minimum = AppSettings.MinConcurrency,
            Maximum = AppSettings.MaxConcurrency,
            Value = Math.Clamp(_settings.Concurrency, AppSettings.MinConcurrency, AppSettings.MaxConcurrency),
            Width = 52,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 2, 0)
        };
        _concurrencyInput.ValueChanged += OnConcurrencyChanged;

        _concurrencyUnit = new Label
        {
            AutoSize = true,
            Text = string.Empty,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(2, 5, 0, 0)
        };

        var concurrencyGroup = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = SystemColors.Control
        };
        concurrencyGroup.Controls.Add(_concurrencyInput);
        concurrencyGroup.Controls.Add(_concurrencyUnit);

        panel.Controls.Add(_outputLabel, 0, 0);
        panel.Controls.Add(_outputTextBox, 1, 0);
        panel.Controls.Add(_chooseOutputButton, 2, 0);
        panel.Controls.Add(_defaultOutputButton, 3, 0);
        panel.Controls.Add(_openOutputButton, 4, 0);
        panel.Controls.Add(_languageButton, 5, 0);
        panel.Controls.Add(_concurrencyLabel, 0, 1);
        panel.Controls.Add(concurrencyGroup, 1, 1);
        panel.SetColumnSpan(concurrencyGroup, 4);

        return panel;
    }

    private FlowLayoutPanel BuildTaskToolbar()
    {
        var toolbar = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, 5),
            BackColor = SystemColors.Control
        };

        _trimButton = new Button
        {
            Text = string.Empty,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(72, 27),
            Margin = new Padding(0, 0, 6, 0),
            Enabled = false
        };
        _trimButton.Click += OnTrimClick;

        _retryButton = new Button
        {
            Text = string.Empty,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(64, 27),
            Margin = new Padding(0, 0, 6, 0),
            Enabled = false
        };
        _retryButton.Click += OnRetryClick;

        _locateButton = new Button
        {
            Text = string.Empty,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(88, 27),
            Margin = new Padding(0, 0, 0, 0),
            Enabled = false
        };
        _locateButton.Click += OnLocateClick;

        toolbar.Controls.Add(_trimButton);
        toolbar.Controls.Add(_retryButton);
        toolbar.Controls.Add(_locateButton);

        return toolbar;
    }

    private void EnableFileDrop(Control control)
    {
        control.AllowDrop = true;
        control.DragEnter += OnDragEnter;
        control.DragDrop += OnDragDrop;
        foreach (Control child in control.Controls)
        {
            EnableFileDrop(child);
        }
    }

    private static string[] GetDroppedFiles(IDataObject? data)
    {
        if (data is null || !data.GetDataPresent(DataFormats.FileDrop))
        {
            return Array.Empty<string>();
        }

        return data.GetData(DataFormats.FileDrop) as string[] ?? Array.Empty<string>();
    }

    private static bool HasSupportedFile(IDataObject? data)
    {
        foreach (string path in GetDroppedFiles(data))
        {
            try
            {
                if (File.Exists(path) && VideoFiles.IsSupported(path))
                {
                    return true;
                }
            }
            catch
            {
                // Ignore malformed dropped paths.
            }
        }

        return false;
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        e.Effect = HasSupportedFile(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        e.Effect = DragDropEffects.None;
        string[] files = GetDroppedFiles(e.Data);
        if (files.Length == 0 || !HasSupportedFile(e.Data))
        {
            return;
        }

        e.Effect = DragDropEffects.Copy;
        AddFiles(files);
    }

    private void BrowseForFiles()
    {
        string[]? files = FileBrowserDialog.PickVideos(this, GetSourceDirectoryHint());
        if (files is not null && files.Length > 0)
        {
            AddFiles(files);
        }
    }

    private string? GetSourceDirectoryHint()
    {
        AudioTask? selected = SelectedTask;
        if (selected is not null)
        {
            return Path.GetDirectoryName(selected.SourcePath);
        }

        if (_tasks.Count > 0)
        {
            return Path.GetDirectoryName(_tasks[^1].SourcePath);
        }

        return null;
    }

    private void AddFiles(IEnumerable<string> files)
    {
        var added = new List<AudioTask>();
        int ignored = 0;
        int duplicates = 0;

        foreach (string raw in files)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                ignored++;
                continue;
            }

            string path;
            try
            {
                path = Path.GetFullPath(raw);
            }
            catch
            {
                ignored++;
                continue;
            }

            if (!File.Exists(path) || !VideoFiles.IsSupported(path))
            {
                ignored++;
                continue;
            }

            bool alreadyActive = false;
            foreach (AudioTask existing in _tasks)
            {
                if (string.Equals(existing.SourcePath, path, StringComparison.OrdinalIgnoreCase) &&
                    existing.Status is AudioTaskStatus.Queued or AudioTaskStatus.Held or AudioTaskStatus.Processing)
                {
                    alreadyActive = true;
                    break;
                }
            }

            if (alreadyActive)
            {
                duplicates++;
                continue;
            }

            var task = new AudioTask
            {
                SourcePath = path,
                FileName = Path.GetFileName(path),
                Status = AudioTaskStatus.Queued
            };
            _tasks.Add(task);

            var item = new ListViewItem(task.FileName)
            {
                Tag = task,
                UseItemStyleForSubItems = true
            };
            item.SubItems.Add(string.Empty);
            item.SubItems.Add(string.Empty);
            item.SubItems.Add(string.Empty);
            item.SubItems.Add(string.Empty);
            _taskList.Items.Add(item);
            _items[task.Id] = item;
            UpdateTaskItem(task);
            added.Add(task);
        }

        if (added.Count > 0)
        {
            _taskList.SelectedItems.Clear();
            ListViewItem firstItem = _items[added[0].Id];
            firstItem.Selected = true;
            firstItem.EnsureVisible();

            if (added.Count == 1)
            {
                SetMessage(Loc.Message("Main.Message.AddedOne", added[0].FileName));
            }
            else
            {
                SetMessage(Loc.Message("Main.Message.AddedMany", added.Count));
            }

            StartQueuedTasks();
        }
        else if (ignored == 0 && duplicates > 0)
        {
            SetMessage(Loc.Message("Main.Message.Duplicates"));
        }
        else if (ignored > 0 || duplicates > 0)
        {
            SetMessage(duplicates > 0
                ? Loc.Message("Main.Message.IgnoredAndDuplicate", ignored, duplicates)
                : Loc.Message("Main.Message.IgnoredUnsupported", ignored));
        }
    }

    private void OnTaskListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Delete && SelectedTask is { } task)
        {
            // Removing a row is intentionally not supported while it is active; all rows are
            // kept for the session so completion and failure information is never lost.
            if (task.Status is not (AudioTaskStatus.Processing or AudioTaskStatus.Queued or AudioTaskStatus.Held))
            {
                e.Handled = true;
            }
        }
    }

    private string ResolveOutputPath(AudioTask task)
    {
        string directory = string.IsNullOrWhiteSpace(_settings.OutputDirectory)
            ? Path.GetDirectoryName(task.SourcePath) ?? Environment.CurrentDirectory
            : Path.GetFullPath(_settings.OutputDirectory.Trim().Trim('"'));
        return Path.Combine(directory, Path.GetFileNameWithoutExtension(task.SourcePath) + ".mp3");
    }

    private void StartQueuedTasks()
    {
        if (_closing || IsDisposed)
        {
            return;
        }

        while (_running < _settings.Concurrency)
        {
            AudioTask? next = null;
            foreach (AudioTask task in _tasks)
            {
                if (task.Status == AudioTaskStatus.Queued)
                {
                    next = task;
                    break;
                }
            }

            if (next is null)
            {
                break;
            }

            StartTask(next);
        }

        UpdateResourceLabel();
    }

    private void StartTask(AudioTask task)
    {
        task.Status = AudioTaskStatus.Processing;
        task.Progress = 0;
        task.Error = null;
        task.OutputPath = null;

        int generation = NextGeneration(task);
        var cts = new CancellationTokenSource();
        task.Cancellation = cts;
        _running++;

        RefreshTaskPresentation(task);
        UpdateResourceLabel();

        Task worker = RunTaskAsync(task, generation, cts);
        _workerTasks[task.Id] = worker;
        _ = ObserveWorkerAsync(task, worker);
    }

    private async Task RunTaskAsync(AudioTask task, int generation, CancellationTokenSource cts)
    {
        try
        {
            string outputPath = ResolveOutputPath(task);
            var progress = new Progress<double>(percent =>
            {
                if (!IsCurrent(task, generation) || task.Status != AudioTaskStatus.Processing)
                {
                    return;
                }

                task.Progress = Math.Clamp(percent, 0, 100);
                UpdateTaskItem(task);
            });

            AudioExtractionResult result = await AudioExtractor.ExtractAsync(
                _ffmpegPath,
                task.SourcePath,
                outputPath,
                task.Segments,
                progress,
                cts.Token);

            if (!IsCurrent(task, generation) || _closing)
            {
                return;
            }

            task.OutputPath = result.OutputPath;
            task.MediaInfo = result.MediaInfo;
            task.Progress = 100;
            task.Error = null;
            task.Status = AudioTaskStatus.Completed;
            SetMessage(Loc.Message("Main.Message.Completed", task.FileName));
            RefreshTaskPresentation(task);
        }
        catch (OperationCanceledException)
        {
            if (IsCurrent(task, generation) && !_closing)
            {
                MarkFailed(task, generation, Loc.Message("Main.Message.Cancelled"));
            }
        }
        catch (AudioExtractionException ex)
        {
            if (!_closing)
            {
                MarkFailed(task, generation, ex.LocalizedMessage);
            }
        }
        catch (Exception ex)
        {
            if (!_closing)
            {
                MarkFailed(task, generation, Loc.Message("Main.Message.FailedWithDetail", ex.Message));
            }
        }
        finally
        {
            if (IsCurrent(task, generation))
            {
                task.Cancellation = null;
                cts.Dispose();
            }
        }
    }

    private void MarkFailed(AudioTask task, int generation, LocalizedText message)
    {
        if (!IsCurrent(task, generation) || _closing)
        {
            return;
        }

        task.Status = AudioTaskStatus.Failed;
        task.Error = message;
        task.Progress = 0;
        task.OutputPath = null;
        SetMessage(Loc.Message("Main.Message.Failed", task.FileName, message));
        RefreshTaskPresentation(task);
    }

    private async Task ObserveWorkerAsync(AudioTask task, Task worker)
    {
        try
        {
            await worker;
        }
        catch
        {
            // RunTaskAsync handles its own failures; this is only the completion signal.
        }

        _running = Math.Max(0, _running - 1);
        if (_workerTasks.TryGetValue(task.Id, out Task? current) && ReferenceEquals(current, worker))
        {
            _workerTasks.Remove(task.Id);
        }

        if (_closing || IsDisposed)
        {
            return;
        }

        UpdateResourceLabel();
        UpdateActionButtons();
        StartQueuedTasks();
    }

    private int NextGeneration(AudioTask task)
    {
        int generation = _generations.TryGetValue(task.Id, out int previous) ? previous + 1 : 1;
        _generations[task.Id] = generation;
        return generation;
    }

    private bool IsCurrent(AudioTask task, int generation)
    {
        return _generations.TryGetValue(task.Id, out int current) && current == generation;
    }

    private void OnRetryClick(object? sender, EventArgs e)
    {
        AudioTask? task = SelectedTask;
        if (task is null || task.Status != AudioTaskStatus.Failed || _trimBusy || _closing)
        {
            return;
        }

        NextGeneration(task);
        task.Status = AudioTaskStatus.Queued;
        task.Progress = 0;
        task.Error = null;
        task.OutputPath = null;
        RefreshTaskPresentation(task);
        SetMessage(Loc.Message("Main.Message.RetryQueued", task.FileName));
        StartQueuedTasks();
    }

    private async void OnTrimClick(object? sender, EventArgs e)
    {
        AudioTask? task = SelectedTask;
        if (task is null || _trimBusy || _closing)
        {
            return;
        }

        _trimBusy = true;
        UpdateActionButtons();

        AudioTaskStatus previousStatus = AudioTaskStatus.Queued;
        LocalizedText? previousError = null;
        string? previousOutput = null;
        double previousProgress = 0;
        bool stateSaved = false;
        bool taskHeld = false;

        try
        {
            MediaInfo? info = task.MediaInfo;
            if (info is null)
            {
                SetMessage(Loc.Message("Main.Message.ProbingInfo"));
                using var probeCts = new CancellationTokenSource();
                info = await MediaProbe.ProbeAsync(_ffmpegPath, task.SourcePath, probeCts.Token);
            }

            if (_closing || IsDisposed)
            {
                return;
            }

            if (!info.HasVideo)
            {
                ShowInfo(Loc.T("Main.Message.NoVideo"));
                return;
            }

            previousStatus = task.Status;
            previousError = task.Error;
            previousOutput = task.OutputPath;
            previousProgress = task.Progress;
            stateSaved = true;

            // Stop using the current run for this task. Invalidating the generation before Cancel
            // makes the old worker ignore its late result and keeps the row under this dialog's control.
            NextGeneration(task);
            task.Status = AudioTaskStatus.Held;
            taskHeld = true;
            RefreshTaskPresentation(task);
            SetMessage(Loc.Message("Main.Message.HoldingForTrim"));

            CancellationTokenSource? oldCts = task.Cancellation;
            _workerTasks.TryGetValue(task.Id, out Task? oldWorker);
            try
            {
                oldCts?.Cancel();
            }
            catch
            {
                // Already completed.
            }

            if (oldWorker is not null)
            {
                try
                {
                    await oldWorker;
                }
                catch
                {
                    // Its outcome is deliberately ignored.
                }
            }

            if (_closing || IsDisposed)
            {
                return;
            }

            if (oldCts is not null)
            {
                if (ReferenceEquals(task.Cancellation, oldCts))
                {
                    task.Cancellation = null;
                }

                oldCts.Dispose();
            }

            var form = new TrimForm(info, task.Segments, _previewService, _settings);
            new System.Windows.Interop.WindowInteropHelper(form).Owner = Handle;
            form.ShowDialog();
            if (_closing || IsDisposed)
            {
                return;
            }

            bool confirmed = form.Confirmed;
            List<TimeSegment>? confirmedSegments = form.ConfirmedSegments;
            taskHeld = false;

            if (confirmed)
            {
                task.Segments = confirmedSegments;
                task.MediaInfo = info;
                task.Status = AudioTaskStatus.Queued;
                task.Progress = 0;
                task.Error = null;
                task.OutputPath = null;
                RefreshTaskPresentation(task);
                SetMessage(Loc.Message("Main.Message.TrimConfirmed", task.FileName));
                StartQueuedTasks();
            }
            else
            {
                RestoreTaskAfterTrim(task, previousStatus, previousError, previousOutput, previousProgress);
                RefreshTaskPresentation(task);
                SetMessage(previousStatus == AudioTaskStatus.Processing
                    ? Loc.Message("Main.Message.TrimCancelledRequeued", task.FileName)
                    : Loc.Message("Main.Message.TrimCancelled"));
                StartQueuedTasks();
            }
        }
        catch (OperationCanceledException)
        {
            // Only the lazy probe can be cancelled here, and only while the app is closing.
        }
        catch (MediaProbeException ex)
        {
            if (!_closing && !IsDisposed)
            {
                ShowWarning(ex.LocalizedMessage.Resolve());
            }
        }
        catch (Exception ex)
        {
            if (stateSaved && taskHeld && !_closing && !IsDisposed)
            {
                try
                {
                    task.Cancellation?.Cancel();
                }
                catch
                {
                    // Ignore.
                }

                RestoreTaskAfterTrim(task, previousStatus, previousError, previousOutput, previousProgress);
                RefreshTaskPresentation(task);
                StartQueuedTasks();
            }

            if (!_closing && !IsDisposed)
            {
                ShowWarning(Loc.T("Main.Warning.TrimOpenFailed", ex.Message));
            }
        }
        finally
        {
            _trimBusy = false;
            if (!_closing && !IsDisposed)
            {
                UpdateSelectedDetails();
                UpdateActionButtons();
            }
        }
    }

    private static void RestoreTaskAfterTrim(
        AudioTask task,
        AudioTaskStatus previousStatus,
        LocalizedText? previousError,
        string? previousOutput,
        double previousProgress)
    {
        if (previousStatus == AudioTaskStatus.Processing)
        {
            task.Status = AudioTaskStatus.Queued;
            task.Error = null;
            task.OutputPath = null;
            task.Progress = 0;
            task.Cancellation = null;
            return;
        }

        task.Status = previousStatus;
        task.Error = previousError;
        task.OutputPath = previousOutput;
        task.Progress = previousProgress;
    }

    private void OnLocateClick(object? sender, EventArgs e)
    {
        AudioTask? task = SelectedTask;
        if (task is null || string.IsNullOrEmpty(task.OutputPath))
        {
            return;
        }

        string outputPath = task.OutputPath;
        if (!File.Exists(outputPath))
        {
            SetMessage(Loc.Message("Main.Message.OutputMissing", outputPath));
            UpdateActionButtons();
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{outputPath}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowWarning(Loc.T("Main.Warning.LocateFailed", ex.Message));
        }
    }

    private void OnChooseOutputClick(object? sender, EventArgs e)
    {
        string? initial = !string.IsNullOrWhiteSpace(_settings.OutputDirectory)
            ? _settings.OutputDirectory
            : GetSourceDirectoryHint();
        string? folder = FileBrowserDialog.PickFolder(this, initial);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            _settings.OutputDirectory = folder;
            _settings.Save();
            UpdateOutputDisplay();
            SetMessage(Loc.Message("Main.Message.OutputLocationChanged", _settings.OutputDirectory));
        }
    }

    private void OnDefaultOutputClick(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_settings.OutputDirectory))
        {
            return;
        }

        _settings.OutputDirectory = string.Empty;
        _settings.Save();
        UpdateOutputDisplay();
        SetMessage(Loc.Message("Main.Message.OutputRestored"));
    }

    private void OnOpenOutputClick(object? sender, EventArgs e)
    {
        string? folder = GetOutputFolderForOpen();
        if (string.IsNullOrEmpty(folder))
        {
            SetMessage(Loc.Message("Main.Message.NoOutputFolder"));
            return;
        }

        if (!Directory.Exists(folder))
        {
            SetMessage(Loc.Message("Main.Message.OutputFolderMissing", folder));
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowWarning(Loc.T("Main.Warning.OpenOutputFailed", ex.Message));
        }
    }

    private string? GetOutputFolderForOpen()
    {
        if (!string.IsNullOrWhiteSpace(_settings.OutputDirectory))
        {
            return _settings.OutputDirectory;
        }

        AudioTask? selected = SelectedTask;
        if (selected is not null)
        {
            if (selected.Status == AudioTaskStatus.Completed && !string.IsNullOrEmpty(selected.OutputPath))
            {
                return Path.GetDirectoryName(selected.OutputPath);
            }

            return Path.GetDirectoryName(selected.SourcePath);
        }

        for (int i = _tasks.Count - 1; i >= 0; i--)
        {
            AudioTask task = _tasks[i];
            if (task.Status == AudioTaskStatus.Completed && !string.IsNullOrEmpty(task.OutputPath))
            {
                return Path.GetDirectoryName(task.OutputPath);
            }
        }

        return _tasks.Count > 0 ? Path.GetDirectoryName(_tasks[0].SourcePath) : null;
    }

    private void OnConcurrencyChanged(object? sender, EventArgs e)
    {
        if (_closing)
        {
            return;
        }

        int value = (int)_concurrencyInput.Value;
        if (value == _settings.Concurrency)
        {
            return;
        }

        _settings.Concurrency = value;
        _settings.Save();
        UpdateResourceLabel();
        StartQueuedTasks();
    }

    private void UpdateOutputDisplay()
    {
        string display = string.IsNullOrWhiteSpace(_settings.OutputDirectory)
            ? Loc.T("Main.Settings.OutputDefault")
            : _settings.OutputDirectory;
        _outputTextBox.Text = display;
    }

    private void UpdateTaskItem(AudioTask task)
    {
        if (!_items.TryGetValue(task.Id, out ListViewItem? item))
        {
            return;
        }

        item.Text = task.FileName;
        item.SubItems[1].Text = StatusText(task.Status);
        item.SubItems[2].Text = ProgressText(task);
        item.SubItems[3].Text = task.TrimSummary;
        item.SubItems[4].Text = SummaryText(task);
        item.ForeColor = task.Status == AudioTaskStatus.Failed ? Color.Firebrick : SystemColors.ControlText;
        item.ToolTipText = BuildTaskTooltip(task);
    }

    private void UpdateTaskProgressItem(AudioTask task)
    {
        if (_items.TryGetValue(task.Id, out ListViewItem? item))
        {
            item.SubItems[2].Text = ProgressText(task);
        }
    }

    private void RefreshTaskPresentation(AudioTask task)
    {
        UpdateTaskItem(task);
        if (SelectedTask?.Id == task.Id)
        {
            UpdateSelectedDetails();
        }

        UpdateActionButtons();
    }

    private static string StatusText(AudioTaskStatus status)
    {
        return status switch
        {
            AudioTaskStatus.Queued => Loc.T("Task.Status.Queued"),
            AudioTaskStatus.Held => Loc.T("Task.Status.Held"),
            AudioTaskStatus.Processing => Loc.T("Task.Status.Processing"),
            AudioTaskStatus.Completed => Loc.T("Task.Status.Completed"),
            AudioTaskStatus.Failed => Loc.T("Task.Status.Failed"),
            _ => status.ToString()
        };
    }

    private static string ProgressText(AudioTask task)
    {
        return task.Status switch
        {
            AudioTaskStatus.Processing => Math.Clamp((int)Math.Round(task.Progress), 0, 100) + "%",
            AudioTaskStatus.Completed => "100%",
            _ => "—"
        };
    }

    private static string SummaryText(AudioTask task)
    {
        return task.Status switch
        {
            AudioTaskStatus.Completed => task.OutputPath ?? string.Empty,
            AudioTaskStatus.Failed => task.Error?.Resolve() ?? Loc.T("Task.Error.Fallback"),
            AudioTaskStatus.Processing => Loc.T("Task.Summary.Processing"),
            AudioTaskStatus.Queued => Loc.T("Task.Summary.Queued"),
            AudioTaskStatus.Held => Loc.T("Task.Summary.Held"),
            _ => string.Empty
        };
    }

    private static string BuildTaskTooltip(AudioTask task)
    {
        var sb = new StringBuilder();
        sb.AppendLine(task.SourcePath);
        sb.Append(Loc.T("Task.Tooltip.Status", StatusText(task.Status)));
        sb.Append("    ").Append(Loc.T("Task.Tooltip.Progress", ProgressText(task)));
        if (!string.IsNullOrEmpty(task.TrimSummary))
        {
            sb.AppendLine();
            sb.Append(Loc.T("Task.Tooltip.Trim", task.TrimTooltip));
        }

        if (task.Status == AudioTaskStatus.Failed && task.Error is not null)
        {
            sb.AppendLine();
            sb.Append(Loc.T("Task.Tooltip.Failed", task.Error));
        }

        if (task.Status == AudioTaskStatus.Completed && !string.IsNullOrWhiteSpace(task.OutputPath))
        {
            sb.AppendLine();
            sb.Append(Loc.T("Task.Tooltip.Output", task.OutputPath));
        }

        return sb.ToString();
    }

    private void UpdateSelectedDetails()
    {
        AudioTask? task = SelectedTask;
        if (task is null)
        {
            _detailsBox.Text = Loc.T("Main.Details.NoSelection");
            return;
        }

        var sb = new StringBuilder();
        sb.Append(Loc.T("Main.Details.Source", task.SourcePath)).AppendLine();
        sb.Append(Loc.T("Main.Details.Status", StatusText(task.Status)));
        if (task.Status == AudioTaskStatus.Processing)
        {
            sb.Append(Loc.T("Main.Details.ProgressSuffix", ProgressText(task)));
        }

        sb.AppendLine();
        sb.Append(Loc.T("Main.Details.Trim", task.TrimTooltip));
        if (task.Status == AudioTaskStatus.Failed && task.Error is not null)
        {
            sb.AppendLine();
            sb.Append(Loc.T("Main.Details.Failed", task.Error));
        }

        if (task.Status == AudioTaskStatus.Completed && !string.IsNullOrWhiteSpace(task.OutputPath))
        {
            sb.AppendLine();
            sb.Append(Loc.T("Main.Details.Output", task.OutputPath));
        }

        _detailsBox.Text = sb.ToString();
    }

    private void UpdateActionButtons()
    {
        if (_trimButton is null)
        {
            return;
        }

        AudioTask? task = SelectedTask;
        _trimButton.Enabled = task is not null && !_trimBusy && !_closing;
        _retryButton.Enabled = task is not null &&
                               task.Status == AudioTaskStatus.Failed &&
                               !_trimBusy &&
                               !_closing;
        _locateButton.Enabled = task is not null &&
                                task.Status == AudioTaskStatus.Completed &&
                                !string.IsNullOrEmpty(task.OutputPath) &&
                                File.Exists(task.OutputPath) &&
                                !_closing;
    }

    private void UpdateResourceLabel()
    {
        long bytes = ProcessTracker.CurrentProcessWorkingSetBytes() + ProcessTracker.TrackedWorkingSetBytes();
        long megabytes = (bytes + 512L * 1024) / (1024L * 1024);
        string text = Loc.T("Main.Resource.Label", _running, _settings.Concurrency, megabytes);
        if (_resourceLabel.Text != text)
        {
            _resourceLabel.Text = text;
        }
    }

    private void SetMessage(LocalizedText message)
    {
        _statusMessage = message ?? Loc.Message("Main.Status.Label.Default");
        UpdateMessageLabel();
    }

    private void UpdateMessageLabel()
    {
        string full = _statusMessage.Resolve();
        string display = full.Length <= 150 ? full : full[..147] + "…";
        _messageLabel.Text = display;
        _messageLabel.ToolTipText = full;
    }

    private void LayoutColumns()
    {
        if (_taskList.Columns.Count < 5)
        {
            return;
        }

        int width = _taskList.ClientSize.Width;
        if (width <= 0)
        {
            return;
        }

        Font font = _taskList.Font;
        int MeasureWidth(string text) => TextRenderer.MeasureText(text, font).Width;

        int statusWidth = MeasureWidth(Loc.T("Main.Column.Status"));
        foreach (string key in new[]
                 {
                     "Task.Status.Queued",
                     "Task.Status.Held",
                     "Task.Status.Processing",
                     "Task.Status.Completed",
                     "Task.Status.Failed"
                 })
        {
            statusWidth = Math.Max(statusWidth, MeasureWidth(Loc.T(key)));
        }

        statusWidth += 28;

        int progressWidth = Math.Max(
            MeasureWidth(Loc.T("Main.Column.Progress")),
            MeasureWidth("100%")) + 28;

        int trimWidth = Math.Max(
            MeasureWidth(Loc.T("Main.Column.Trim")),
            Math.Max(
                MeasureWidth(Loc.T("Task.Trim.Untrimmed")),
                Math.Max(
                    MeasureWidth(Loc.T("Task.Trim.TrimmedOne")),
                    MeasureWidth(Loc.T("Task.Trim.TrimmedMany", 99))))) + 28;

        int reserved = SystemInformation.VerticalScrollBarWidth + 8;
        int fixedWidth = statusWidth + progressWidth + trimWidth;
        int available = Math.Max(320, width - fixedWidth - reserved);
        int fileWidth = Math.Max(160, (int)(available * 0.42));
        int infoWidth = Math.Max(140, available - fileWidth);
        int overflow = fileWidth + infoWidth + fixedWidth + reserved - width;
        if (overflow > 0)
        {
            int infoReduction = Math.Min(overflow, Math.Max(0, infoWidth - 100));
            infoWidth -= infoReduction;
            overflow -= infoReduction;
            fileWidth = Math.Max(100, fileWidth - overflow);
        }

        _taskList.BeginUpdate();
        try
        {
            // Reset widths first so a language switch cannot transiently exceed the
            // list width and leave a stale horizontal scrollbar behind.
            for (int i = 0; i < _taskList.Columns.Count; i++)
            {
                _taskList.Columns[i].Width = 0;
            }

            _taskList.Columns[0].Width = fileWidth;
            _taskList.Columns[1].Width = statusWidth;
            _taskList.Columns[2].Width = progressWidth;
            _taskList.Columns[3].Width = trimWidth;
            _taskList.Columns[4].Width = infoWidth;
        }
        finally
        {
            _taskList.EndUpdate();
        }
    }

    private void ShowInfo(string message)
    {
        MessageDialog.ShowInfo(this, message);
    }

    private void ShowWarning(string message)
    {
        MessageDialog.ShowWarning(this, message);
    }

    private sealed class BufferedListView : ListView
    {
        public BufferedListView()
        {
            DoubleBuffered = true;
        }
    }
}
