using System.Text.Json;
using System.Text.Json.Nodes;
using MessageTransport;
using Microsoft.Data.Sqlite;
using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Storage.Sqlite;

internal sealed class RecordingReader : IRecordingReader
{
    private readonly string _path;
    private readonly Dictionary<long, string> _types;
    private readonly Dictionary<long, Address> _addresses;

    public RecordingReader(string path, string id)
    {
        _path = path;
        using var connection = Connect();
        Info = RecordingFile.ReadInfo(connection, id, RecordingStore.SizeOf(path));
        Icd = RecordingFile.ReadIcd(connection);
        _types = Query(connection, "SELECT id, name FROM type ORDER BY id").ToDictionary(r => r.GetInt64(0), r => r.GetString(1));
        _addresses = Query(connection, "SELECT id, parts FROM address").ToDictionary(r => r.GetInt64(0), r => RecordingFile.ReadAddress(r.GetString(1)));
    }

    public RecordingInfo Info { get; }

    public IcdCatalog Icd { get; }

    public IReadOnlyList<string> Types => [.. _types.Values];

    public IReadOnlyList<StoredGap> Gaps(int count)
    {
        using var connection = Connect();
        return [.. Query(connection, "SELECT after_message, time, start, kind, lost, reason FROM gap ORDER BY id LIMIT $count", ("$count", count))
            .Select(r => new StoredGap(r.GetInt64(0), new RecordedGap(RecordingFile.Time(r.GetInt64(1)), RecordingFile.Time(r.GetInt64(2)),
                Enum.TryParse<GapKind>(r.GetString(3), out var kind) ? kind : GapKind.Disconnected, r.GetInt64(4), r.GetString(5))))];
    }

    public IEnumerable<StoredMessage> Read(long from, long count, MessageParts parts)
    {
        using var connection = Connect();
        foreach (var row in Query(connection, Select(parts) + "WHERE id >= $from AND id < $end ORDER BY id", ("$from", from), ("$end", from + count)))
        {
            yield return MessageOf(row);
        }
    }

    public IEnumerable<StoredMessage> Read(IReadOnlyList<long> numbers, MessageParts parts)
    {
        using var connection = Connect();
        foreach (var number in numbers)
        {
            foreach (var row in Query(connection, Select(parts) + "WHERE id = $id", ("$id", number)))
            {
                yield return MessageOf(row);
            }
        }
    }

    /// <summary>The times are in ascending order, so an index for them is not needed.</summary>
    public IReadOnlyList<long> FirstAt(IReadOnlyList<DateTimeOffset> times)
    {
        using var connection = Connect();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT time FROM message WHERE id = $id";
        var id = command.Parameters.Add("$id", SqliteType.Integer);
        return [.. times.Select(time =>
        {
            var wanted = RecordingFile.Microseconds(time);
            var (low, high) = (1L, Info.Messages + 1);
            while (low < high)
            {
                var middle = low + ((high - low) / 2);
                id.Value = middle;
                (low, high) = Guard(() => (long?)command.ExecuteScalar()) < wanted ? (middle + 1, high) : (low, middle);
            }

            return low;
        })];
    }

    private static string Select(MessageParts parts) => $"""
        SELECT id, time, type, address, hint, length(body), {(parts.HasFlag(MessageParts.Properties) ? "properties" : "NULL")},
          {(parts.HasFlag(MessageParts.Body) ? "body" : "NULL")} FROM message
        """ + " ";

    private static IEnumerable<SqliteDataReader> Query(SqliteConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        using var reader = Guard(command.ExecuteReader);
        while (Guard(reader.Read))
        {
            yield return reader;
        }
    }

    private static T Guard<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception ex) when (ex is SqliteException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new IOException(ex.Message, ex);
        }
    }

    private SqliteConnection Connect() => Guard(() => RecordingFile.Open(_path, SqliteOpenMode.ReadWrite));

    private StoredMessage MessageOf(SqliteDataReader row) => Guard(() => new StoredMessage(
        row.GetInt64(0),
        new RecordedMessage(RecordingFile.Time(row.GetInt64(1)), row.IsDBNull(2) ? null : _types[row.GetInt64(2)], new TransportMessage(
            _addresses[row.GetInt64(3)],
            row.IsDBNull(4) ? null : row.GetString(4),
            row.IsDBNull(6) ? [] : JsonNode.Parse(row.GetString(6))!.AsObject(),
            row.IsDBNull(7) ? ReadOnlyMemory<byte>.Empty : row.GetFieldValue<byte[]>(7))),
        row.GetInt32(5)));
}
