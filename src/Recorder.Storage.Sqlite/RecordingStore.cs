using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Recorder.Core;
using Recorder.Core.Ports;

namespace Recorder.Storage.Sqlite;

/// <summary>Stores each recording as one SQLite file in a folder.</summary>
public sealed partial class RecordingStore : IRecordingStore
{
    private const string Extension = ".recording";
    private const int BusyCode = 5;
    private const int LockedCode = 6;
    private const string Importing = ".importing";

    private readonly string _folder;
    private readonly TimeProvider _time;
    private readonly Lock _lock = new();
    private readonly HashSet<string> _writing = [];

    /// <summary>One lock for each recording, so that a slow operation does not block the others.</summary>
    private readonly ConcurrentDictionary<string, Lock> _locks = new();

    public RecordingStore(string folder, TimeProvider time)
    {
        (_folder, _time) = (folder, time);
        Directory.CreateDirectory(folder);
        foreach (var rest in Directory.EnumerateFiles(folder, "*" + Importing))
        {
            File.Delete(rest);
        }
    }

    public IReadOnlyList<RecordingInfo> List() =>
        [.. Directory.EnumerateFiles(_folder, "*" + Extension).Select(f => Path.GetFileNameWithoutExtension(f)).Where(id => IdPattern().IsMatch(id))
            .Select(ReadInfo).OfType<RecordingInfo>().OrderByDescending(r => r.Started).ThenByDescending(r => r.Id, StringComparer.Ordinal)];

    public IRecordingWriter Create(NewRecording recording)
    {
        var id = NewId();
        lock (_lock)
        {
            _writing.Add(id);
        }

        try
        {
            return new RecordingWriter(PathOf(id), id, recording, () => Release(id));
        }
        catch (Exception ex)
        {
            Release(id);
            DeleteFiles(PathOf(id));
            throw ex is SqliteException ? new IOException(ex.Message, ex) : ex;
        }
    }

    public Outcome<IRecordingReader> Open(string id) => Use<IRecordingReader>(id, path =>
    {
        try
        {
            return new RecordingReader(path, id);
        }
        catch (IOException ex)
        {
            throw new InvalidDataException(ex.Message, ex);
        }
    });

    public Issue? Update(string id, string name, string description)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return new Issue("recording-name-required");
        }

        return Use(id, path =>
        {
            using var connection = RecordingFile.Open(path, SqliteOpenMode.ReadWrite);
            RecordingFile.Execute(connection, "UPDATE recording SET name = $name, description = $description",
                ("$name", name.Trim()), ("$description", description.Trim()));
            return path;
        }).Issue;
    }

    public Issue? Delete(string id) => Use(id, path =>
    {
        DeleteFiles(path);
        return path;
    }).Issue;

    public Outcome<Stream> Export(string id) => Use<Stream>(id, path =>
    {
        // After a crash, a part of the recording is still in a second file.
        using (var connection = RecordingFile.Open(path, SqliteOpenMode.ReadWrite))
        {
            RecordingFile.Settle(connection);
        }

        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16, useAsync: true);
    });

    public async Task<Outcome<RecordingInfo>> ImportAsync(Stream file, CancellationToken ct)
    {
        var id = NewId();
        var temporary = Path.Combine(_folder, id + Importing);
        try
        {
            await using (var target = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await file.CopyToAsync(target, ct);
            }

            string? problem;
            using (var connection = RecordingFile.Open(temporary, SqliteOpenMode.ReadOnly))
            {
                problem = RecordingFile.FindProblem(connection);
            }

            if (problem is not null)
            {
                return new Issue(problem);
            }

            File.Move(temporary, PathOf(id));
            return ReadInfo(id)!;
        }
        catch (SqliteException)
        {
            return new Issue("import-not-a-recording");
        }
        catch (IOException ex) when (ex is not FileNotFoundException && !ct.IsCancellationRequested)
        {
            return new Issue("recording-not-stored", ("reason", ex.Message));
        }
        finally
        {
            DeleteFiles(temporary);
        }
    }

    internal static long SizeOf(string path) =>
        new[] { path, path + "-wal" }.Select(p => new FileInfo(p)).Where(f => f.Exists).Sum(f => f.Length);

    private static void DeleteFiles(string path)
    {
        File.Delete(path);
        File.Delete(path + "-wal");
        File.Delete(path + "-shm");
        File.Delete(path + "-journal");
    }

    /// <summary>Returns null if the file disappeared.</summary>
    private RecordingInfo? ReadInfo(string id)
    {
        var path = PathOf(id);
        try
        {
            using var connection = RecordingFile.Open(path, SqliteOpenMode.ReadWrite);
            return RecordingFile.ReadInfo(connection, id, SizeOf(path));
        }
        catch (Exception ex) when (ex is SqliteException or InvalidDataException or InvalidCastException or JsonException
            or ArgumentOutOfRangeException)
        {
            var file = new FileInfo(path);
            return file.Exists
                ? new RecordingInfo(id, id, "", "", "", "", "", file.CreationTimeUtc, file.CreationTimeUtc, 0, 0, SizeOf(path), false, null, true)
                : null;
        }
    }

    private Outcome<T> Use<T>(string id, Func<string, T> action)
        where T : class
    {
        // The ID comes from a request, so it must not become another path.
        if (!IdPattern().IsMatch(id) || !File.Exists(PathOf(id)))
        {
            return new Issue("recording-missing");
        }

        lock (_locks.GetOrAdd(id, _ => new Lock()))
        {
            if (IsWriting(id))
            {
                return new Issue("recording-in-use");
            }

            try
            {
                return action(PathOf(id));
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode is BusyCode or LockedCode)
            {
                return new Issue("recording-in-use");
            }
            catch (Exception ex) when (ex is SqliteException or InvalidDataException or InvalidCastException or JsonException or ArgumentOutOfRangeException)
            {
                return new Issue("recording-damaged", ("reason", ex.Message));
            }
            catch (IOException ex)
            {
                return new Issue("recording-not-stored", ("reason", ex.Message));
            }
        }
    }

    private bool IsWriting(string id)
    {
        lock (_lock)
        {
            return _writing.Contains(id);
        }
    }

    private void Release(string id)
    {
        lock (_lock)
        {
            _writing.Remove(id);
        }
    }

    private string NewId() =>
        $"{_time.GetUtcNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}-{Guid.NewGuid().ToString("N")[..8]}";

    private string PathOf(string id) => Path.Combine(_folder, id + Extension);

    [GeneratedRegex(@"\A[0-9]{8}-[0-9]{6}-[0-9a-f]{8}\z")]
    private static partial Regex IdPattern();
}
