using MessageTransport;

namespace Recorder.Core.Recording;

/// <summary>What to record.</summary>
/// <param name="IncludeReplayed">Also records messages that this program sent.</param>
/// <param name="OtherAddresses">Addresses of traffic that is not in the ICD.</param>
public sealed record RecordingPlan(IReadOnlyList<PlannedMessage> Messages, IReadOnlyList<Address> OtherAddresses, bool IncludeReplayed = false);

/// <param name="Address">Replaces the address in the ICD, or is needed because the ICD has none.</param>
/// <param name="Filter">Records only the messages that match, or null.</param>
public sealed record PlannedMessage(string TypeName, Address? Address = null, string? Filter = null);

/// <summary>A plan that the user can use again.</summary>
public sealed record SavedPlan(string Name, RecordingPlan Plan);
