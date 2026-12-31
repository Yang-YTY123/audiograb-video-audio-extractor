using AudioGrab.Localization;

namespace AudioGrab.UI;

/// <summary>
/// A small native-style dialog used instead of the OS message box: its caption and buttons
/// use AudioGrab's current language even when Windows uses a different one.
/// </summary>
internal static class MessageDialog
{
    public static void ShowInfo(IWin32Window? owner, string message)
    {
        Show(owner, Loc.T("App.Name"), message, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    public static void ShowWarning(IWin32Window? owner, string message)
    {
        Show(owner, Loc.T("App.Name"), message, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    public static void ShowError(IWin32Window? owner, string message)
    {
        Show(owner, Loc.T("App.Name"), message, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    public static bool AskYesNo(IWin32Window? owner, string message)
    {
        return Show(owner, Loc.T("App.Name"), message, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
    }

    private static DialogResult Show(
        IWin32Window? owner,
        string title,
        string message,
        MessageBoxButtons buttons,
        MessageBoxIcon icon)
    {
        using var dialog = new MessageDialogForm(title, message, buttons, icon);
        return owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
    }

    private sealed class MessageDialogForm : Form
    {
        private readonly Button _acceptButton;

        public MessageDialogForm(string title, string message, MessageBoxButtons buttons, MessageBoxIcon icon)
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

            int textWidth = (int)(430f * scale);
            Size measured = TextRenderer.MeasureText(
                message,
                Font,
                new Size(textWidth, 10000),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
            int labelHeight = Math.Max(measured.Height, Font.Height) + (int)(4f * scale);

            var root = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 2,
                Padding = new Padding((int)(14f * scale)),
                BackColor = SystemColors.Control
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            int textColumn = 0;
            Icon? iconImage = icon switch
            {
                MessageBoxIcon.Error => SystemIcons.Error,
                MessageBoxIcon.Warning => SystemIcons.Warning,
                MessageBoxIcon.Question => SystemIcons.Question,
                MessageBoxIcon.Information => SystemIcons.Information,
                _ => null
            };

            if (iconImage is not null)
            {
                int iconSize = (int)(32f * scale);
                var iconBox = new PictureBox
                {
                    Size = new Size(iconSize, iconSize),
                    SizeMode = PictureBoxSizeMode.StretchImage,
                    Image = iconImage.ToBitmap(),
                    Margin = new Padding(0, 0, (int)(12f * scale), 0),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left
                };
                root.Controls.Add(iconBox, 0, 0);
                textColumn = 1;
            }

            var label = new Label
            {
                AutoSize = false,
                Size = new Size(textWidth, labelHeight),
                Text = message,
                UseMnemonic = false,
                TextAlign = ContentAlignment.TopLeft,
                ForeColor = SystemColors.ControlText,
                BackColor = SystemColors.Control,
                Margin = new Padding(0),
                Anchor = AnchorStyles.Top | AnchorStyles.Left
            };
            root.Controls.Add(label, textColumn, 0);

            var buttonPanel = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0, (int)(12f * scale), 0, 0),
                Anchor = AnchorStyles.Right
            };

            _acceptButton = CreateButton(Loc.T("Dialog.Button.OK"), DialogResult.OK, scale);
            if (buttons == MessageBoxButtons.YesNo)
            {
                Button yesButton = CreateButton(Loc.T("Dialog.Button.Yes"), DialogResult.Yes, scale);
                Button noButton = CreateButton(Loc.T("Dialog.Button.No"), DialogResult.No, scale);
                buttonPanel.Controls.Add(yesButton);
                buttonPanel.Controls.Add(noButton);
                AcceptButton = noButton;
                CancelButton = noButton;
            }
            else
            {
                buttonPanel.Controls.Add(_acceptButton);
                AcceptButton = _acceptButton;
                CancelButton = _acceptButton;
            }

            root.Controls.Add(buttonPanel, 0, 1);
            root.SetColumnSpan(buttonPanel, root.ColumnCount);

            Controls.Add(root);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
        }

        private static Button CreateButton(string text, DialogResult result, float scale)
        {
            return new Button
            {
                Text = text,
                DialogResult = result,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size((int)(78f * scale), (int)(27f * scale)),
                Padding = new Padding((int)(7f * scale), (int)(2f * scale), (int)(7f * scale), (int)(2f * scale)),
                Margin = new Padding((int)(8f * scale), 0, 0, 0),
                UseVisualStyleBackColor = true
            };
        }
    }
}
