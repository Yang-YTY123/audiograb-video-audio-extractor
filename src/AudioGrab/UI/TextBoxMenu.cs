using AudioGrab.Localization;

namespace AudioGrab.UI;

/// <summary>
/// Replaces the OS text-box context menu with an app-localized one, so right-click menus
/// follow AudioGrab's own language rather than the Windows display language.
/// </summary>
internal static class TextBoxMenu
{
    public static void Attach(TextBoxBase? textBox)
    {
        if (textBox is null || textBox.ContextMenuStrip is not null)
        {
            return;
        }

        var menu = new ContextMenuStrip();
        var undo = new ToolStripMenuItem();
        var cut = new ToolStripMenuItem();
        var copy = new ToolStripMenuItem();
        var paste = new ToolStripMenuItem();
        var selectAll = new ToolStripMenuItem();

        menu.Items.AddRange(new ToolStripItem[]
        {
            undo,
            new ToolStripSeparator(),
            cut,
            copy,
            paste,
            new ToolStripSeparator(),
            selectAll
        });

        menu.Opening += (_, _) =>
        {
            undo.Text = Loc.T("Menu.Undo");
            cut.Text = Loc.T("Menu.Cut");
            copy.Text = Loc.T("Menu.Copy");
            paste.Text = Loc.T("Menu.Paste");
            selectAll.Text = Loc.T("Menu.SelectAll");

            bool editable = !textBox.ReadOnly;
            undo.Enabled = editable && textBox.CanUndo;
            cut.Enabled = editable && textBox.SelectionLength > 0;
            copy.Enabled = textBox.SelectionLength > 0;
            paste.Enabled = editable;
            selectAll.Enabled = textBox.TextLength > 0;
        };

        undo.Click += (_, _) => textBox.Undo();
        cut.Click += (_, _) => textBox.Cut();
        copy.Click += (_, _) => textBox.Copy();
        paste.Click += (_, _) => textBox.Paste();
        selectAll.Click += (_, _) => textBox.SelectAll();

        textBox.ContextMenuStrip = menu;
    }
}
