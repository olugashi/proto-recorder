using System.Globalization;
using System.Text.RegularExpressions;

namespace Recorder.Core.Filters;

/// <summary>
/// Reads the filter language of proto-monitor, such as <c>temperature &gt; 200 &amp;&amp; !(mode == "OFF")</c>.
/// See docs/decisions/0004-filters-run-on-the-server.md.
/// </summary>
internal sealed partial class FilterParser
{
    private const int MaxLength = 10_000;
    private const int MaxDepth = 100;

    private readonly List<Token> _tokens;
    private int _next;
    private int _depth;

    private FilterParser(string text) => _tokens = Tokens(text);

    private enum Kind
    {
        And,
        Or,
        Not,
        Open,
        Close,
        Operator,
        Text,
        Number,
        Word,
        End,
    }

    private Token Current => _tokens[_next];

    /// <exception cref="FilterException">The text is not a filter.</exception>
    public static FilterNode Parse(string text)
    {
        if (text.Length > MaxLength)
        {
            throw new FilterException("too-long", MaxLength);
        }

        var parser = new FilterParser(text);
        var result = parser.Or();
        return parser.Current.Kind == Kind.End ? result : throw new FilterException("end-expected", parser.Current.Position);
    }

    private FilterNode Or()
    {
        var left = And();
        while (Accept(Kind.Or))
        {
            left = new OrNode(left, And());
        }

        return left;
    }

    private FilterNode And()
    {
        var left = Not();
        while (Accept(Kind.And))
        {
            left = new AndNode(left, Not());
        }

        return left;
    }

    private FilterNode Not()
    {
        if (++_depth > MaxDepth)
        {
            throw new FilterException("too-deep", Current.Position);
        }

        var result = Accept(Kind.Not) ? new NotNode(Not()) : Primary();
        _depth--;
        return result;
    }

    private FilterNode Primary()
    {
        if (Accept(Kind.Open))
        {
            var result = Or();
            return Accept(Kind.Close) ? result : throw new FilterException("bracket-expected", Current.Position);
        }

        var field = Take("field-expected", Kind.Word);
        var comparison = Take("operator-expected", Kind.Operator);
        var value = Take("value-expected", Kind.Number, Kind.Text, Kind.Word);
        var path = FieldPath.Parse(field.Text);
        if (path.Level == MessageLevel.Time)
        {
            return new ComparisonNode(path, field.Position, comparison.Text, Time(comparison, value));
        }

        return new ComparisonNode(path, field.Position, comparison.Text, value switch
        {
            { Kind: Kind.Number } => double.Parse(value.Text, CultureInfo.InvariantCulture),
            { Kind: Kind.Word, Text: "true" } => true,
            { Kind: Kind.Word, Text: "false" } => false,
            _ => value.Text,
        });
    }

    private static double Time(Token comparison, Token value)
    {
        if (comparison.Text == "~=")
        {
            throw new FilterException("operator-expected", comparison.Position);
        }

        return DateTimeOffset.TryParse(value.Text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
            && value.Kind == Kind.Text
            ? FilteredMessage.Microseconds(time)
            : throw new FilterException(new Issue("filter-time-invalid", ("position", $"{value.Position}")));
    }

    private bool Accept(Kind kind)
    {
        if (Current.Kind != kind)
        {
            return false;
        }

        _next++;
        return true;
    }

    private Token Take(string problem, params ReadOnlySpan<Kind> kinds) =>
        kinds.Contains(Current.Kind) ? _tokens[_next++] : throw new FilterException(problem, Current.Position);

    private static List<Token> Tokens(string text)
    {
        var result = new List<Token>();
        var position = 0;
        while (position < text.Length)
        {
            var match = TokenPattern().Match(text, position);
            if (!match.Success)
            {
                throw new FilterException(text[position] is '"' or '\'' ? "quote-expected" : "character-unexpected", position);
            }

            var (kind, value) = match switch
            {
                _ when match.Groups["space"].Success => ((Kind?)null, ""),
                _ when match.Groups["text"].Success => (Kind.Text, match.Value[1..^1]),
                _ when match.Groups["number"].Success => (Kind.Number, match.Value),
                _ when match.Groups["word"].Success => (Kind.Word, match.Value),
                _ => (match.Value switch
                {
                    "&&" => Kind.And,
                    "||" => Kind.Or,
                    "!" => Kind.Not,
                    "(" => Kind.Open,
                    ")" => Kind.Close,
                    _ => Kind.Operator,
                }, match.Value),
            };
            if (kind is not null)
            {
                result.Add(new Token(kind.Value, value, position));
            }

            position += match.Length;
        }

        result.Add(new Token(Kind.End, "", text.Length));
        return result;
    }

    [GeneratedRegex("""
        \G(?:(?<space>\s+)|(?<text>"[^"]*"|'[^']*')|(?<number>-?[0-9]+(?:\.[0-9]+)?)|(?<word>\$?[A-Za-z_](?:\["[^"]*"\]|[A-Za-z0-9_.[\]])*)|&&|\|\||==|!=|>=|<=|~=|[()<>!])
        """)]
    private static partial Regex TokenPattern();

    private sealed record Token(Kind Kind, string Text, int Position);
}

internal sealed class FilterException(Issue issue) : Exception(issue.Code)
{
    public FilterException(string problem, int position)
        : this(new Issue("filter-invalid", ("problem", problem), ("position", position.ToString(CultureInfo.InvariantCulture))))
    {
    }

    public Issue Issue { get; } = issue;
}
