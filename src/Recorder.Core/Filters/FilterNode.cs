using System.Text.Json.Nodes;

namespace Recorder.Core.Filters;

/// <summary>Where a filter finds its values.</summary>
internal interface IFilterFields
{
    /// <summary>Returns false if there is no such value. A found value can be null.</summary>
    bool TryGet(FieldPath path, out JsonNode? value);
}

/// <summary>A part of a filter.</summary>
internal abstract record FilterNode
{
    public abstract bool Matches(IFilterFields message);

    public abstract IEnumerable<ComparisonNode> Comparisons { get; }

    /// <summary>All matches are between these times, in microseconds since 1970.</summary>
    public virtual (double From, double To) TimeRange => (double.NegativeInfinity, double.PositiveInfinity);
}

internal sealed record OrNode(FilterNode Left, FilterNode Right) : FilterNode
{
    public override IEnumerable<ComparisonNode> Comparisons => Left.Comparisons.Concat(Right.Comparisons);

    public override bool Matches(IFilterFields message) => Left.Matches(message) || Right.Matches(message);
}

internal sealed record AndNode(FilterNode Left, FilterNode Right) : FilterNode
{
    public override IEnumerable<ComparisonNode> Comparisons => Left.Comparisons.Concat(Right.Comparisons);

    public override (double From, double To) TimeRange
    {
        get
        {
            // Each side only once: the work would double with every &&.
            var (left, right) = (Left.TimeRange, Right.TimeRange);
            return (Math.Max(left.From, right.From), Math.Min(left.To, right.To));
        }
    }

    public override bool Matches(IFilterFields message) => Left.Matches(message) && Right.Matches(message);
}

internal sealed record NotNode(FilterNode Inner) : FilterNode
{
    public override IEnumerable<ComparisonNode> Comparisons => Inner.Comparisons;

    public override bool Matches(IFilterFields message) => !Inner.Matches(message);
}

/// <param name="Position">Index of the field in the text.</param>
/// <param name="Value">A <see cref="double"/>, <see cref="bool"/> or <see cref="string"/>.</param>
internal sealed record ComparisonNode(FieldPath Field, int Position, string Operator, object Value) : FilterNode
{
    public override IEnumerable<ComparisonNode> Comparisons => [this];

    public override (double From, double To) TimeRange => (Field.Level, Operator, Value) switch
    {
        (MessageLevel.Time, ">" or ">=", double time) => (time, double.PositiveInfinity),
        (MessageLevel.Time, "<" or "<=", double time) => (double.NegativeInfinity, time),
        (MessageLevel.Time, "==", double time) => (time, time),
        _ => base.TimeRange,
    };

    public override bool Matches(IFilterFields message)
    {
        var actual = message.TryGet(Field, out var node) ? LooseValue.Of(node) : LooseValue.Missing;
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
