using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Recorder.Core.Icd;

namespace Recorder.Core.Filters;

/// <summary>The path of a value in the content of a message, such as <c>batch.trays[0].name</c>.</summary>
internal sealed partial class FieldPath
{
    /// <summary>A name, or an index as an <see cref="int"/>.</summary>
    private readonly IReadOnlyList<object> _parts;

    private FieldPath(string? level, IReadOnlyList<object> parts) => (Level, _parts) = (level, parts);

    /// <summary>One of <see cref="MessageLevel"/>, or null for a field of the content.</summary>
    public string? Level { get; }

    /// <summary>The first name after the level, or null.</summary>
    public string? First => _parts.FirstOrDefault()?.ToString();

    public static FieldPath Parse(string text)
    {
        var parts = PartPattern().Matches(text).Select(m =>
            m.Groups[1].Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var index) ? (object)index
            : m.Groups[2].Success ? m.Groups[2].Value
            : m.Groups[3].Value).ToList();
        return text.StartsWith('$') ? new FieldPath((string)parts[0], parts[1..]) : new FieldPath(null, parts);
    }

    /// <summary>Follows the parts after the level. Returns false if the content does not have the value. A found value can be null.</summary>
    public bool TryGet(JsonNode content, out JsonNode? value)
    {
        value = content;
        foreach (var part in _parts)
        {
            switch (value, part)
            {
                case (JsonArray list, int index) when index < list.Count:
                    value = list[index];
                    break;
                case (JsonArray list, "length"):
                    value = list.Count;
                    break;
                case (JsonObject fields, _) when fields.TryGetPropertyValue(part.ToString()!, out var field):
                    value = field;
                    break;
                default:
                    value = null;
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Finds a mistake in a name. Inside a map and the standard Google types, the names are not known in advance.
    /// </summary>
    /// <param name="typeNames">Messages of the ICD. It is enough if one of them can have the field.</param>
    public bool CanExist(IcdCatalog icd, IReadOnlyCollection<string> typeNames) => Level switch
    {
        null => typeNames.Any(name => CanExist(icd, name)),

        // The names of address parts and properties belong to the transport.
        MessageLevel.Address => _parts.Count == 1,
        MessageLevel.Property => _parts.Count > 0,
        _ => MessageLevel.All.Contains(Level) && _parts.Count == 0,
    };

    private bool CanExist(IcdCatalog icd, string typeName)
    {
        var type = icd.Types[typeName];
        IcdField? list = null;
        foreach (var part in _parts)
        {
            if (list is not null)
            {
                if (part is "length")
                {
                    return true;
                }

                if (part is not int)
                {
                    return false;
                }

                (type, list) = (list.TypeName is { } item ? icd.Types.GetValueOrDefault(item) : null, null);
                continue;
            }

            if (type?.Fields.FirstOrDefault(f => f.Name == part as string) is not { } field)
            {
                return false;
            }

            if (field.Map || field.TypeName?.StartsWith("google.protobuf.", StringComparison.Ordinal) == true)
            {
                return true;
            }

            list = field.Repeated ? field : null;
            type = field.TypeName is { } name ? icd.Types.GetValueOrDefault(name) : null;
        }

        return true;
    }

    public override string ToString() =>
        Level + string.Concat(_parts.Select((p, i) =>
            p is int ? $"[{p}]" : !NamePattern().IsMatch((string)p) ? $"[\"{p}\"]" : i == 0 && Level is null ? $"{p}" : $".{p}"));

    [GeneratedRegex("""\[([0-9]+)\]|\["([^"]*)"\]|([^.[\]]+)""")]
    private static partial Regex PartPattern();

    [GeneratedRegex(@"\A[A-Za-z0-9_]+\z")]
    private static partial Regex NamePattern();
}
