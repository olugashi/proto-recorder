using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using MessageTransport;
using Microsoft.Data.Sqlite;
using Recorder.Core;
using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Storage.Sqlite;

/// <summary>The format of a recording. See docs/decisions/0003-one-sqlite-file-per-recording.md.</summary>
internal static class RecordingFile
{
    /// <summary>"PREC" in ASCII. It identifies the file.</summary>
    private const int ApplicationId = 0x50524543;
    private const int Version = 1;

    /// <summary>The end of the year 9999.</summary>
    private const long MaxTime = 253_402_300_799_999_999;

    /// <summary>
    /// Strict tables, so that the integrity check of SQLite also finds a value of the wrong type. Times are microseconds
    /// since 1970 (UTC).
    /// </summary>
    private static readonly string[] Schema =
    [
        """
        CREATE TABLE recording (id INTEGER PRIMARY KEY CHECK (id = 1), name TEXT NOT NULL, description TEXT NOT NULL,
          connection TEXT NOT NULL, transport TEXT NOT NULL, icd_name TEXT NOT NULL, icd_version TEXT NOT NULL, icd TEXT NOT NULL,
          started INTEGER NOT NULL, ended INTEGER NOT NULL, messages INTEGER NOT NULL, gaps INTEGER NOT NULL,
          completed INTEGER NOT NULL, problem TEXT) STRICT
        """,
        "CREATE TABLE type (id INTEGER PRIMARY KEY, name TEXT NOT NULL) STRICT",
        "CREATE TABLE address (id INTEGER PRIMARY KEY, parts TEXT NOT NULL) STRICT",
        """
        CREATE TABLE message (id INTEGER PRIMARY KEY, time INTEGER NOT NULL, type INTEGER REFERENCES type,
          address INTEGER NOT NULL REFERENCES address, hint TEXT, properties TEXT NOT NULL, body BLOB NOT NULL) STRICT
        """,
        """
        CREATE TABLE gap (id INTEGER PRIMARY KEY, after_message INTEGER NOT NULL, time INTEGER NOT NULL, start INTEGER NOT NULL,
          kind TEXT NOT NULL, lost INTEGER NOT NULL, reason TEXT NOT NULL) STRICT
        """,
    ];

