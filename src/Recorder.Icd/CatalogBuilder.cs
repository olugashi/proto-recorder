using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Google.Protobuf.Reflection;
using Google.Protobuf;
using MessageTransport;
using Recorder.Core.Icd;
using Recorder.Core;

namespace Recorder.Icd;

/// <summary>
/// Creates the catalog from Protocol Buffers definitions. What Protocol Buffers does not know, such as addresses and
/// units, has one of two forms:
/// <list type="bullet">
/// <item>the options <c>icd.v1.message</c> and <c>icd.v1.field</c>, in the files of an ICD project. They are found by
/// name, because their numbers are provisional.</item>
/// <item>lines in the comments, such as <c>Kind: message</c>, in an exported package. Only packages of proto-icd 0.5.0
/// and older have an address, and they do not have this line.</item>
/// </list>
/// </summary>
internal sealed partial class CatalogBuilder
{
    private const string DescriptorFile = "google/protobuf/descriptor.proto";
    private const string MessageOption = "icd.v1.message";
    private const string FieldOption = "icd.v1.field";

    /// <summary>The labels of proto-icd, and the part of an address that each one contains.</summary>
    private static readonly (string Label, string Part)[] AddressLabels = [("Exchange", "exchange"), ("Routing key", "routing_key")];
    private static readonly string[] OldMessageLabels = ["Sent by", "Received by", "Messages per second", "Exchange", "Routing key"];
    private static readonly string[] MessageLabels = ["Kind", .. OldMessageLabels];
    private static readonly string[] FieldLabels = ["Unit", "Minimum", "Maximum"];

    private readonly IComments _comments;
    private readonly FieldDescriptor? _messageOption;
    private readonly FieldDescriptor? _fieldOption;
    private readonly IcdCatalog _options;

    private CatalogBuilder(IReadOnlyList<FileDescriptor> files, IComments comments)
    {
        _comments = comments;
        var extensions = files.SelectMany(f => f.Extensions.UnorderedExtensions).ToList();
        _messageOption = extensions.FirstOrDefault(e => e.FullName == MessageOption);
        _fieldOption = extensions.FirstOrDefault(e => e.FullName == FieldOption);

        // The options are messages themselves, so the codec can read them.
        var types = new[] { _messageOption, _fieldOption }.OfType<FieldDescriptor>()
            .SelectMany(e => e.MessageType.File.MessageTypes).SelectMany(WithNested).DistinctBy(m => m.FullName);
        _options = new IcdCatalog("", "", [], types.ToDictionary(t => t.FullName, t => Type(t, _ => new FieldInfo(null, null, null, ""))),
            new Dictionary<string, IcdEnum>());
    }

