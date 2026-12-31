using System.Globalization;
using AudioGrab.Localization;

namespace AudioGrab.Core;

/// <summary>
/// One kept range of the source video. AllowedStart/AllowedEnd remember how far the range's
/// head/tail can be dragged without restoring material that was deleted as a segment.
/// </summary>
public sealed class TrimSegment
{
    public double SourceStart { get; set; }
    public double SourceEnd { get; set; }
    public double AllowedStart { get; set; }
    public double AllowedEnd { get; set; }

    public double Duration => SourceEnd - SourceStart;

    public TrimSegment Clone() => new()
    {
        SourceStart = SourceStart,
        SourceEnd = SourceEnd,
        AllowedStart = AllowedStart,
        AllowedEnd = AllowedEnd
    };
}

public sealed record TrimSplitInfo(int SegmentIndex, double SourceSplitTime);

/// <summary>
/// Editing model for the trim dialog, mirroring a Jianying-style timeline:
/// split into any number of pieces, delete any pieces while preserving order, and drag the head/tail.
/// Kept pieces are always in source order and are concatenated seamlessly on export.
/// </summary>
public sealed class TrimProject
{
    public const double MinSegmentDuration = 0.10;

    private readonly List<TrimSegment> _segments = new();

    public double SourceDuration { get; private set; }
    public IReadOnlyList<TrimSegment> Segments => _segments;
    public int Count => _segments.Count;

    public double TotalDuration
    {
        get
        {
            double total = 0;
            foreach (TrimSegment segment in _segments)
            {
                total += segment.Duration;
            }

            return total;
        }
    }

    public double HeadAvailable => _segments.Count == 0
        ? 0
        : Math.Max(0, _segments[0].SourceStart - _segments[0].AllowedStart);

    public double TailAvailable
    {
        get
        {
            if (_segments.Count == 0)
            {
                return 0;
            }

            TrimSegment last = _segments[^1];
            return Math.Max(0, last.AllowedEnd - last.SourceEnd);
        }
    }

    public double TimelineCapacity => TotalDuration + HeadAvailable + TailAvailable;

    public bool IsUntrimmed
    {
        get
        {
            if (_segments.Count == 0 || SourceDuration <= 0)
            {
                return _segments.Count == 1 && SourceDuration <= 0;
            }

            var times = new List<TimeSegment>(_segments.Count);
            foreach (TrimSegment segment in _segments)
            {
                times.Add(new TimeSegment(segment.SourceStart, segment.SourceEnd));
            }

            return IsFullCoverage(times, SourceDuration);
        }
    }

    public static TrimProject Create(double sourceDuration, IEnumerable<TimeSegment>? savedSegments = null)
    {
        double duration = Math.Max(0.05, sourceDuration);
        var project = new TrimProject { SourceDuration = duration };

        if (savedSegments is not null)
        {
            var candidates = savedSegments
                .Select(s => new TimeSegment(Math.Clamp(s.StartSeconds, 0, duration), Math.Clamp(s.EndSeconds, 0, duration)))
                .Where(s => s.EndSeconds - s.StartSeconds > 0.02)
                .OrderBy(s => s.StartSeconds)
                .ToList();

            if (candidates.Count > 0)
            {
                foreach (TimeSegment candidate in candidates)
                {
                    project._segments.Add(new TrimSegment
                    {
                        SourceStart = candidate.StartSeconds,
                        SourceEnd = candidate.EndSeconds,
                        AllowedStart = candidate.StartSeconds,
                        AllowedEnd = candidate.EndSeconds
                    });
                }

                return project;
            }
        }

        project.Reset();
        return project;
    }

    public void Reset()
    {
        _segments.Clear();
        _segments.Add(new TrimSegment
        {
            SourceStart = 0,
            SourceEnd = SourceDuration,
            AllowedStart = 0,
            AllowedEnd = SourceDuration
        });
    }

    public List<TrimSegment> ExportState()
    {
        return _segments.Select(s => s.Clone()).ToList();
    }

