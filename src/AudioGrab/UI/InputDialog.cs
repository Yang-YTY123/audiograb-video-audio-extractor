using AudioGrab.Localization;

namespace AudioGrab.UI;

/// <summary>Localized single-line input dialog (used for creating a new folder).</summary>
internal static class InputDialog
{
    public static bool Show(
        IWin32Window owner,
        string title,
        string prompt,
        string initialValue,
        out string value)
    {
        using var dialog = new InputDialogForm(title, prompt, initialValue);
        DialogResult result = dialog.ShowDialog(owner);
        value = dialog.Value;
        return result == DialogResult.OK;
    }

    private sealed class InputDialogForm : Form
    {
        private readonly TextBox _input;

        public string Value { get; private set; } = "";

        public InputDialogForm(string title, string prompt, string initialValue)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowIcon = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = SystemColors.Control;
            Font = SystemFonts.MessageBoxFont ?? SystemFonts.DefaultFont;

            float scale;
            using (Graphics graphics = CreateGraphics())
            {
                scale = Math.Max(1f, graphics.DpiX / 96f);
            }

            var root = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding((int)(14f * scale)),
                BackColor = SystemColors.Control
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var promptLabel = new Label
            {
                AutoSize = true,
                Text = prompt,
                UseMnemonic = false,
                Margin = new Padding(0, 0, 0, (int)(6f * scale))
            };

            _input = new TextBox
            {
                Width = (int)(340f * scale),
                Text = initialValue,
                Margin = new Padding(0, 0, 0, (int)(10f * scale))
            };
            TextBoxMenu.Attach(_input);

            var buttonPanel = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0)
            };

            var okButton = new Button
            {
                Text = Loc.T("Dialog.Button.OK"),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size((int)(78f * scale), (int)(27f * scale)),
                Padding = new Padding((int)(7f * scale), (int)(2f * scale), (int)(7f * scale), (int)(2f * scale)),
                Margin = new Padding(0, 0, (int)(8f * scale), 0),
                UseVisualStyleBackColor = true
            };
            var cancelButton = new Button
            {
                Text = Loc.T("Dialog.Button.Cancel"),
                DialogResult = DialogResult.Cancel,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size((int)(78f * scale), (int)(27f * scale)),
                Padding = new Padding((int)(7f * scale), (int)(2f * scale), (int)(7f * scale), (int)(2f * scale)),
                Margin = new Padding(0),
                UseVisualStyleBackColor = true
            };

            okButton.Click += OnOkClick;
            buttonPanel.Controls.Add(okButton);
            buttonPanel.Controls.Add(cancelButton);

            root.Controls.Add(promptLabel, 0, 0);
            root.Controls.Add(_input, 0, 1);
            root.Controls.Add(buttonPanel, 0, 2);

            Controls.Add(root);
            AcceptButton = okButton;
            CancelButton = cancelButton;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Shown += (_, _) =>
            {
                _input.Focus();
                _input.SelectAll();
            };
        }

        private void OnOkClick(object? sender, EventArgs e)
        {
            string candidate = _input.Text.Trim();
            if (candidate.Length == 0)
            {
                MessageDialog.ShowWarning(this, Loc.T("Dialog.Input.EmptyName"));
                return;
            }

            if (candidate is "." or ".." ||
                candidate.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                MessageDialog.ShowWarning(this, Loc.T("Dialog.Input.InvalidName"));
                return;
            }

            Value = candidate;
            DialogResult = DialogResult.OK;
        }
    }
}
