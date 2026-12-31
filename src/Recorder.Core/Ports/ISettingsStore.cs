using Recorder.Core.Connections;
using Recorder.Core.Recording;
using Recorder.Core.Search;

namespace Recorder.Core.Ports;

/// <summary>Keeps what the user configured. Several threads can use it.</summary>
public interface ISettingsStore
{
    IReadOnlyList<Connection> Connections { get; }

    IReadOnlyList<SavedPlan> Plans { get; }

    IReadOnlyList<SavedFilter> Filters { get; }

    /// <summary>Returns the passwords of a connection by the name of the setting.</summary>
    IReadOnlyDictionary<string, string> SecretsOf(string connectionId);

    /// <summary>Replaces the connections and their passwords.</summary>
    /// <param name="secrets">By connection ID, then by name.</param>
    void WriteConnections(IReadOnlyList<Connection> connections, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> secrets);

    void WritePlans(IReadOnlyList<SavedPlan> plans);

    void WriteFilters(IReadOnlyList<SavedFilter> filters);
}