    public void LoadState(IEnumerable<TrimSegment> state)
    {
        var loaded = new List<TrimSegment>();
        foreach (TrimSegment segment in state.OrderBy(s => s.SourceStart))
        {
            double start = Math.Clamp(segment.SourceStart, 0, SourceDuration);
            double end = Math.Clamp(segment.SourceEnd, 0, SourceDuration);
            if (end - start <= 0.005)
            {
                continue;
            }

            loaded.Add(new TrimSegment
            {
                SourceStart = start,
                SourceEnd = end,
                AllowedStart = Math.Clamp(segment.AllowedStart, 0, start),
                AllowedEnd = Math.Clamp(segment.AllowedEnd, end, SourceDuration)
            });
        }

        if (loaded.Count == 0)
        {
            Reset();
            return;
        }

        _segments.Clear();
        _segments.AddRange(loaded);
    }

    /// <summary>Splits the kept segment that contains the given original (source) time.</summary>
    public bool TrySplitAtSource(double sourceTime, out TrimSplitInfo? splitInfo, out LocalizedText? error)
    {
        splitInfo = null;
        error = null;
        if (_segments.Count == 0)
        {
            error = new LocalizedText("Trim.Error.NoSegments");
            return false;
        }

        double passed = 0;
        for (int i = 0; i < _segments.Count; i++)
        {
            TrimSegment segment = _segments[i];
            if (sourceTime > segment.SourceStart + 0.0005 && sourceTime < segment.SourceEnd - 0.0005)
            {
                double local = sourceTime - segment.SourceStart;
                if (local < MinSegmentDuration || segment.Duration - local < MinSegmentDuration)
                {
                    error = new LocalizedText("Trim.Error.TooCloseToEdge");
                    return false;
                }

                return TrySplitAt(passed + local, out splitInfo, out error);
            }

            if (Math.Abs(sourceTime - segment.SourceStart) <= 0.0005 ||
                Math.Abs(sourceTime - segment.SourceEnd) <= 0.0005)
            {
                error = new LocalizedText("Trim.Error.TooCloseToEdge");
                return false;
            }

            passed += segment.Duration;
        }

        error = new LocalizedText("Trim.Error.OutsideSegments");
        return false;
    }

    public bool TrySplitAt(double projectTime, out TrimSplitInfo? splitInfo, out LocalizedText? error)
    {
        splitInfo = null;
        error = null;

        if (_segments.Count == 0)
        {
            error = new LocalizedText("Trim.Error.NoSegments");
            return false;
        }

        if (projectTime <= 0.001 || projectTime >= TotalDuration - 0.001)
        {
            error = new LocalizedText("Trim.Error.TooCloseToBounds");
            return false;
        }

        double passed = 0;
        for (int i = 0; i < _segments.Count; i++)
        {
            TrimSegment segment = _segments[i];
            double local = projectTime - passed;
            if (local <= 0.0005)
            {
                error = new LocalizedText("Trim.Error.TooCloseToEdge");
                return false;
            }

            if (local >= segment.Duration - 0.0005)
            {
                // The project position lies at or after the end of this piece; keep looking in
                // the following pieces. (It may be exactly on a boundary, reported below.)
                passed += segment.Duration;
                continue;
            }

            if (local >= MinSegmentDuration && segment.Duration - local >= MinSegmentDuration)
            {
                double sourceSplit = segment.SourceStart + local;
                var left = new TrimSegment
                {
                    SourceStart = segment.SourceStart,
                    SourceEnd = sourceSplit,
                    AllowedStart = segment.AllowedStart,
                    AllowedEnd = sourceSplit
                };
                var right = new TrimSegment
                {
                    SourceStart = sourceSplit,
                    SourceEnd = segment.SourceEnd,
                    AllowedStart = sourceSplit,
                    AllowedEnd = segment.AllowedEnd
                };

                _segments[i] = left;
                _segments.Insert(i + 1, right);
                splitInfo = new TrimSplitInfo(i + 1, sourceSplit);
                return true;
            }

            error = new LocalizedText("Trim.Error.TooCloseToEdge");
            return false;
        }

        error = new LocalizedText("Trim.Error.CannotSplit");
        return false;
    }

