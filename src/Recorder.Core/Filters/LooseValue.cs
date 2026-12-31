using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.Json;

namespace Recorder.Core.Filters;

/// <summary>
/// A value as a number, a text and a yes or no at the same time. The conversions are those of JavaScript, because
/// proto-monitor runs the same filters in the browser.
/// </summary>
/// <param name="IsEmpty">The value is missing or null.</param>
internal readonly record struct LooseValue(double Number, string Text, bool Flag, bool IsEmpty = false)
{
    public static LooseValue Missing { get; } = new(double.NaN, "undefined", false, true);

    public static LooseValue Of(double value) => new(value, TextOf(value), value != 0 && !double.IsNaN(value));

    public static LooseValue Of(bool value) => new(value ? 1 : 0, value ? "true" : "false", value);

    public static LooseValue Of(string value) => new(NumberOf(value), value, value != "");

    public static LooseValue Of(JsonNode? node)
    {
        switch (node)
        {
            case null:
                return new(0, "null", false, true);
            case JsonArray list:
                var text = string.Join(',', list.Select(item => item is null ? "" : Of(item).Text));
                return new(NumberOf(text), text, true);
            case JsonObject:
                return new(double.NaN, "[object Object]", true);
            default:
                return node.GetValueKind() switch
                {
                    JsonValueKind.True => Of(true),
                    JsonValueKind.False => Of(false),
                    JsonValueKind.Number => Of(double.Parse(node.ToJsonString(), CultureInfo.InvariantCulture)),
                    _ => Of(node.GetValue<string>()),
                };
        }
    }

    private static double NumberOf(string text)
    {
        var trimmed = text.Trim();
        return trimmed switch
        {
            "" => 0,
            "Infinity" or "+Infinity" => double.PositiveInfinity,
            "-Infinity" => double.NegativeInfinity,
            ['0', 'x' or 'X', .. var digits] => WholeNumber(digits, 16),
            ['0', 'o' or 'O', .. var digits] => WholeNumber(digits, 8),
            ['0', 'b' or 'B', .. var digits] => WholeNumber(digits, 2),
            _ when char.IsAsciiLetter(trimmed[^1]) => double.NaN,
            _ => double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : double.NaN,
        };
    }

    private static double WholeNumber(string digits, int numberBase) => digits != "" && digits.All(d => DigitOf(d) < numberBase)
        ? digits.Aggregate(0.0, (number, digit) => (number * numberBase) + DigitOf(digit))
        : double.NaN;

    private static int DigitOf(char digit) => char.IsAsciiHexDigit(digit) ? Convert.ToInt32($"{digit}", 16) : int.MaxValue;

    /// <summary>JavaScript writes numbers from 0.000001 to 1e21 without an exponent.</summary>
    private static string TextOf(double value)
    {
        var text = value.ToString("R", CultureInfo.InvariantCulture);
        var exponentAt = text.IndexOf('E');
        if (value == 0)
        {
            return "0";
        }

        if (!double.IsFinite(value))
        {
            return double.IsNaN(value) ? "NaN" : value > 0 ? "Infinity" : "-Infinity";
        }

        if (exponentAt < 0)
        {
            return Math.Abs(value) >= 1e-6 ? text : WithExponent(value);
        }

        return Math.Abs(value) is >= 1e-6 and < 1e21
            ? decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture).ToString("0.############################", CultureInfo.InvariantCulture)
            : WithExponent(value);
    }

    private static string WithExponent(double value) =>
        value.ToString("0.################E+0", CultureInfo.InvariantCulture).Replace('E', 'e');
}
