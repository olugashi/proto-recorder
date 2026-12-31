using System.Text.Json.Nodes;
using MessageTransport;
using Recorder.Core.Icd;
using Recorder.Core.Ports;
using Recorder.Icd;
using Recorder.Storage.Sqlite;

namespace Recorder.Load;

/// <summary>Writes a recording with all messages of an ICD, 100 per second, with changing values, some gaps and damaged messages.</summary>
internal static class Generator
{
    private const int BatchSize = 5000;

    public static void Run(string dataFolder, string icdFile, int count)
    {
        var icd = new IcdLoader().Load(File.ReadAllBytes(icdFile), new IcdIdentity("Town Bakery", "1.0.0")).Value!;
        var messages = icd.Messages.Where(m => m.Address is not null).ToList();
        var random = new Random(1);
        var start = new DateTimeOffset(2030, 1, 1, 8, 0, 0, TimeSpan.Zero);
        using var writer = new RecordingStore(Path.Combine(dataFolder, "recordings"), TimeProvider.System)
            .Create(new NewRecording($"Generated {count}", "Generated", "rabbitmq", start, icd));
        for (var i = 0; i < count; i += BatchSize)
        {
            var batch = Enumerable.Range(i, Math.Min(BatchSize, count - i)).Select(n => Create(icd, messages[random.Next(messages.Count)], n, start, random));
            writer.Append([.. batch, .. i % (count / 5) == 0 && i > 0
                ? new RecordingEntry[] { new RecordedGap(TimeOf(i + BatchSize, start), TimeOf(i + BatchSize - 1, start), GapKind.Disconnected, 0, "The broker stopped.") }
                : []]);
        }

        writer.Complete(TimeOf(count, start), null);
        Console.WriteLine(writer.Id);
    }

    private static DateTimeOffset TimeOf(int number, DateTimeOffset start) => start.AddMilliseconds(number * 10.0);

    private static RecordingEntry Create(IcdCatalog icd, IcdMessage message, int number, DateTimeOffset start, Random random)
    {
        var body = Encode(icd, message.TypeName, number, random, 0);
        if (number % 10_007 == 0 && body.Length > 1)
        {
            body = body[..^1];
        }

        var unknown = number % 997 == 0;
        var address = unknown ? new Address(message.Address!.Parts.ToDictionary(p => p.Key, _ => "unknown")) : message.Address!;
        var properties = new JsonObject { ["content_type"] = "application/x-protobuf", ["headers"] = new JsonObject { ["x-line"] = number % 3 } };
        return new RecordedMessage(TimeOf(number, start), unknown ? null : message.TypeName, new TransportMessage(address, null, properties, body));
    }

    private static byte[] Encode(IcdCatalog icd, string typeName, int number, Random random, int depth)
    {
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        foreach (var field in icd.Types.TryGetValue(typeName, out var type) ? type.Fields : [])
        {
            if (field.Map || (field.OneOf is not null && random.Next(2) == 0) || depth > 5)
            {
                continue;
            }

            for (var i = 0; i < (field.Repeated ? random.Next(4) : 1); i++)
            {
                var middle = field is { Min: { } min, Max: { } max } ? min + ((max - min) * ((Math.Sin(number / 5000.0) * 0.4) + 0.5)) : 100;
                switch (field.Kind)
                {
                    case FieldKind.Double:
                        Tag(field, 1);
                        writer.Write(Math.Round(middle + random.NextDouble(), 2));
                        break;
                    case FieldKind.Float:
                        Tag(field, 5);
                        writer.Write((float)Math.Round(middle + random.NextDouble(), 2));
                        break;
                    case FieldKind.Fixed64 or FieldKind.SFixed64:
                        Tag(field, 1);
                        writer.Write((long)middle);
                        break;
                    case FieldKind.Fixed32 or FieldKind.SFixed32:
                        Tag(field, 5);
                        writer.Write((int)middle);
                        break;
                    case FieldKind.String or FieldKind.Bytes:
                        Tag(field, 2);
                        writer.Write($"{field.Name} {number % 20}");
                        break;
                    case FieldKind.Message:
                        var inner = Encode(icd, field.TypeName!, number, random, depth + 1);
                        Tag(field, 2);
                        writer.Write7BitEncodedInt(inner.Length);
                        writer.Write(inner);
                        break;
                    case FieldKind.Enum:
                        Tag(field, 0);
                        writer.Write7BitEncodedInt64(icd.Enums[field.TypeName!].Values[random.Next(icd.Enums[field.TypeName!].Values.Count)].Number);
                        break;
                    default:
                        Tag(field, 0);
                        writer.Write7BitEncodedInt64(field.Kind == FieldKind.Bool ? random.Next(2) : (long)middle);
                        break;
                }
            }
        }

        return bytes.ToArray();

        void Tag(IcdField field, int wireType) => writer.Write7BitEncodedInt((field.Number << 3) | wireType);
    }
}
