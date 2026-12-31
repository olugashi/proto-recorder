using System.Text.Json.Nodes;

namespace Recorder.Core.Filters;

/// <summary>A part of a filter.</summary>
internal abstract record FilterNode
{
    public abstract bool Matches(JsonNode content);

    public abstract IEnumerable<ComparisonNode> Comparisons { get; }
}

internal sealed record OrNode(FilterNode Left, FilterNode Right) : FilterNode
{
    public override IEnumerable<ComparisonNode> Comparisons => Left.Comparisons.Concat(Right.Comparisons);

    public override bool Matches(JsonNode content) => Left.Matches(content) || Right.Matches(content);
}

internal sealed record AndNode(FilterNode Left, FilterNode Right) : FilterNode
{
    public override IEnumerable<ComparisonNode> Comparisons => Left.Comparisons.Concat(Right.Comparisons);

    public override bool Matches(JsonNode content) => Left.Matches(content) && Right.Matches(content);
}

internal sealed record NotNode(FilterNode Inner) : FilterNode
{
    public override IEnumerable<ComparisonNode> Comparisons => Inner.Comparisons;

    public override bool Matches(JsonNode content) => !Inner.Matches(content);
}

/// <param name="Position">Index of the field in the text.</param>
/// <param name="Value">A <see cref="double"/>, <see cref="bool"/> or <see cref="string"/>.</param>
internal sealed record ComparisonNode(FieldPath Field, int Position, string Operator, object Value) : FilterNode
{
    public override IEnumerable<ComparisonNode> Comparisons => [this];

    public override bool Matches(JsonNode content)
    {
        var actual = Field.TryGet(content, out var node) ? LooseValue.Of(node) : LooseValue.Missing;
        var expected = Value switch
        {
            double number => LooseValue.Of(number),
            bool flag => LooseValue.Of(flag),
            _ => LooseValue.Of((string)Value),
        };
        return Operator switch
        {
            "==" => IsEqual(actual, expected),
            "!=" => !IsEqual(actual, expected),
            ">" => actual.Number > expected.Number,
            "<" => actual.Number < expected.Number,
            ">=" => actual.Number >= expected.Number,
            "<=" => actual.Number <= expected.Number,
            _ => (actual.IsEmpty ? "" : actual.Text).Contains(expected.Text, StringComparison.OrdinalIgnoreCase),
        };
    }

    private bool IsEqual(LooseValue actual, LooseValue expected) => Value switch
    {
        double => actual.Number == expected.Number,
        bool => actual.Flag == expected.Flag || actual.Text == expected.Text,
        _ => actual.Text == expected.Text,
    };
}
