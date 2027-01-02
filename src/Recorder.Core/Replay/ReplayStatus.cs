using Recorder.Core.Ports;
using Recorder.Core.Sending;

namespace Recorder.Core.Replay;

/// <summary>What the user sees of the current replay, or of the last one.</summary>
/// <param name="Sent">Messages that left, also those whose result is not known yet.</param>
/// <param name="Next">The type of the next message, or null if it is not in the ICD or there is none.</param>
/// <param name="NextIn">Time until the next message. Zero if it is due.</param>
/// <param name="Behind">How much later than planned the last message left. Zero if it was on time.</param>
/// <param name="Late">Messages that left more than 10 ms later than planned.</param>
/// <param name="Problem">Why it paused or ended, if the user did not do it.</param>
public sealed record ReplayStatus(
    ReplayState State, string? Id, string RecordingId, string RecordingName, string Connection, DateTimeOffset Started, long Planned, long Sent,
    string? Next, TimeSpan NextIn, TimeSpan Behind, long Late, SendCounts Counts, IReadOnlyList<SendFailure> Failures, Issue? Problem)
{
    public static ReplayStatus None { get; } = new(
        ReplayState.Ended, null, "", "", "", default, 0, 0, null, default, default, 0, SendCounts.None, [], null);
}

public enum ReplayState
{
    Running,
    Paused,

    /// <summary>It sends nothing more, and waits for the last results.</summary>
    Stopping,
    Ended,
}