    public bool DeleteSegments(IEnumerable<int> indices)
    {
        var toRemove = indices.Where(i => i >= 0 && i < _segments.Count).Distinct().OrderByDescending(i => i).ToList();
        if (toRemove.Count == 0 || toRemove.Count >= _segments.Count)
        {
            return false;
        }

        foreach (int index in toRemove)
        {
            _segments.RemoveAt(index);
        }

        return true;
    }

    public bool TrimStartTo(double newStart)
    {
        if (_segments.Count == 0)
        {
            return false;
        }

        TrimSegment first = _segments[0];
        double minimumRemaining = Math.Min(MinSegmentDuration, first.Duration);
        double minimum = first.AllowedStart;
        double maximum = first.SourceEnd - minimumRemaining;
        if (maximum < minimum)
        {
            return false;
        }

        double clamped = Math.Clamp(newStart, minimum, maximum);
        if (Math.Abs(clamped - first.SourceStart) < 0.0005)
        {
            return false;
        }

        first.SourceStart = clamped;
        return true;
    }

    public bool TrimEndTo(double newEnd)
    {
        if (_segments.Count == 0)
        {
            return false;
        }

        TrimSegment last = _segments[^1];
        double minimumRemaining = Math.Min(MinSegmentDuration, last.Duration);
        double minimum = last.SourceStart + minimumRemaining;
        double maximum = last.AllowedEnd;
        if (maximum < minimum)
        {
            return false;
        }

        double clamped = Math.Clamp(newEnd, minimum, maximum);
        if (Math.Abs(clamped - last.SourceEnd) < 0.0005)
        {
            return false;
        }

        last.SourceEnd = clamped;
        return true;
    }

    /// <summary>Maps a timeline position to (segment index, source time).</summary>
    public (int SegmentIndex, double SourceTime) MapProjectTime(double projectTime, bool forEnd = false)
    {
        if (_segments.Count == 0)
        {
            return (0, 0);
        }

        double total = TotalDuration;
        if (projectTime < 0)
        {
            projectTime = 0;
        }

        if (projectTime > total)
        {
            projectTime = total;
        }

        double passed = 0;
        for (int i = 0; i < _segments.Count; i++)
        {
            TrimSegment segment = _segments[i];
            double end = passed + segment.Duration;
            if (projectTime < end - 0.0000001 ||
                (forEnd && Math.Abs(projectTime - end) < 0.0000001) ||
                i == _segments.Count - 1)
            {
                double local = Math.Clamp(projectTime - passed, 0, segment.Duration);
                return (i, segment.SourceStart + local);
            }

            passed = end;
        }

        TrimSegment last = _segments[^1];
        return (_segments.Count - 1, last.SourceEnd);
    }

    public List<TimeSegment>? GetConfirmedSegments()
    {
        if (IsUntrimmed)
        {
            return null;
        }

        return _segments
            .Select(s => new TimeSegment(s.SourceStart, s.SourceEnd))
            .Where(s => s.Duration > 0.005)
            .ToList();
    }

    public static bool IsFullCoverage(IReadOnlyList<TimeSegment> segments, double duration, double tolerance = 0.005)
    {
        if (segments.Count == 0 || duration <= 0)
        {
            return false;
        }

        if (Math.Abs(segments[0].StartSeconds) > tolerance)
        {
            return false;
        }

        if (Math.Abs(segments[^1].EndSeconds - duration) > tolerance)
        {
            return false;
        }

        for (int i = 1; i < segments.Count; i++)
        {
            if (Math.Abs(segments[i].StartSeconds - segments[i - 1].EndSeconds) > tolerance)
            {
                return false;
            }
        }

        return true;
    }

    public string DescribeShort()
    {
        if (_segments.Count == 0 || IsUntrimmed)
        {
            return Loc.T("Task.Trim.Untrimmed");
        }

        return _segments.Count == 1
            ? Loc.T("Task.Trim.TrimmedOne")
            : Loc.T("Task.Trim.TrimmedMany", _segments.Count);
    }

    public static string FormatSeconds(double value)
    {
        return value.ToString("F3", CultureInfo.InvariantCulture);
    }
}
