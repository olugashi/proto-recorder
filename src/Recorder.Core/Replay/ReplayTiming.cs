namespace Recorder.Core.Replay;

/// <summary>When each message of a replay is due, from its start. The time never depends on the previous message.</summary>
/// <param name="Factor">For <see cref="ReplayMode.Original"/>: 2 is twice as fast.</param>
/// <param name="Rate">For <see cref="ReplayMode.Rate"/>: messages per second.</param>
public sealed record ReplayTiming(ReplayMode Mode, double Factor = 1, double Rate = 1)
{
    public bool IsValid => Mode switch
    {
        ReplayMode.Original => Factor is >= 0.1 and <= 100,
        ReplayMode.Rate => Rate is >= 0.01 and <= 100_000,
        _ => Enum.IsDefined(Mode),
    };

    /// <param name="index">Position among the messages that are sent, from 0.</param>
    /// <param name="recorded">Time in the recording since the first of them.</param>
    public TimeSpan DueAt(long index, TimeSpan recorded) => Mode switch
    {
        ReplayMode.Original => recorded / Factor,
        ReplayMode.Rate => TimeSpan.FromSeconds(index / Rate),
        _ => TimeSpan.Zero,
    };
}

public enum ReplayMode
{
    /// <summary>The intervals of the recording, or faster or slower.</summary>
    Original,

    /// <summary>The same interval between all messages.</summary>
    Rate,

    /// <summary>As fast as the connection accepts them.</summary>
    Fastest,
}
