using System.ComponentModel;
using System.Drawing.Drawing2D;
using AudioGrab.Core;
using AudioGrab.Localization;

namespace AudioGrab.Controls;

/// <summary>
/// Simplified Jianying-style timeline drawn with GDI+: the axis uses original video time,
/// removed parts stay visible in gray, kept segments are blue, and the first/last kept edges
/// have drag handles to trim the head or tail.
/// </summary>
public sealed class TrimTimeline : Control
{
    private const int SideMargin = 8;
    private const int RulerHeight = 22;
    private const int TrackTop = 29;
    private const int TrackBottomMargin = 8;
    private const float HandleHalfWidth = 3.5f;
    private const float HandleHitHalfWidth = 8f;

    private static readonly double[] TickSteps =
    {
        0.1, 0.2, 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 1800, 3600, 7200
    };

    private static readonly Color KeptFill = Color.FromArgb(213, 231, 255);
    private static readonly Color EmptyFill = Color.FromArgb(234, 234, 234);
    private static readonly Color KeptBorder = Color.FromArgb(78, 111, 150);

    private readonly HashSet<int> _selected = new();
    private TrimProject? _project;
    private double _playhead;
    private int _dragHandle; // 0 = none, 1 = head, 2 = tail
    private bool _dragChanged;

    public event EventHandler<double>? SeekSourceRequested;
    public event EventHandler? SelectionChanged;
    public event EventHandler? ProjectChanged;
    public event EventHandler? HandleDragStarting;
    public event EventHandler? HandleDragCompleted;

