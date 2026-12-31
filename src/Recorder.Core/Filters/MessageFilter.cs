using System.Globalization;
using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Core.Filters;

/// <summary>A filter for messages, in the language of docs/ux/investigate.md.</summary>
public sealed class MessageFilter
{
    private readonly FilterNode _root;

    private MessageFilter(FilterNode root) => _root = root;

    /// <summary>
    /// Reads and checks a filter. An issue has the parameter <c>position</c>, which is an index in the text.
    /// </summary>
    /// <param name="typeNames">Messages of the ICD. A field that none of them can have is a mistake.</param>
    public static Outcome<MessageFilter> Create(string text, IcdCatalog icd, IReadOnlyCollection<string> typeNames)
    {
        try
        {
            var root = FilterParser.Parse(text);
            var wrong = root.Comparisons.FirstOrDefault(c => !typeNames.Any(name => c.Field.CanExist(icd, name)));
            return wrong is null
                ? new MessageFilter(root)
                : new Issue("filter-field-unknown", ("field", wrong.Field.ToString()),
                    ("position", wrong.Position.ToString(CultureInfo.InvariantCulture)));
        }
        catch (FilterException ex)
        {
            return ex.Issue;
        }
    }

    /// <summary>What must be read before <see cref="Matches"/>.</summary>
    internal MessageParts Needs => _root.Comparisons.Select(c => PartsFor(c.Field)).Aggregate(MessageParts.None, (all, part) => all | part);

    internal static MessageParts PartsFor(FieldPath field) => field.Level switch
    {
        null or MessageLevel.Damaged => MessageParts.Body,
        MessageLevel.Property => MessageParts.Properties,
        _ => MessageParts.None,
    };

    /// <summary>The times between which all matches are. It saves reading the rest.</summary>
    internal (double From, double To) TimeRange => _root.TimeRange;

    internal bool Matches(IFilterFields message) => _root.Matches(message);
}
