using MessageTransport;
using Recorder.Core.Ports;

namespace Recorder.Core.Recording;

/// <summary>What the user sees of the current recording, or of the last one.</summary>
/// <param name="Plan">What was chosen, or null if nothing was recorded.</param>
/// <param name="Problem">Why it ended, if the user did not stop it.</param>
/// <param name="Replayed">Messages that this program sent, and that were left out.</param>
/// <param name="GapCount">All gaps. <paramref name="Gaps"/> contains only the latest ones.</param>
/// <param name="WaitingFor">Addresses that do not exist yet.</param>
public sealed record RecordingStatus(
    RecordingState State, string? Id, string Name, RecordingPlan? Plan, DateTimeOffset Started, TimeSpan Duration, bool Connected, long FileSize,
    long Messages, long Rejected, long Replayed, IReadOnlyList<TypeCount> Types, long GapCount, IReadOnlyList<RecordedGap> Gaps,
    IReadOnlyList<Address> WaitingFor, Issue? Problem)
{
    public static RecordingStatus None { get; } =
        new(RecordingState.Stopped, null, "", null, default, default, false, 0, 0, 0, 0, [], 0, [], [], null);
}

public enum RecordingState
{
    Stopped,
    Recording,

    /// <summary>The last messages are being stored.</summary>
    Stopping,
}

/// <param name="TypeName">Null for all messages that were not recognized.</param>
/// <param name="Rejected">Messages that the filter did not include. They are not part of <paramref name="Messages"/>.</param>
/// <param name="Rate">Included messages per second, over the last seconds.</param>
public sealed record TypeCount(string? TypeName, long Messages, long Bytes, long Rejected, double Rate);