    public TrimTimeline()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);
        BackColor = SystemColors.Window;
        TabStop = false;
        ApplyLanguage();
    }

    public void ApplyLanguage()
    {
        AccessibleName = Loc.T("Timeline.AccessibleName");
        AccessibleDescription = Loc.T("Timeline.AccessibleDescription");
        Invalidate();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TrimProject? Project
    {
        get => _project;
        set
        {
            _project = value;
            if (_project is null)
            {
                _selected.Clear();
                _playhead = 0;
            }
            else
            {
                _selected.RemoveWhere(i => i < 0 || i >= _project.Count);
                _playhead = Math.Clamp(_playhead, 0, _project.SourceDuration);
            }

            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double PlayheadSourceSeconds
    {
        get => _playhead;
        set
        {
            double duration = _project?.SourceDuration ?? 0;
            double clamped = Math.Clamp(value, 0, Math.Max(0, duration));
            if (Math.Abs(clamped - _playhead) > 0.0005)
            {
                _playhead = clamped;
                Invalidate();
            }
        }
    }

    public IReadOnlyList<int> SelectedIndices => _selected.OrderBy(i => i).ToList();

    public void SetSelectedIndices(IEnumerable<int> indices, bool raiseEvent)
    {
        var next = new HashSet<int>();
        if (_project is not null)
        {
            foreach (int index in indices)
            {
                if (index >= 0 && index < _project.Count)
                {
                    next.Add(index);
                }
            }
        }

        bool changed = !_selected.SetEquals(next);
        _selected.Clear();
        foreach (int index in next)
        {
            _selected.Add(index);
        }

        if (changed)
        {
            Invalidate();
            if (raiseEvent)
            {
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        Graphics g = e.Graphics;
        g.Clear(BackColor);

        using (var rulerBrush = new SolidBrush(SystemColors.Control))
        {
            g.FillRectangle(rulerBrush, 0, 0, Width, RulerHeight);
        }

        using (var rulerPen = new Pen(SystemColors.ControlDark))
        {
            g.DrawLine(rulerPen, 0, RulerHeight, Width, RulerHeight);
        }

        RectangleF track = TrackRectangle;
        if (_project is null || _project.SourceDuration <= 0)
        {
            using var emptyBrush = new SolidBrush(EmptyFill);
            g.FillRectangle(emptyBrush, track);
            TextRenderer.DrawText(
                g,
                Loc.T("Trim.Time.Reading"),
                Font,
                Rectangle.Round(track),
                SystemColors.GrayText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            return;
        }

        TrimProject project = _project;
        double duration = project.SourceDuration;

        using (var emptyBrush = new SolidBrush(EmptyFill))
        {
            g.FillRectangle(emptyBrush, track);
        }

        DrawRuler(g, duration, track);

        for (int i = 0; i < project.Count; i++)
        {
            TrimSegment segment = project.Segments[i];
            float x1 = SourceToX(segment.SourceStart);
            float x2 = SourceToX(segment.SourceEnd);
            var rect = new RectangleF(x1, track.Top, Math.Max(1.5f, x2 - x1), track.Height);
            bool selected = _selected.Contains(i);

            using (var fill = new SolidBrush(selected ? SystemColors.Highlight : KeptFill))
            {
                g.FillRectangle(fill, rect);
            }

            using (var border = new Pen(selected ? SystemColors.Highlight : KeptBorder))
            {
                g.DrawRectangle(border, rect.X, rect.Y, Math.Max(0, rect.Width - 0.5f), Math.Max(0, rect.Height - 0.5f));
            }

            if (rect.Width >= 11f)
            {
                GraphicsState state = g.Save();
                g.SetClip(rect);
                using var labelBrush = new SolidBrush(selected ? SystemColors.HighlightText : SystemColors.ControlText);
                using var labelFont = new Font(Font.FontFamily, Math.Min(Font.Size, 8.5f), FontStyle.Regular);
                g.DrawString((i + 1).ToString(), labelFont, labelBrush, rect.X + 3, rect.Y + 3);
                g.Restore(state);
            }
        }

        DrawHandle(g, SourceToX(project.Segments[0].SourceStart), track, _dragHandle == 1);
        DrawHandle(g, SourceToX(project.Segments[^1].SourceEnd), track, _dragHandle == 2);

        DrawPlayhead(g, SourceToX(_playhead), track);
    }

    private void DrawRuler(Graphics g, double duration, RectangleF track)
    {
        if (track.Width <= 10)
        {
            return;
        }

        double pixelsPerSecond = track.Width / duration;
        double step = TickSteps[^1];
        foreach (double candidate in TickSteps)
        {
            if (candidate * pixelsPerSecond >= 65)
            {
                step = candidate;
                break;
            }
        }

        double minorStep = step / 5.0;
        using var tickPen = new Pen(SystemColors.ControlDark);
        int minorCount = (int)Math.Floor(duration / minorStep + 0.000001);
        for (int i = 0; i <= minorCount; i++)
        {
            double t = i * minorStep;
            float x = SourceToX(t);
            bool major = i % 5 == 0;
            int height = major ? 7 : 4;
            g.DrawLine(tickPen, x, RulerHeight - height, x, RulerHeight - 1);
        }

        using var textBrush = new SolidBrush(SystemColors.ControlText);
        int majorCount = (int)Math.Floor(duration / step + 0.000001);
        double lastLabelRight = double.NegativeInfinity;
        for (int i = 0; i <= majorCount; i++)
        {
            double t = i * step;
            float x = SourceToX(t);
            string label = step < 1 ? AudioTask.FormatTimePrecise(t) : AudioTask.FormatTime(t);
            SizeF size = g.MeasureString(label, Font);
            float left = x - size.Width / 2;
            if (left < lastLabelRight + 4)
            {
                continue;
            }

            left = Math.Clamp(left, 1, Math.Max(1, Width - size.Width - 1));
            g.DrawString(label, Font, textBrush, left, 2);
            lastLabelRight = left + size.Width;
        }
    }

    private static void DrawHandle(Graphics g, float x, RectangleF track, bool active)
    {
        var bar = new RectangleF(x - HandleHalfWidth, track.Top - 4, HandleHalfWidth * 2, track.Height + 8);
        using (var fill = new SolidBrush(active ? SystemColors.Highlight : SystemColors.ControlDarkDark))
        {
            g.FillRectangle(fill, bar);
        }

        using (var outline = new Pen(SystemColors.ControlText))
        {
            g.DrawRectangle(outline, bar.X, bar.Y, bar.Width, bar.Height);
        }

        using var grip = new Pen(Color.FromArgb(230, 230, 230));
        g.DrawLine(grip, x - 0.8f, bar.Top + 4, x - 0.8f, bar.Bottom - 4);
        g.DrawLine(grip, x + 0.8f, bar.Top + 4, x + 0.8f, bar.Bottom - 4);
    }

    private static void DrawPlayhead(Graphics g, float x, RectangleF track)
    {
        var color = Color.FromArgb(205, 30, 30);
        using var pen = new Pen(color, 1.5f);
        float top = RulerHeight - 5;
        g.DrawLine(pen, x, top, x, track.Bottom + 3);

        using var brush = new SolidBrush(color);
        PointF[] triangle =
        {
            new(x - 4, top - 5),
            new(x + 4, top - 5),
            new(x, top)
        };
        g.FillPolygon(brush, triangle);
    }

    private RectangleF TrackRectangle
    {
        get
        {
            float width = Math.Max(10, Width - SideMargin * 2);
            float height = Math.Max(10, Height - TrackTop - TrackBottomMargin);
            return new RectangleF(SideMargin, TrackTop, width, height);
        }
    }

    private float SourceToX(double sourceSeconds)
    {
        if (_project is null || _project.SourceDuration <= 0)
        {
            return SideMargin;
        }

        float width = Math.Max(10, Width - SideMargin * 2);
        return SideMargin + (float)(sourceSeconds / _project.SourceDuration * width);
    }

    private double TimeAtX(float x)
    {
        if (_project is null || _project.SourceDuration <= 0)
        {
            return 0;
        }

        float width = Math.Max(10, Width - SideMargin * 2);
        double fraction = Math.Clamp((x - SideMargin) / width, 0, 1);
        return fraction * _project.SourceDuration;
    }

    private int FindSegmentAtSource(double sourceTime)
    {
        if (_project is null)
        {
            return -1;
        }

        for (int i = 0; i < _project.Count; i++)
        {
            TrimSegment segment = _project.Segments[i];
            bool inRange = sourceTime >= segment.SourceStart - 0.0005 &&
                           (sourceTime < segment.SourceEnd - 0.0005 || (i == _project.Count - 1 && sourceTime <= segment.SourceEnd + 0.0005));
            if (inRange)
            {
                return i;
            }
        }

        return -1;
    }

    private bool HitHeadHandle(int x, int y)
    {
        if (_project is null)
        {
            return false;
        }

        RectangleF track = TrackRectangle;
        float center = SourceToX(_project.Segments[0].SourceStart);
        return x >= center - HandleHitHalfWidth && x <= center + HandleHitHalfWidth &&
               y >= track.Top - 6 && y <= track.Bottom + 6;
    }

    private bool HitTailHandle(int x, int y)
    {
        if (_project is null)
        {
            return false;
        }

        RectangleF track = TrackRectangle;
        float center = SourceToX(_project.Segments[^1].SourceEnd);
        return x >= center - HandleHitHalfWidth && x <= center + HandleHitHalfWidth &&
               y >= track.Top - 6 && y <= track.Bottom + 6;
    }

    private int HitHandle(int x, int y)
    {
        if (_project is null)
        {
            return 0;
        }

        bool head = HitHeadHandle(x, y);
        bool tail = HitTailHandle(x, y);
        if (head && tail)
        {
            float headX = SourceToX(_project.Segments[0].SourceStart);
            float tailX = SourceToX(_project.Segments[^1].SourceEnd);
            return x <= (headX + tailX) / 2 ? 1 : 2;
        }

        return head ? 1 : tail ? 2 : 0;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || _project is null || _project.Count == 0)
        {
            return;
        }

        int handle = HitHandle(e.X, e.Y);
        if (handle != 0)
        {
            _dragHandle = handle;
            _dragChanged = false;
            Capture = true;
            HandleDragStarting?.Invoke(this, EventArgs.Empty);
            Cursor = Cursors.SizeWE;
            return;
        }

        double clicked = TimeAtX(e.X);
        int segmentIndex = FindSegmentAtSource(clicked);
        if (segmentIndex >= 0)
        {
            SetSelectedIndices(new[] { segmentIndex }, raiseEvent: true);
            TrimSegment segment = _project.Segments[segmentIndex];
            SeekSourceRequested?.Invoke(this, Math.Clamp(clicked, segment.SourceStart, segment.SourceEnd));
            Focus();
        }
        else
        {
            SetSelectedIndices(Array.Empty<int>(), raiseEvent: true);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_project is null)
        {
            return;
        }

        if (_dragHandle == 0)
        {
            Cursor = HitHandle(e.X, e.Y) != 0 ? Cursors.SizeWE : Cursors.Default;
            return;
        }

        double target = TimeAtX(e.X);
        bool changed = _dragHandle == 1
            ? _project.TrimStartTo(target)
            : _project.TrimEndTo(target);

        if (changed)
        {
            _dragChanged = true;
            Invalidate();
            ProjectChanged?.Invoke(this, EventArgs.Empty);
            double boundary = _dragHandle == 1
                ? _project.Segments[0].SourceStart
                : _project.Segments[^1].SourceEnd;
            SeekSourceRequested?.Invoke(this, boundary);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragHandle == 0)
        {
            return;
        }

        bool changed = _dragChanged;
        _dragHandle = 0;
        _dragChanged = false;
        Capture = false;
        Cursor = HitHandle(e.X, e.Y) != 0 ? Cursors.SizeWE : Cursors.Default;
        if (changed)
        {
            HandleDragCompleted?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_dragHandle == 0)
        {
            Cursor = Cursors.Default;
        }
    }
}