    public static Outcome<IcdCatalog> Build(string name, string version, IReadOnlyList<FileDescriptor> files, IComments comments)
    {
        var all = WithDependencies(files);
        var builder = new CatalogBuilder(all, comments);
        var used = all.Where(f => f.Name != DescriptorFile && f != builder._messageOption?.File && f != builder._fieldOption?.File).ToList();
        if (used.FirstOrDefault(f => f.ToProto().Syntax != "proto3") is { } unsupported)
        {
            return new Issue("icd-syntax-unsupported", ("file", unsupported.Name));
        }

        var types = used.SelectMany(f => f.MessageTypes).SelectMany(WithNested).ToList();
        var messages = types.Where(t => !t.File.Package.StartsWith("google.protobuf", StringComparison.Ordinal))
            .Select(builder.Message).OfType<IcdMessage>().ToList();
        if (messages.Count == 0)
        {
            return new Issue("icd-without-messages");
        }

        var ambiguous = messages.GroupBy(m => m.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var enums = used.SelectMany(f => f.EnumTypes).Concat(types.SelectMany(t => t.EnumTypes));
        return new IcdCatalog(
            name,
            version,
            [.. messages.Select(m => ambiguous.Contains(m.Name) ? m with { Name = m.TypeName } : m)],
            types.ToDictionary(t => t.FullName, t => builder.Type(t, builder.Info)),
            enums.ToDictionary(e => e.FullName, builder.Enum));
    }

    /// <summary>The package does not contain the files of the standard types, but the definitions refer to them.</summary>
    private static List<FileDescriptor> WithDependencies(IReadOnlyList<FileDescriptor> files)
    {
        var result = new Dictionary<string, FileDescriptor>(StringComparer.Ordinal);
        var waiting = new Queue<FileDescriptor>(files);
        while (waiting.TryDequeue(out var file))
        {
            if (result.TryAdd(file.Name, file))
            {
                foreach (var dependency in file.Dependencies)
                {
                    waiting.Enqueue(dependency);
                }
            }
        }

        return [.. result.Values];
    }

    private static IEnumerable<MessageDescriptor> WithNested(MessageDescriptor type) =>
        type.NestedTypes.SelectMany(WithNested).Prepend(type);

    /// <summary>Returns null for a structure.</summary>
    private IcdMessage? Message(MessageDescriptor type)
    {
        string? sender, receiver, rate;
        var parts = new Dictionary<string, string>();
        if (_messageOption is not null)
        {
            if (Option(_messageOption, type.GetOptions()) is not { } option)
            {
                return null;
            }

            (sender, receiver, rate) = (Text(option["source"]), Text(option["target"]), Text(option["rate_hz"]));
            foreach (var (part, value) in option["transport"] as JsonObject ?? [])
            {
                parts[part] = Text(value) ?? "";
            }
        }
        else
        {
            var comment = _comments.Of(type);
            if (Line(comment, "Kind") != "message" && !OldMessageLabels.Any(label => Line(comment, label) is not null))
            {
                return null;
            }

            (sender, receiver, rate) = (Line(comment, "Sent by"), Line(comment, "Received by"), Line(comment, "Messages per second"));
            foreach (var (label, part) in AddressLabels)
            {
                parts[part] = Line(comment, label) ?? "";
            }
        }

        var address = parts.Where(p => p.Value != "").ToDictionary(p => p.Key, p => p.Value);
        return new IcdMessage(type.FullName, type.Name, Version().Replace(type.File.Package, ""), sender ?? "", receiver ?? "",
            Number(rate), address.Count == 0 ? null : new Address(address));
    }

    private IcdType Type(MessageDescriptor type, Func<FieldDescriptor, FieldInfo> infoOf) => new(
        type.FullName,
        Description(_comments.Of(type), MessageLabels),
        [.. type.Fields.InDeclarationOrder().Select(field =>
        {
            var info = infoOf(field);
            return new IcdField(
                field.FieldNumber,
                field.Name,
                System.Enum.Parse<FieldKind>(field.FieldType.ToString()),
                field.FieldType == FieldType.Message ? field.MessageType.FullName
                    : field.FieldType == FieldType.Enum ? field.EnumType.FullName : null,
                field.IsRepeated,
                field.IsMap,
                field.HasPresence,
                field.RealContainingOneof?.Name,
                info.Description,
                info.Unit,
                info.Min,
                info.Max);
        })]);

    private FieldInfo Info(FieldDescriptor field)
    {
        var comment = _comments.Of(field);
        var description = Description(comment, FieldLabels);
        if (_fieldOption is null)
        {
            return new FieldInfo(Line(comment, "Unit"), Number(Line(comment, "Minimum")), Number(Line(comment, "Maximum")), description);
        }

        var option = Option(_fieldOption, field.GetOptions());
        var unit = Text(option?["unit"]);
        return new FieldInfo(unit == "" ? null : unit, Number(Text(option?["min"])), Number(Text(option?["max"])), description);
    }

    private IcdEnum Enum(EnumDescriptor type) => new(type.FullName, Description(_comments.Of(type), []),
        [.. type.Values.Select(v => new IcdEnumValue(v.Number, v.Name, Description(_comments.Of(v), [])))]);

    /// <summary>
    /// Reads an option from the bytes of all options. The extension API of Google.Protobuf keeps types of a package, and
    /// fails when a second one is loaded.
    /// </summary>
    private JsonObject? Option(FieldDescriptor extension, IMessage? options)
    {
        var body = (ReadOnlyMemory<byte>)(options?.ToByteArray() ?? []);
        var reader = new WireReader(body, 0, body.Length);
        var parts = new List<byte>();
        var found = false;
        while (!reader.AtEnd)
        {
            var (number, wire) = reader.Tag();
            var value = reader.Skip(number, wire, 1);
            if (number == extension.FieldNumber && wire == WireType.LengthDelimited)
            {
                found = true;
                parts.AddRange(value.Span);
            }
        }

        return found ? new MessageCodec().Decode(_options, extension.MessageType.FullName, parts.ToArray()).Content : null;
    }

    private static string? Text(JsonNode? node) => node?.ToString();

    private static double? Number(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) ? number : null;

    /// <summary>Text after the label. proto-icd adds its lines after the comment of the author, so the last one counts.</summary>
    private static string? Line(string comment, string label) => comment.Split('\n')
        .Select(l => l.Trim())
        .LastOrDefault(l => l.StartsWith($"{label}: ", StringComparison.Ordinal))?[(label.Length + 2)..];

    /// <summary>The comment without the lines of proto-icd.</summary>
    private static string Description(string comment, string[] labels) => string.Join('\n', comment.Split('\n')
        .Select(l => l.Trim())
        .Where(l => !labels.Any(label => l.StartsWith($"{label}: ", StringComparison.Ordinal)))).Trim();

    [GeneratedRegex(@"\.v[0-9]\w*$")]
    private static partial Regex Version();

    private sealed record FieldInfo(string? Unit, double? Min, double? Max, string Description);
}
