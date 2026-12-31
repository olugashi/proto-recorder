using System.Globalization;
using System.Text.Json.Nodes;
using Recorder.Core.Icd;

namespace Recorder.Core.Filters;

/// <summary>A filter for the content of one kind of message.</summary>
public sealed class ContentFilter
{
    private readonly FilterNode _root;

    private ContentFilter(FilterNode root) => _root = root;

    /// <summary>
    /// Reads and checks a filter. An issue has the parameter <c>position</c>, which is an index in the text.
    /// </summary>
    /// <param name="typeName">A message of the ICD. A field that it cannot have is a mistake.</param>
    public static Outcome<ContentFilter> Create(string text, IcdCatalog icd, string typeName)
    {
        try
        {
            var root = FilterParser.Parse(text);
            var wrong = root.Comparisons.FirstOrDefault(c => !c.Field.CanExist(icd, typeName));
            return wrong is null
                ? new ContentFilter(root)
                : new Issue("filter-field-unknown", ("field", wrong.Field.ToString()),
                    ("position", wrong.Position.ToString(CultureInfo.InvariantCulture)));
        }
        catch (FilterException ex)
        {
            return ex.Issue;
        }
    }

    /// <param name="content">The form that <see cref="Ports.IMessageCodec"/> creates.</param>
    public bool Matches(JsonObject content) => _root.Matches(content);
}
