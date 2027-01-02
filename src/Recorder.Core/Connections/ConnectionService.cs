using System.Globalization;
using MessageTransport;
using Recorder.Core.Ports;

namespace Recorder.Core.Connections;

/// <summary>The connections of the user, and the transports that they can use.</summary>
public sealed class ConnectionService(IEnumerable<ITransport> transports, ISettingsStore store)
{
    private readonly Dictionary<string, ITransport> _transports = transports.ToDictionary(t => t.Description.Kind);
    private readonly Lock _lock = new();

    public IReadOnlyList<TransportDescription> Transports => [.. _transports.Values.Select(t => t.Description)];

    public IReadOnlyList<Connection> All => store.Connections;

    /// <summary>The names of the passwords that are stored. Their values never leave the server.</summary>
    public IReadOnlyList<string> SecretNamesOf(string id) => [.. store.SecretsOf(id).Keys];

    /// <summary>Adds a connection, or changes the one with the same ID.</summary>
    /// <param name="id">Null for a new connection.</param>
    /// <param name="secrets">Only the passwords that the user typed. Null removes one, and the others stay.</param>
    public Outcome<Connection> Save(string? id, ConnectionInput input, IReadOnlyDictionary<string, string?> secrets)
    {
        lock (_lock)
        {
            var connections = store.Connections.ToList();
            var index = connections.FindIndex(c => c.Id == id);
            if (id is not null && index < 0)
            {
                return new Issue("connection-missing");
            }

            var kept = SecretsAfter(id, input.Kind, secrets);
            if (Check(input, kept) is { } issue)
            {
                return issue;
            }

            var name = input.Name.Trim();
            if (connections.Any(c => c.Id != id && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                return new Issue("connection-name-used", ("name", name));
            }

            var description = _transports[input.Kind].Description;
            var connection = new Connection(id ?? Guid.NewGuid().ToString("N"), name, input.Kind, input.AllowSending,
                input.Settings.Where(s => description.Settings.Any(d => d.Name == s.Key && d.Type != SettingType.Secret)).ToDictionary(), input.MarkSent,
                index >= 0 && connections[index].Kind == input.Kind ? connections[index].Addresses : null);
            if (index < 0)
            {
                connections.Add(connection);
            }
            else
            {
                connections[index] = connection;
            }

            var all = connections.ToDictionary(c => c.Id, c => c.Id == connection.Id ? kept : store.SecretsOf(c.Id));
            store.WriteConnections(connections, all);
            return connection;
        }
    }

    /// <summary>Takes the addresses of the messages from a configuration file. They replace those of an earlier file.</summary>
    public Outcome<Connection> LoadAddresses(string id, ReadOnlyMemory<byte> file)
    {
        lock (_lock)
        {
            if (Find(id) is not var (connection, transport, _))
            {
                return new Issue("connection-missing");
            }

            if (!transport.Description.Features.Contains(TransportFeature.ReadsAddresses))
            {
                return new Issue("addresses-not-supported");
            }

            try
            {
                var changed = connection with { Addresses = transport.ReadAddresses(file) };
                store.WriteConnections([.. store.Connections.Select(c => c.Id == id ? changed : c)],
                    store.Connections.ToDictionary(c => c.Id, c => store.SecretsOf(c.Id)));
                return changed;
            }
            catch (TransportException ex)
            {
                return new Issue("addresses-invalid", ("reason", ex.Message));
            }
        }
    }

    public Issue? Delete(string id)
    {
        lock (_lock)
        {
            var rest = store.Connections.Where(c => c.Id != id).ToList();
            if (rest.Count == store.Connections.Count)
            {
                return new Issue("connection-missing");
            }

            store.WriteConnections(rest, rest.ToDictionary(c => c.Id, c => store.SecretsOf(c.Id)));
            return null;
        }
    }

    /// <summary>Tests values that may not be saved yet. Returns null if the connection works.</summary>
    /// <param name="id">The connection whose stored passwords are used if the user did not type them again.</param>
    public async Task<Issue?> TestAsync(string? id, ConnectionInput input, IReadOnlyDictionary<string, string?> secrets, CancellationToken ct)
    {
        var all = SecretsAfter(id, input.Kind, secrets);
        if (Check(input, all) is { } issue)
        {
            return issue;
        }

        try
        {
            await _transports[input.Kind].TestAsync(new ConnectionSettings(input.Settings.Concat(all).ToDictionary()), ct);
            return null;
        }
        catch (TransportException ex)
        {
            return new Issue("connection-failed", ("reason", ex.Message));
        }
    }

    /// <summary>Returns what is needed to connect, or null if the connection does not exist.</summary>
    internal (Connection Connection, ITransport Transport, ConnectionSettings Settings)? Find(string id) =>
        store.Connections.FirstOrDefault(c => c.Id == id) is { } connection && _transports.TryGetValue(connection.Kind, out var transport)
            ? (connection, transport, new ConnectionSettings(connection.Settings.Concat(store.SecretsOf(id)).ToDictionary()))
            : null;

    private Dictionary<string, string> SecretsAfter(string? id, string kind, IReadOnlyDictionary<string, string?> changes)
    {
        var names = _transports.GetValueOrDefault(kind)?.Description.Settings
            .Where(s => s.Type == SettingType.Secret).Select(s => s.Name).ToHashSet() ?? [];
        var result = (id is null ? new Dictionary<string, string>() : store.SecretsOf(id)).Where(s => names.Contains(s.Key)).ToDictionary();
        foreach (var (name, value) in changes.Where(c => names.Contains(c.Key)))
        {
            if (string.IsNullOrEmpty(value))
            {
                result.Remove(name);
            }
            else
            {
                result[name] = value;
            }
        }

        return result;
    }

    private Issue? Check(ConnectionInput input, IReadOnlyDictionary<string, string> secrets)
    {
        if (!_transports.TryGetValue(input.Kind, out var transport))
        {
            return new Issue("transport-missing", ("kind", input.Kind));
        }

        if (input.Name.Trim() == "")
        {
            return new Issue("connection-name-required");
        }

        foreach (var setting in transport.Description.Settings)
        {
            var value = (setting.Type == SettingType.Secret ? secrets : input.Settings).GetValueOrDefault(setting.Name, "");
            if (value.Trim() == "" && setting.Required)
            {
                return new Issue("setting-required", ("setting", setting.Name), ("label", setting.Label));
            }

            if (value != "" && setting.Type == SettingType.Number
                && !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                return new Issue("setting-not-a-number", ("setting", setting.Name), ("label", setting.Label));
            }
        }

        return null;
    }
}

public sealed record ConnectionInput(string Name, string Kind, bool AllowSending, IReadOnlyDictionary<string, string> Settings, bool MarkSent = true);
