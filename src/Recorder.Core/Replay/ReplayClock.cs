namespace Recorder.Core.Replay;

/// <summary>The time in a replay. It stands still during a pause. It is not safe for several threads.</summary>
internal sealed class ReplayClock(TimeProvider time)
{
    private TimeSpan _base;
    private long? _since;

    public bool Running => _since is not null;

    public TimeSpan Now => _since is { } since ? _base + time.GetElapsedTime(since) : _base;

    public void Start() => _since ??= time.GetTimestamp();

    public void Pause() => (_base, _since) = (Now, null);

    /// <summary>Moves forward to the time of a message that is sent before it is due.</summary>
    public void SkipTo(TimeSpan due) => _base = due > _base ? due : _base;
}
