using System.Globalization;
using AudioGrab.Core;
using AudioGrab.Localization;

namespace AudioGrab.UI;

internal enum FileBrowserMode
{
    Files,
    Folder
}

/// <summary>
/// Native-style file/folder picker owned by AudioGrab. Unlike the Windows common dialogs,
/// every caption, label, and button follows AudioGrab's own interface language.
/// </summary>
internal sealed class FileBrowserDialog : Form
{
    private readonly FileBrowserMode _mode;
    private readonly TextBox _pathBox;
    private readonly ComboBox _driveBox;
    private readonly Button _upButton;
    private readonly Button _acceptButton;
    private readonly ListView _list;
    private readonly TextBox? _fileNameBox;
    private string _currentDirectory = "";
    private bool _fileNameEdited;
    private bool _suppressFileNameText;
    private bool _suppressDriveChange;

    private readonly record struct Entry(
        string FullPath,
        string Name,
        bool IsDirectory,
        DateTime Modified,
        long Size);

    public string[] SelectedPaths { get; private set; } = Array.Empty<string>();

    public static string[]? PickVideos(IWin32Window owner, string? initialDirectory)
    {
        using var dialog = new FileBrowserDialog(FileBrowserMode.Files, initialDirectory);
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.SelectedPaths : null;
    }

    public static string? PickFolder(IWin32Window owner, string? initialDirectory)
    {
        using var dialog = new FileBrowserDialog(FileBrowserMode.Folder, initialDirectory);
        return dialog.ShowDialog(owner) == DialogResult.OK && dialog.SelectedPaths.Length > 0
            ? dialog.SelectedPaths[0]
            : null;
    }

