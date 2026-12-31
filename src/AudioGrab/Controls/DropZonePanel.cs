using System.Drawing.Drawing2D;
using AudioGrab.Localization;

namespace AudioGrab.Controls;

/// <summary>The large, plain drag-and-drop area at the top of the main window.</summary>
public sealed class DropZonePanel : Panel
{
    public DropZonePanel()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        BackColor = SystemColors.Window;
        ApplyLanguage();
    }

    public void ApplyLanguage()
    {
        AccessibleName = Loc.T("Main.DropZone.AccessibleName");
        AccessibleDescription = Loc.T("Main.DropZone.AccessibleDescription");
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        using var border = new Pen(SystemColors.ControlDark)
        {
            DashStyle = DashStyle.Dash
        };
        e.Graphics.DrawRectangle(border, 2, 2, Math.Max(0, Width - 5), Math.Max(0, Height - 5));

        if (Width < 40 || Height < 30)
        {
            return;
        }

        string title = Loc.T("Main.DropZone.Title");
        string subtitle = Loc.T("Main.DropZone.Subtitle");

        using var titleFont = new Font(Font.FontFamily, 15f, FontStyle.Regular, GraphicsUnit.Point);
        using var subtitleFont = new Font(Font.FontFamily, 9f, FontStyle.Regular, GraphicsUnit.Point);

        int textWidth = Math.Max(10, Width - 24);
        Size titleSize = TextRenderer.MeasureText(
            e.Graphics,
            title,
            titleFont,
            new Size(textWidth, Height),
            TextFormatFlags.SingleLine);
        Size subtitleSize = TextRenderer.MeasureText(
            e.Graphics,
            subtitle,
            subtitleFont,
            new Size(textWidth, Height),
            TextFormatFlags.SingleLine);

        int gap = 4;
        int totalHeight = titleSize.Height + gap + subtitleSize.Height;
        int top = Math.Max(6, (Height - totalHeight) / 2);

        TextRenderer.DrawText(
            e.Graphics,
            title,
            titleFont,
            new Rectangle(12, top, textWidth, titleSize.Height),
            SystemColors.ControlText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(
            e.Graphics,
            subtitle,
            subtitleFont,
            new Rectangle(12, top + titleSize.Height + gap, textWidth, subtitleSize.Height),
            SystemColors.GrayText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.EndEllipsis);
    }
}
