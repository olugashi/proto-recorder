using System.Text.Json;
using Recorder.Core.Ports;

namespace Recorder.Host.Files;

/// <summary>Adds each entry as a line of JSON at the end of a file, so that earlier entries are never at risk.</summary>
internal sealed class SendHistoryFile(string folder) : ISendHistory
{
    private readonly string _path = Path.Combine(folder, "sent.jsonl");
    private readonly Lock _lock = new();

    public void Write(SentEntry entry)
    {
        lock (_lock)
        {
            Directory.CreateDirectory(folder);
            using var file = new FileStream(_path, FileMode.Append, FileAccess.Write);

            // A crash can leave half a line. The new entry does not continue it.
            file.Write([(byte)'\n', .. JsonSerializer.SerializeToUtf8Bytes(entry)]);
            file.Flush(flushToDisk: true);
        }
    }

    public IReadOnlyList<SentEntry> Latest(int count)
    {
        lock (_lock)
        {
            if (!File.Exists(_path))
            {
                return [];
            }

            var entries = new Dictionary<string, SentEntry>();
            foreach (var entry in File.ReadLines(_path).Select(Parse).OfType<SentEntry>())
            {
                entries[entry.Id] = entry;
            }

            return [.. entries.Values.OrderByDescending(e => e.Started).Take(count)];
        }
    }

    private static SentEntry? Parse(string line)
    {
        try
        {
            return line == "" ? null : JsonSerializer.Deserialize<SentEntry>(line);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
