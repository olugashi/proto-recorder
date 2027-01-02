using System.Text.Json.Nodes;
using MessageTransport;
using Microsoft.Data.Sqlite;
using Recorder.Core;
using Recorder.Core.Icd;
using Recorder.Core.Ports;
using Recorder.Storage.Sqlite;

namespace Recorder.Storage.Tests;

/// <summary>REC-012 and REC-014.</summary>
public sealed class RecordingStoreTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2030, 1, 2, 3, 4, 5, 678, 912, TimeSpan.Zero);

    private const string SentMessage =
        """{"TypeName":"a.B","Name":"B","Module":"a","Sender":"","Receiver":"","RateHz":null,"Address":null}""";

    private const string EnumField = """
        {"Number":1,"Name":"x","Kind":15,"TypeName":"a.Missing","Repeated":false,"Map":false,"Optional":false,"OneOf":null,"Description":"","Unit":null,"Min":null,"Max":null}
        """;

    private readonly string _folder = Directory.CreateTempSubdirectory("recorder-store-").FullName;
    private readonly RecordingStore _store;

    public RecordingStoreTests() => _store = new RecordingStore(_folder, TimeProvider.System);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Everything_is_stored()
    {
        using (var writer = Create())
        {
            writer.Append([Message(0, "a.B", [1, 2]), new RecordedGap(Start.AddSeconds(2), Start.AddSeconds(1), GapKind.Overload, 7, "slow"), Message(3, null, [])]);
            writer.Append([Message(4, "a.B", [3])]);
            writer.Complete(Start.AddSeconds(9), null);
        }

        var info = Assert.Single(_store.List());
        Assert.Equal(("Name", "", "Connection", "memory", "Icd", "1.0.0"),
            (info.Name, info.Description, info.Connection, info.TransportKind, info.IcdName, info.IcdVersion));
        Assert.Equal((Start, Start.AddSeconds(9), 3L, 1L, true, null, false),
            (info.Started, info.Ended, info.Messages, info.Gaps, info.Completed, info.Problem, info.Damaged));
        Assert.Equal(["1|a.B|0102|0|h", "2|||3|h", "3|a.B|03|4|h"],
            Query("SELECT m.id, t.name, hex(body), (m.time - r.started) / 1000000, hint FROM recording r, message m LEFT JOIN type t ON t.id = m.type ORDER BY m.id"));
        Assert.Equal(["1|2|1|Overload|7|slow"],
            Query("SELECT after_message, (g.time - r.started) / 1000000, (g.start - r.started) / 1000000, kind, lost, reason FROM gap g, recording r"));
        Assert.Equal(["""{"Parts":{"topic":"x"}}"""], Query("SELECT parts FROM address"));
        Assert.Equal([$"{info.Id}.recording"], Directory.GetFiles(_folder).Select(Path.GetFileName));
    }

    /// <summary>REC-020.</summary>
    [Fact]
    public void A_recording_is_read()
    {
        string id;
        using (var writer = Create())
        {
            id = writer.Id;
            Assert.Equal("recording-in-use", _store.Open(id).Issue!.Code);
            writer.Append([Message(0, "a.B", [1, 2]), Message(2, null, []), new RecordedGap(Start.AddSeconds(3), Start.AddSeconds(2), GapKind.Overload, 7, "slow")]);
            writer.Append([Message(4, "a.B", [3])]);
            writer.Complete(Start.AddSeconds(9), null);
        }

        var reader = _store.Open(id).Value!;
        Assert.Equal((id, 3L, "Icd", "a.B"), (reader.Info.Id, reader.Info.Messages, reader.Icd.Name, reader.Types.Single()));
        Assert.Equal([new StoredGap(2, new RecordedGap(Start.AddSeconds(3), Start.AddSeconds(2), GapKind.Overload, 7, "slow"))], reader.Gaps(5));
        Assert.Empty(reader.Gaps(0));

        var first = reader.Read(1, 1, MessageParts.All).Single();
        var expected = Message(0, "a.B", [1, 2]);
        Assert.Equal((1L, expected.Time, "a.B", expected.Message.Address, "h", 2),
            (first.Number, first.Recorded.Time, first.Recorded.TypeName, first.Recorded.Message.Address, first.Recorded.Message.TypeHint, first.Size));
        Assert.Equal([1, 2], first.Recorded.Message.Body.ToArray());
        Assert.Equal(expected.Message.Properties.ToJsonString(), first.Recorded.Message.Properties.ToJsonString());

        var small = reader.Read(1, 100, MessageParts.None).ToList();
        Assert.Equal([2, 0, 1], small.Select(m => m.Size));
        Assert.All(small, m => Assert.True(m.Recorded.Message is { Body.IsEmpty: true, Properties.Count: 0 }));
        Assert.Equal([3L, 1L], reader.Read([3, 9, 1], MessageParts.Body).Select(m => m.Number));
        Assert.Equal([1L, 1, 2, 2, 3, 4], reader.FirstAt([DateTimeOffset.MinValue, Start, Start.AddSeconds(1), Start.AddSeconds(2), Start.AddSeconds(3), Start.AddSeconds(5)]));

        // Nothing is open between the calls.
        Assert.Null(_store.Delete(id));
        Assert.Throws<IOException>(() => reader.Read(1, 1, MessageParts.None).ToList());
        Assert.Equal("recording-missing", _store.Open(id).Issue!.Code);
    }

    [Fact]
    public void A_problem_is_stored()
    {
        using (var writer = Create())
        {
            writer.Complete(Start, new Issue("disk-almost-full", ("reason", "500")));
        }

        var problem = _store.List().Single().Problem!;
        Assert.Equal(("disk-almost-full", "500"), (problem.Code, problem.Parameters["reason"]));
    }

    [Fact]
    public async Task A_recording_is_renamed_exported_imported_and_deleted()
    {
        var id = Complete();
        Assert.Null(_store.Update(id, " New ", " Text "));
        Assert.Equal("recording-name-required", _store.Update(id, " ", "")!.Code);

        RecordingInfo imported;
        await using (var file = _store.Export(id).Value!)
        {
            imported = (await _store.ImportAsync(file, default)).Value!;
        }

        Assert.NotEqual(id, imported.Id);
        Assert.Equal(("New", "Text", 1L), (imported.Name, imported.Description, imported.Messages));
        Assert.Null(_store.Delete(id));
        Assert.Equal("recording-missing", _store.Delete(id)!.Code);
        Assert.Equal(imported.Id, _store.List().Single().Id);
    }

    [Fact]
    public void A_running_recording_is_in_the_list_but_cannot_be_changed()
    {
        using var writer = Create();
        writer.Append([Message(1, "a.B", [1])]);
        var info = _store.List().Single();
        Assert.Equal((1L, false), (info.Messages, info.Completed));
        Assert.Equal("recording-in-use", _store.Delete(info.Id)!.Code);
        Assert.Equal("recording-in-use", _store.Update(info.Id, "x", "")!.Code);
        Assert.Equal("recording-in-use", _store.Export(info.Id).Issue!.Code);
    }

    [Theory]
    [InlineData("../20300102-030405-00000000")]
    [InlineData("20300102-030405-00000000\n")]
    [InlineData("")]
    [InlineData("/etc/passwd")]
    public void An_id_is_never_another_path(string id)
    {
        Assert.Equal("recording-missing", _store.Delete(id)!.Code);
        Assert.Equal("recording-missing", _store.Export(id).Issue!.Code);
    }

    [Fact]
    public void A_damaged_file_is_in_the_list_and_can_be_deleted()
    {
        Complete();
        File.WriteAllText(Path.Combine(_folder, "20300102-030405-00000000.recording"), new string('x', 5000));
        File.WriteAllText(Path.Combine(_folder, "20300102-030405-00000001.recording"), "");
        Assert.Equal(2, _store.List().Count(r => r.Damaged));
        Assert.Null(_store.Delete("20300102-030405-00000000"));
        Assert.Null(_store.Delete("20300102-030405-00000001"));
        Assert.Single(_store.List());
    }

    public static TheoryData<string, string> ForeignFiles => new()
    {
        { "import-damaged", "CREATE TRIGGER t AFTER UPDATE ON recording BEGIN DELETE FROM message; END" },
        { "import-damaged", "CREATE VIEW v AS SELECT 1" },
        { "import-damaged", "DROP TABLE gap" },
        { "import-damaged", "CREATE INDEX i ON message (time)" },
        { "import-damaged", "UPDATE recording SET icd = 'x'" },
        { "import-damaged", "UPDATE recording SET icd = '{}'" },
        { "import-damaged", "UPDATE recording SET messages = 9" },
        { "import-damaged", "UPDATE message SET type = 9" },
        { "import-damaged", "DELETE FROM recording" },
        { "import-damaged", "UPDATE message SET properties = 'x'" },
        { "import-damaged", "UPDATE message SET properties = '[]'" },
        { "import-damaged", "UPDATE message SET time = -1" },
        { "import-damaged", "UPDATE recording SET started = 9000000000000000000" },
        { "import-damaged", "UPDATE recording SET problem = '{}'" },
        { "import-damaged", "UPDATE recording SET icd = json_set(icd, '$.Messages[0]', json('null'))" },
        { "import-damaged", "UPDATE recording SET icd = json_set(icd, '$.Types.x', json('null'))" },
        { "import-damaged", "UPDATE address SET parts = '{\"Parts\":{\"topic\":null}}'" },
        { "import-damaged", "UPDATE message SET id = 5" },
        { "import-damaged", "INSERT INTO message SELECT 2, time - 1, type, address, hint, properties, body FROM message; UPDATE recording SET messages = 2" },
        { "import-damaged", "UPDATE message SET properties = '{\"a\":1,\"a\":2}'" },
        { "import-damaged", "UPDATE recording SET icd = json_set(icd, '$.Messages', json('[{0},{0}]'))".Replace("{0}", SentMessage) },
        { "import-damaged", "UPDATE recording SET icd = json_set(icd, '$.Types.\"a.B\".Fields', json('[{0}]'))".Replace("{0}", EnumField) },
        { "import-damaged", "UPDATE type SET name = 'unknown'" },
        { "import-version-unknown", "PRAGMA user_version = 2" },
        { "import-not-a-recording", "PRAGMA application_id = 0" },
    };

    /// <summary>Version 0.2 stored the sender, the receiver and the rate of each message.</summary>
    [Fact]
    public async Task A_file_of_an_older_version_is_imported()
    {
        var path = Path.Combine(_folder, Complete() + ".recording");
        using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"UPDATE recording SET icd = json_set(icd, '$.Messages', json('[{SentMessage}]'))";
            command.ExecuteNonQuery();
        }

        await using var file = File.OpenRead(path);
        var imported = await _store.ImportAsync(file, default);
        Assert.Null(imported.Issue);
        var reader = _store.Open(imported.Value!.Id).Value!;
        Assert.Equal("a.B", Assert.Single(reader.Icd.Messages).TypeName);
    }

    [Theory]
    [MemberData(nameof(ForeignFiles))]
    public async Task A_changed_file_is_not_imported(string code, string statement)
    {
        var path = Path.Combine(_folder, Complete() + ".recording");
        using (var connection = new SqliteConnection($"Data Source={path};Pooling=False;Foreign Keys=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = statement;
            command.ExecuteNonQuery();
        }

        await using (var file = File.OpenRead(path))
        {
            Assert.Equal(code, (await _store.ImportAsync(file, default)).Issue!.Code);
        }

        Assert.Single(Directory.GetFiles(_folder));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(100_000)]
    public async Task A_file_that_is_not_a_recording_is_not_imported(int size)
    {
        Assert.Equal("import-not-a-recording", (await _store.ImportAsync(new MemoryStream(new byte[size]), default)).Issue!.Code);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    /// <summary>A copy of the files while they are written is what remains after a crash.</summary>
    [Fact]
    public async Task After_a_crash_the_recording_can_be_opened()
    {
        using var writer = Create();
        writer.Append([Message(1, "a.B", [1]), Message(2, "a.B", [2])]);
        var other = Directory.CreateTempSubdirectory("recorder-crash-").FullName;
        try
        {
            foreach (var file in Directory.GetFiles(_folder).Where(f => !f.EndsWith("-shm", StringComparison.Ordinal)))
            {
                await using var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                await using var target = File.Create(Path.Combine(other, Path.GetFileName(file)));
                await source.CopyToAsync(target);
            }

            var store = new RecordingStore(other, TimeProvider.System);
            var info = store.List().Single();
            Assert.Equal((2L, false, false, Start.AddSeconds(2)), (info.Messages, info.Completed, info.Damaged, info.Ended));
            await using var export = store.Export(info.Id).Value!;
            Assert.Equal(2, (await _store.ImportAsync(export, default)).Value!.Messages);
        }
        finally
        {
            Directory.Delete(other, recursive: true);
        }
    }

    private static RecordedMessage Message(int second, string? type, byte[] body) => new(Start.AddSeconds(second), type,
        new TransportMessage(new Address(new Dictionary<string, string> { ["topic"] = "x" }), "h", new JsonObject { ["id"] = second }, body));

    private IRecordingWriter Create() => _store.Create(new NewRecording("Name", "Connection", "memory", Start,
        new IcdCatalog("Icd", "1.0.0", [], new Dictionary<string, IcdType> { ["a.B"] = new("a.B", "", []) }, new Dictionary<string, IcdEnum>())));

    private string Complete()
    {
        using var writer = Create();
        writer.Append([Message(1, "a.B", [1])]);
        writer.Complete(Start.AddSeconds(1), null);
        return writer.Id;
    }

    private List<string> Query(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={Directory.GetFiles(_folder).Single()};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
        {
            rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetValue(i))));
        }

        return rows;
    }
}