    private static readonly JsonSerializerOptions Json =
        new() { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    public static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        // Without a pool, the file is closed immediately, so it can be deleted.
        var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false, ForeignKeys = false }.ToString());
        try
        {
            connection.Open();

            // A file from another person cannot start a function of SQLite.
            Execute(connection, "PRAGMA trusted_schema = OFF");
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public static void Create(SqliteConnection connection, NewRecording recording)
    {
        // WAL with FULL: a transaction is on the disk when it ends, also if the power fails.
        Execute(connection, "PRAGMA journal_mode = WAL");
        Execute(connection, "PRAGMA synchronous = FULL");
        using var transaction = connection.BeginTransaction();
        Execute(connection, $"PRAGMA application_id = {ApplicationId}");
        Execute(connection, $"PRAGMA user_version = {Version}");
        foreach (var statement in Schema)
        {
            Execute(connection, statement);
        }

        Execute(connection, """
            INSERT INTO recording (id, name, description, connection, transport, icd_name, icd_version, icd, started, ended, messages, gaps, completed)
            VALUES (1, $name, '', $connection, $transport, $icdName, $icdVersion, $icd, $started, $started, 0, 0, 0)
            """,
            ("$name", recording.Name), ("$connection", recording.Connection), ("$transport", recording.TransportKind),
            ("$icdName", recording.Icd.Name), ("$icdVersion", recording.Icd.Version), ("$icd", JsonSerializer.Serialize(recording.Icd, Json)),
            ("$started", Microseconds(recording.Started)));
        transaction.Commit();
    }

    /// <summary>Checks everything in a file that can come from another person.</summary>
    /// <returns>The code of the issue, or null.</returns>
    public static string? FindProblem(SqliteConnection connection)
    {
        if (Scalar(connection, "PRAGMA application_id") is not (long)ApplicationId)
        {
            return "import-not-a-recording";
        }

        if (Scalar(connection, "PRAGMA user_version") is not (long)Version)
        {
            return "import-version-unknown";
        }

        // Exactly our tables: no trigger or view, which could contain other statements.
        if (!Texts(connection, "SELECT sql FROM sqlite_schema ORDER BY rowid").SequenceEqual(Schema) || Scalar(connection, "PRAGMA quick_check") is not "ok"
            || Scalar(connection, "SELECT count(*) FROM pragma_foreign_key_check") is not 0L
            || Scalar(connection, "SELECT count(*) FROM recording") is not 1L
            || Scalar(connection, $"SELECT count(*) FROM message WHERE time NOT BETWEEN 0 AND {MaxTime}") is not 0L
            || Scalar(connection, $"SELECT count(*) FROM gap WHERE time NOT BETWEEN 0 AND {MaxTime} OR start NOT BETWEEN 0 AND {MaxTime}") is not 0L
            || Scalar(connection, "SELECT count(*) FROM message a JOIN message b ON b.id = a.id + 1 WHERE b.time < a.time") is not 0L
            || Scalar(connection, "SELECT messages = (SELECT ifnull(max(id), 0) FROM message) AND (SELECT ifnull(min(id), 1) FROM message) = 1 FROM recording") is not 1L
            || Scalar(connection, "SELECT messages = (SELECT count(*) FROM message) AND gaps = (SELECT count(*) FROM gap) FROM recording") is not 1L)
        {
            return "import-damaged";
        }

        try
        {
            ReadInfo(connection, "", 0);
            var icd = ReadIcd(connection);
            return IsComplete(icd) && Texts(connection, "SELECT name FROM type").All(name => name != "" && icd.Types.ContainsKey(name)) && Texts(connection, "SELECT parts FROM address").All(text => IsComplete(ReadAddress(text)))
                && Texts(connection, "SELECT properties FROM message").All(text => ReadProperties(text) is not null) ? null : "import-damaged";
        }
        catch (Exception ex) when (ex is JsonException or ArgumentOutOfRangeException)
        {
            return "import-damaged";
        }
    }

    /// <summary>The JSON reader accepts null inside a list.</summary>
    private static bool IsComplete(IcdCatalog icd) =>
        icd.Messages.All(m => m is not null && icd.Types.ContainsKey(m.TypeName) && (m.Address is null || IsComplete(m.Address)))
        && icd.Messages.DistinctBy(m => m.TypeName).Count() == icd.Messages.Count
        && icd.Types.Values.All(t => t is not null && t.Fields.All(f => f is not null && IsComplete(icd, f)))
        && icd.Enums.Values.All(e => e is not null && e.Values.All(v => v is not null));

    private static bool IsComplete(IcdCatalog icd, IcdField field) => field.Kind switch
    {
        FieldKind.Enum => field.TypeName is { } name && icd.Enums.ContainsKey(name),
        FieldKind.Message => field.TypeName is { } name && icd.Types.ContainsKey(name),
        _ => true,
    };

    private static bool IsComplete(Address address) => address.Parts.Values.All(p => p is not null);

    private static IEnumerable<string> Texts(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            yield return reader.IsDBNull(0) ? "" : reader.GetString(0);
        }
    }

    public static RecordingInfo ReadInfo(SqliteConnection connection, string id, long fileSize)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT name, description, connection, transport, icd_name, icd_version, started, ended, messages, gaps, completed, problem
            FROM recording
            """;
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            throw new InvalidDataException("The recording has no description.");
        }

        return new RecordingInfo(id, reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
            reader.GetString(4), reader.GetString(5), Time(reader.GetInt64(6)), Time(reader.GetInt64(7)), reader.GetInt64(8),
            reader.GetInt64(9), fileSize, reader.GetInt64(10) != 0,
            reader.IsDBNull(11) ? null : JsonSerializer.Deserialize<Issue>(reader.GetString(11), Json), false);
    }

    public static IcdCatalog ReadIcd(SqliteConnection connection) =>
        JsonSerializer.Deserialize<IcdCatalog>((string)Scalar(connection, "SELECT icd FROM recording")!, Json) ?? throw new JsonException("The ICD is empty.");

    public static Address ReadAddress(string text) =>
        JsonSerializer.Deserialize<Address>(text, Json) ?? throw new JsonException("An address is empty.");

    /// <exception cref="JsonException">It is not an object, or a name occurs twice.</exception>
    public static JsonObject ReadProperties(string text) =>
        JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) as JsonObject
        ?? throw new JsonException("The properties are not an object.");

    public static string ProblemText(Issue problem) => JsonSerializer.Serialize(problem, Json);

    /// <summary>Moves everything into the one file, which can then be copied.</summary>
    public static void Settle(SqliteConnection connection)
    {
        if (Scalar(connection, "PRAGMA journal_mode = DELETE") is not "delete")
        {
            throw new IOException("The recording is still in use.");
        }
    }

    public static void Execute(SqliteConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        command.ExecuteNonQuery();
    }

    public static long Microseconds(DateTimeOffset time) => (time - DateTimeOffset.UnixEpoch).Ticks / TimeSpan.TicksPerMicrosecond;

    public static DateTimeOffset Time(long microseconds) => DateTimeOffset.UnixEpoch.AddTicks(microseconds * TimeSpan.TicksPerMicrosecond);

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar() switch
        {
            string text => text,
            long number => number,
            var other => Convert.ToString(other, CultureInfo.InvariantCulture),
        };
    }
}
