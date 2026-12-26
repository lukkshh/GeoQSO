namespace GeoQSO.Core;

public sealed class ContactTiming(TimeProvider clock, Qso contact, bool waiting = false)
{
    private DateTime? automaticStart = contact.Id != 0 ? contact.StartUtc :
        waiting ? null : clock.GetUtcNow().UtcDateTime;
    private bool Historical { get; } = contact.Id != 0;
    private DateTime? OriginalEnd { get; } = contact.EndUtc;
    public bool StartLocked { get; private set; } = true;
    public bool EndLocked { get; private set; } = true;
    public bool IsRunning => !Historical && automaticStart.HasValue && !Finished;
    public bool HasStarted => Historical || automaticStart.HasValue;
    public bool Finished { get; private set; }
    public DateTime? Start { get; set; } = contact.Id != 0 ? contact.StartUtc : null;
    public DateTime? End { get; set; } = contact.EndUtc;

    public void Begin()
    {
        if (!Historical && !Finished)
            automaticStart ??= clock.GetUtcNow().UtcDateTime;
    }

    public DateTime? DisplayStart => StartLocked ? automaticStart : Start;
    public DateTime? DisplayEnd => EndLocked
        ? Historical || Finished ? OriginalEnd : IsRunning ? clock.GetUtcNow().UtcDateTime : null
        : End;

    public void ToggleStart()
    {
        if (StartLocked) Start = DisplayStart;
        StartLocked = !StartLocked;
    }

    public void ToggleEnd()
    {
        if (EndLocked) End = DisplayEnd;
        EndLocked = !EndLocked;
    }

    public bool Apply(Qso target)
    {
        if (DisplayStart is not { } start) return false;
        target.StartUtc = DateTime.SpecifyKind(start, DateTimeKind.Utc);
        target.EndUtc = DisplayEnd is { } end ? DateTime.SpecifyKind(end, DateTimeKind.Utc) : null;
        return (Historical || target.EndUtc.HasValue) &&
            (target.EndUtc is null || target.EndUtc >= target.StartUtc);
    }

    public void Finish() => Finished = true;

    public static TimeSpan? Duration(DateTime? start, DateTime? end) =>
        start is { } from && end is { } to && to >= from ? to - from : null;
}