    private FileBrowserDialog(FileBrowserMode mode, string? initialDirectory)
    {
        _mode = mode;
        Font = SystemFonts.MessageBoxFont ?? SystemFonts.DefaultFont;
        Text = Loc.T(mode == FileBrowserMode.Files ? "Dialog.SelectVideosTitle" : "Dialog.SelectFolderTitle");
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowIcon = false;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(820, 520);
        MinimumSize = new Size(620, 380);
        BackColor = SystemColors.Control;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = mode == FileBrowserMode.Files ? 5 : 4,
            Padding = new Padding(10),
            BackColor = SystemColors.Control
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < root.RowCount - 1; i++)
        {
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        root.RowStyles.Insert(2, new RowStyle(SizeType.Percent, 100));

        var pathRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 6),
            BackColor = SystemColors.Control
        };
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var folderLabel = new Label
        {
            Text = Loc.T("Dialog.Label.Folder"),
            AutoSize = true,
            UseMnemonic = false,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 6, 0)
        };
        _pathBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            AccessibleName = Loc.T("Dialog.Label.Folder")
        };
        _pathBox.KeyDown += OnPathKeyDown;
        TextBoxMenu.Attach(_pathBox);
        pathRow.Controls.Add(folderLabel, 0, 0);
        pathRow.Controls.Add(_pathBox, 1, 0);

        var driveRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, 6),
            BackColor = SystemColors.Control
        };
        var drivesLabel = new Label
        {
            Text = Loc.T("Dialog.Label.Drives"),
            AutoSize = true,
            UseMnemonic = false,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 4, 6, 0)
        };
        _driveBox = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 260,
            Margin = new Padding(0, 0, 8, 0),
            AccessibleName = Loc.T("Dialog.Label.Drives")
        };
        _driveBox.SelectedIndexChanged += OnDriveChanged;

        _upButton = CreateButton(Loc.T("Dialog.Button.Up"), 80);
        _upButton.Margin = new Padding(0);
        _upButton.Click += OnUpClick;
        driveRow.Controls.Add(drivesLabel);
        driveRow.Controls.Add(_driveBox);
        driveRow.Controls.Add(_upButton);

        _list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = mode == FileBrowserMode.Files,
            BorderStyle = BorderStyle.FixedSingle,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            UseCompatibleStateImageBehavior = false,
            Margin = new Padding(0, 0, 0, 6)
        };
        _list.Columns.Add(Loc.T("Dialog.Column.Name"), 300);
        _list.Columns.Add(Loc.T("Dialog.Column.Modified"), 150);
        _list.Columns.Add(Loc.T("Dialog.Column.Size"), 85);
        _list.DoubleClick += OnListDoubleClick;
        _list.SelectedIndexChanged += OnListSelectionChanged;
        _list.KeyDown += OnListKeyDown;
        _list.Resize += (_, _) => LayoutColumns();

        TableLayoutPanel? fileNameRow = null;
        if (mode == FileBrowserMode.Files)
        {
            fileNameRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 6),
                BackColor = SystemColors.Control
            };
            fileNameRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            fileNameRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            var fileNameLabel = new Label
            {
                Text = Loc.T("Dialog.Label.FileName"),
                AutoSize = true,
                UseMnemonic = false,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 0, 6, 0)
            };
            _fileNameBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                AccessibleName = Loc.T("Dialog.Label.FileName")
            };
            _fileNameBox.TextChanged += (_, _) =>
            {
                if (!_suppressFileNameText)
                {
                    _fileNameEdited = true;
                }
            };
            TextBoxMenu.Attach(_fileNameBox);
            fileNameRow.Controls.Add(fileNameLabel, 0, 0);
            fileNameRow.Controls.Add(_fileNameBox, 1, 0);
        }

        var buttonRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0),
            BackColor = SystemColors.Control
        };
        buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var leftButtons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0)
        };
        var newFolderButton = CreateButton(Loc.T("Dialog.Button.NewFolder"), 100);
        newFolderButton.Margin = new Padding(0);
        newFolderButton.Click += OnNewFolderClick;
        leftButtons.Controls.Add(newFolderButton);

        var rightButtons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0)
        };
        _acceptButton = CreateButton(
            Loc.T(mode == FileBrowserMode.Files ? "Dialog.Button.Open" : "Dialog.Button.SelectFolder"),
            96);
        _acceptButton.Margin = new Padding(0, 0, 8, 0);
        _acceptButton.Click += (_, _) => AcceptSelection();
        var cancelButton = CreateButton(Loc.T("Dialog.Button.Cancel"), 80);
        cancelButton.DialogResult = DialogResult.Cancel;
        cancelButton.Margin = new Padding(0);
        rightButtons.Controls.Add(_acceptButton);
        rightButtons.Controls.Add(cancelButton);

        buttonRow.Controls.Add(leftButtons, 0, 0);
        buttonRow.Controls.Add(rightButtons, 2, 0);

        root.Controls.Add(pathRow, 0, 0);
        root.Controls.Add(driveRow, 0, 1);
        root.Controls.Add(_list, 0, 2);
        if (fileNameRow is not null)
        {
            root.Controls.Add(fileNameRow, 0, 3);
            root.Controls.Add(buttonRow, 0, 4);
        }
        else
        {
            root.Controls.Add(buttonRow, 0, 3);
        }

        Controls.Add(root);
        AcceptButton = _acceptButton;
        CancelButton = cancelButton;
        Load += (_, _) => LoadInitialDirectory(initialDirectory);
        Shown += (_, _) =>
        {
            if (_fileNameBox is not null)
            {
                _fileNameBox.Focus();
            }
            else
            {
                _list.Focus();
            }
        };
    }

    private static Button CreateButton(string text, int minimumWidth)
    {
        return new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(minimumWidth, 27),
            Padding = new Padding(7, 2, 7, 2),
            UseVisualStyleBackColor = true
        };
    }

    private void LoadInitialDirectory(string? initialDirectory)
    {
        string start = ResolveStartDirectory(initialDirectory);
        if (!NavigateTo(start, true, showError: false))
        {
            string root = GetSystemRoot();
            NavigateTo(root, true, showError: true);
        }
    }

    private static string ResolveStartDirectory(string? requested)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(requested))
            {
                string candidate = Path.GetFullPath(requested.Trim().Trim('"'));
                while (!Directory.Exists(candidate))
                {
                    if (File.Exists(candidate))
                    {
                        string? fileParent = Path.GetDirectoryName(candidate);
                        if (string.IsNullOrEmpty(fileParent))
                        {
                            break;
                        }

                        candidate = fileParent;
                        continue;
                    }

                    string? parent = Path.GetDirectoryName(candidate);
                    if (string.IsNullOrEmpty(parent) ||
                        string.Equals(parent, candidate, StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }

                    candidate = parent;
                }

                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }
        }
        catch
        {
            // Fall through to the standard user folders.
        }

        foreach (Environment.SpecialFolder folder in new[]
                 {
                     Environment.SpecialFolder.MyVideos,
                     Environment.SpecialFolder.DesktopDirectory,
                     Environment.SpecialFolder.UserProfile
                 })
        {
            string path = Environment.GetFolderPath(folder);
            if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
            {
                return path;
            }
        }

        return GetSystemRoot();
    }

    private static string GetSystemRoot()
    {
        string? root = Path.GetPathRoot(Environment.SystemDirectory) ??
                       Path.GetPathRoot(Environment.CurrentDirectory);
        return string.IsNullOrEmpty(root) ? Environment.CurrentDirectory : root;
    }

    private void LoadDrives()
    {
        _suppressDriveChange = true;
        try
        {
            _driveBox.Items.Clear();
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                try
                {
                    _driveBox.Items.Add(drive.Name);
                }
                catch
                {
                    // Ignore drives that cannot be queried.
                }
            }
        }
        catch
        {
            // Leave the list empty; typed paths still work.
        }
        finally
        {
            _suppressDriveChange = false;
        }
    }

    private bool NavigateTo(string path, bool resetFileName = true, bool showError = true)
    {
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path.Trim().Trim('"'));
        }
        catch
        {
            if (showError)
            {
                MessageDialog.ShowWarning(this, Loc.T("Dialog.Picker.Error.Navigate", path));
            }

            return false;
        }

        if (!Directory.Exists(fullPath))
        {
            if (showError)
            {
                MessageDialog.ShowWarning(this, Loc.T("Dialog.Picker.Error.NotFound", fullPath));
            }

            return false;
        }

        List<Entry> entries;
        try
        {
            entries = EnumerateEntries(fullPath);
        }
        catch (Exception ex)
        {
            if (showError)
            {
                MessageDialog.ShowWarning(this, Loc.T("Dialog.Picker.Error.Navigate", ex.Message));
            }

            return false;
        }

        _currentDirectory = fullPath;
        _pathBox.Text = fullPath;

        SelectDriveForPath(fullPath);
        _upButton.Enabled = Directory.GetParent(fullPath) is not null;

        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();
            foreach (Entry entry in entries)
            {
                var item = new ListViewItem(entry.IsDirectory ? entry.Name + Path.DirectorySeparatorChar : entry.Name)
                {
                    Tag = entry
                };
                item.SubItems.Add(entry.Modified.ToString("g", CultureInfo.CurrentCulture));
                item.SubItems.Add(entry.IsDirectory ? "" : AudioTask.FormatFileSize(entry.Size));
                _list.Items.Add(item);
            }
        }
        finally
        {
            _list.EndUpdate();
        }

        if (_fileNameBox is not null && (resetFileName || !_fileNameEdited))
        {
            _fileNameEdited = false;
            SetFileNameText("");
        }

        LayoutColumns();
        return true;
    }

    private List<Entry> EnumerateEntries(string directory)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            ReturnSpecialDirectories = false
        };

        var entries = new List<Entry>();
        foreach (string folder in Directory.EnumerateDirectories(directory, "*", options))
        {
            try
            {
                var info = new DirectoryInfo(folder);
                entries.Add(new Entry(info.FullName, info.Name, true, info.LastWriteTime, 0));
            }
            catch
            {
                // Skip entries that cannot be read.
            }
        }

        if (_mode == FileBrowserMode.Files)
        {
            foreach (string file in Directory.EnumerateFiles(directory, "*", options))
            {
                if (!VideoFiles.IsSupported(file))
                {
                    continue;
                }

                try
                {
                    var info = new FileInfo(file);
                    entries.Add(new Entry(info.FullName, info.Name, false, info.LastWriteTime, info.Length));
                }
                catch
                {
                    // Skip entries that cannot be read.
                }
            }
        }

        entries.Sort((left, right) =>
        {
            int byKind = right.IsDirectory.CompareTo(left.IsDirectory);
            return byKind != 0
                ? byKind
                : StringComparer.CurrentCultureIgnoreCase.Compare(left.Name, right.Name);
        });
        return entries;
    }

    private void SelectDriveForPath(string path)
    {
        string? root = Path.GetPathRoot(path);
        _suppressDriveChange = true;
        try
        {
            _driveBox.SelectedIndex = -1;
            if (!string.IsNullOrEmpty(root))
            {
                for (int i = 0; i < _driveBox.Items.Count; i++)
                {
                    if (string.Equals(_driveBox.Items[i] as string, root, StringComparison.OrdinalIgnoreCase))
                    {
                        _driveBox.SelectedIndex = i;
                        break;
                    }
                }
            }
        }
        finally
        {
            _suppressDriveChange = false;
        }
    }

    private void LayoutColumns()
    {
        if (_list.Columns.Count != 3)
        {
            return;
        }

        int fixedWidth = 150 + 85 + SystemInformation.VerticalScrollBarWidth + 6;
        _list.Columns[0].Width = Math.Max(200, _list.ClientSize.Width - fixedWidth);
        _list.Columns[1].Width = 150;
        _list.Columns[2].Width = 85;
    }

    private void SetFileNameText(string text)
    {
        if (_fileNameBox is null)
        {
            return;
        }

        _suppressFileNameText = true;
        try
        {
            _fileNameBox.Text = text;
        }
        finally
        {
            _suppressFileNameText = false;
        }
    }

    private Entry? SelectedEntry()
    {
        return _list.SelectedItems.Count > 0 && _list.SelectedItems[0].Tag is Entry entry
            ? entry
            : null;
    }

    private void OnPathKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Enter)
        {
            return;
        }

        e.Handled = true;
        e.SuppressKeyPress = true;
        string typed = _pathBox.Text.Trim().Trim('"');
        if (_mode == FileBrowserMode.Files)
        {
            try
            {
                string full = Path.GetFullPath(typed);
                if (File.Exists(full))
                {
                    string? directory = Path.GetDirectoryName(full);
                    if (directory is not null && NavigateTo(directory, true))
                    {
                        _fileNameEdited = false;
                        SetFileNameText(Path.GetFileName(full));
                    }

                    return;
                }
            }
            catch
            {
                // Let NavigateTo report the invalid path.
            }
        }

        NavigateTo(typed);
    }

    private void OnDriveChanged(object? sender, EventArgs e)
    {
        if (_suppressDriveChange || _driveBox.SelectedItem is not string root)
        {
            return;
        }

        NavigateTo(root);
    }

    private void OnUpClick(object? sender, EventArgs e)
    {
        string? parent = Directory.GetParent(_currentDirectory)?.FullName;
        if (parent is not null)
        {
            NavigateTo(parent);
        }
    }

    private void OnNewFolderClick(object? sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(_currentDirectory))
        {
            return;
        }

        string baseName = Loc.T("Dialog.NewFolder.DefaultName");
        string candidate = baseName;
        for (int i = 2; Directory.Exists(Path.Combine(_currentDirectory, candidate)); i++)
        {
            candidate = baseName + " (" + i.ToString(CultureInfo.CurrentCulture) + ")";
        }

        if (!InputDialog.Show(
                this,
                Loc.T("Dialog.NewFolder.Title"),
                Loc.T("Dialog.NewFolder.Prompt"),
                candidate,
                out string folderName))
        {
            return;
        }

        if (folderName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            MessageDialog.ShowWarning(this, Loc.T("Dialog.FolderPicker.Error.InvalidName"));
            return;
        }

        string target = Path.Combine(_currentDirectory, folderName);
        if (Directory.Exists(target))
        {
            MessageDialog.ShowWarning(this, Loc.T("Dialog.FolderPicker.Error.Exists", folderName));
            return;
        }

        try
        {
            Directory.CreateDirectory(target);
        }
        catch (Exception ex)
        {
            MessageDialog.ShowWarning(this, Loc.T("Dialog.FolderPicker.Error.Create", ex.Message));
            return;
        }

        NavigateTo(target);
    }

    private void OnListSelectionChanged(object? sender, EventArgs e)
    {
        if (_mode == FileBrowserMode.Folder)
        {
            if (_list.SelectedItems.Count == 1 && _list.SelectedItems[0].Tag is Entry folder && folder.IsDirectory)
            {
                _pathBox.Text = folder.FullPath;
            }

            return;
        }

        _fileNameEdited = false;
        if (_list.SelectedItems.Count == 1 && _list.SelectedItems[0].Tag is Entry entry)
        {
            SetFileNameText(entry.IsDirectory ? "" : entry.Name);
        }
        else if (_list.SelectedItems.Count > 1)
        {
            SetFileNameText("");
        }
    }

    private void OnListDoubleClick(object? sender, EventArgs e)
    {
        Entry? entry = SelectedEntry();
        if (entry is null)
        {
            return;
        }

        if (entry.Value.IsDirectory)
        {
            NavigateTo(entry.Value.FullPath);
        }
        else if (_mode == FileBrowserMode.Files)
        {
            AcceptSelection();
        }
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Enter)
        {
            return;
        }

        e.Handled = true;
        e.SuppressKeyPress = true;
        Entry? entry = SelectedEntry();
        if (entry is { IsDirectory: true } && _mode == FileBrowserMode.Files)
        {
            NavigateTo(entry.Value.FullPath);
        }
        else if (entry is { IsDirectory: true } && _mode == FileBrowserMode.Folder)
        {
            _pathBox.Text = entry.Value.FullPath;
            AcceptSelection();
        }
        else
        {
            AcceptSelection();
        }
    }

    private void AcceptSelection()
    {
        if (_mode == FileBrowserMode.Folder)
        {
            string chosen;
            try
            {
                chosen = Path.GetFullPath(_pathBox.Text.Trim().Trim('"'));
            }
            catch
            {
                MessageDialog.ShowWarning(this, Loc.T("Dialog.Picker.Error.Navigate", _pathBox.Text));
                return;
            }

            if (!Directory.Exists(chosen))
            {
                MessageDialog.ShowWarning(this, Loc.T("Dialog.Picker.Error.NotFound", chosen));
                return;
            }

            SelectedPaths = new[] { chosen };
            DialogResult = DialogResult.OK;
            return;
        }

        string typed = (_fileNameBox?.Text ?? "").Trim().Trim('"');
        if (_fileNameEdited && typed.Length > 0)
        {
            AcceptTypedFileName(typed);
            return;
        }

        var selectedFiles = new List<string>();
        Entry? firstDirectory = null;
        foreach (ListViewItem item in _list.SelectedItems)
        {
            if (item.Tag is not Entry entry)
            {
                continue;
            }

            if (entry.IsDirectory)
            {
                firstDirectory ??= entry;
            }
            else
            {
                selectedFiles.Add(entry.FullPath);
            }
        }

        if (selectedFiles.Count > 0)
        {
            foreach (string file in selectedFiles)
            {
                if (!File.Exists(file))
                {
                    MessageDialog.ShowWarning(this, Loc.T("Dialog.Picker.Error.NotFound", file));
                    return;
                }
            }

            SelectedPaths = selectedFiles.ToArray();
            DialogResult = DialogResult.OK;
            return;
        }

        if (firstDirectory is not null)
        {
            _list.SelectedItems.Clear();
            NavigateTo(firstDirectory.Value.FullPath);
            return;
        }

        if (typed.Length > 0)
        {
            AcceptTypedFileName(typed);
            return;
        }

        MessageDialog.ShowWarning(this, Loc.T("Dialog.FilePicker.Error.Select"));
    }

    private void AcceptTypedFileName(string typed)
    {
        string fullPath;
        try
        {
            fullPath = Path.IsPathRooted(typed)
                ? Path.GetFullPath(typed)
                : Path.GetFullPath(Path.Combine(_currentDirectory, typed));
        }
        catch
        {
            MessageDialog.ShowWarning(this, Loc.T("Dialog.Picker.Error.NotFound", typed));
            return;
        }

        if (Directory.Exists(fullPath))
        {
            NavigateTo(fullPath);
            return;
        }

        if (!File.Exists(fullPath))
        {
            MessageDialog.ShowWarning(this, Loc.T("Dialog.Picker.Error.NotFound", fullPath));
            return;
        }

        if (!VideoFiles.IsSupported(fullPath))
        {
            MessageDialog.ShowWarning(this, Loc.T("Dialog.FilePicker.Error.Unsupported", Path.GetFileName(fullPath)));
            return;
        }

        SelectedPaths = new[] { fullPath };
        DialogResult = DialogResult.OK;
    }
}
