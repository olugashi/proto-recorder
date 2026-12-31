using System.Text.Json;
using MessageTransport;
using Microsoft.Data.Sqlite;
using Recorder.Core;
using Recorder.Core.Ports;

namespace Recorder.Storage.Sqlite;

internal sealed class RecordingWriter : IRecordingWriter
{
    private readonly string _path;
    private readonly SqliteConnection _connection;
    private readonly Action _closed;
    private readonly DriveInfo _drive;
    private readonly Dictionary<string, long> _types = new(StringComparer.Ordinal);
    private readonly Dictionary<Address, long> _addresses = [];
    private readonly SqliteCommand _insert;
    private long _messages;
    private long _gaps;

    /// <param name="closed">Is called once, when the file is free again.</param>
    public RecordingWriter(string path, string id, NewRecording recording, Action closed)
    {
        (_path, Id, _closed) = (path, id, closed);
        _drive = new DriveInfo(Path.GetFullPath(path) is var full && OperatingSystem.IsWindows() ? Path.GetPathRoot(full)! : Path.GetDirectoryName(full)!);
        _connection = RecordingFile.Open(path, SqliteOpenMode.ReadWriteCreate);
        try
        {
            RecordingFile.Create(_connection, recording);
            _insert = _connection.CreateCommand();
            _insert.CommandText = """
                INSERT INTO message (id, time, type, address, hint, properties, body) VALUES ($id, $time, $type, $address, $hint, $properties, $body)
                """;
            foreach (var name in new[] { "$id", "$time", "$type", "$address", "$hint", "$properties", "$body" })
            {
                _insert.Parameters.Add(new SqliteParameter { ParameterName = name });
            }
        }
        catch
        {
            _connection.Dispose();
            throw;
        }
    }

    public string Id { get; }

    public long FileSize => RecordingStore.SizeOf(_path);

    public long FreeSpace => _drive.AvailableFreeSpace;

    public void Append(IReadOnlyList<RecordingEntry> entries)
    {
        if (entries.Count == 0)
        {
            return;
        }

        try
        {
            using var transaction = _connection.BeginTransaction();
            _insert.Transaction = transaction;
            foreach (var entry in entries)
            {
                switch (entry)
                {
                    case RecordedMessage message:
                        Insert(message);
                        break;
                    case RecordedGap gap:
                        RecordingFile.Execute(_connection, """
                            INSERT INTO gap (id, after_message, time, start, kind, lost, reason) VALUES ($id, $after, $time, $start, $kind, $lost, $reason)
                            """,
                            ("$id", ++_gaps), ("$after", _messages), ("$time", RecordingFile.Microseconds(gap.Time)),
                            ("$start", RecordingFile.Microseconds(gap.From)), ("$kind", gap.Kind.ToString()), ("$lost", gap.Lost), ("$reason", gap.Reason));
                        break;
                }
            }

            RecordingFile.Execute(_connection, "UPDATE recording SET ended = $ended, messages = $messages, gaps = $gaps",
                ("$ended", RecordingFile.Microseconds(entries[^1].Time)), ("$messages", _messages), ("$gaps", _gaps));
            transaction.Commit();
        }
        catch (SqliteException ex)
        {
            throw new IOException(ex.Message, ex);
        }
    }

    public void Complete(DateTimeOffset time, Issue? problem)
    {
        try
        {
            RecordingFile.Execute(_connection, "UPDATE recording SET ended = $ended, completed = 1, problem = $problem",
                ("$ended", RecordingFile.Microseconds(time)), ("$problem", problem is null ? null : RecordingFile.ProblemText(problem)));
            RecordingFile.Settle(_connection);
        }
        catch (SqliteException ex)
        {
            throw new IOException(ex.Message, ex);
        }
    }

    public void Dispose()
    {
        _insert.Dispose();
        _connection.Dispose();
        _closed();
    }

    private void Insert(RecordedMessage entry)
    {
        var (address, hint, properties, body) = entry.Message;
        var values = _insert.Parameters;
        values[0].Value = ++_messages;
        values[1].Value = RecordingFile.Microseconds(entry.Time);
        values[2].Value = entry.TypeName is null
            ? DBNull.Value
            : IdOf(_types, entry.TypeName, "INSERT INTO type (id, name) VALUES ($id, $value)", name => name);
        values[3].Value = IdOf(_addresses, address, "INSERT INTO address (id, parts) VALUES ($id, $value)", a => JsonSerializer.Serialize(a));
        values[4].Value = (object?)hint ?? DBNull.Value;
        values[5].Value = properties.ToJsonString();
        values[6].Value = body.ToArray();
        _insert.ExecuteNonQuery();
    }

    private long IdOf<T>(Dictionary<T, long> ids, T key, string insert, Func<T, string> text)
        where T : notnull
    {
        if (!ids.TryGetValue(key, out var id))
        {
            id = ids.Count + 1;
            RecordingFile.Execute(_connection, insert, ("$id", id), ("$value", text(key)));
            ids.Add(key, id);
        }

        return id;
    }
}
