using System.Text.Json.Nodes;
using Recorder.Core.Filters;

namespace Recorder.Core.Tests;

/// <summary>REC-013. The user knows the filters of proto-monitor, so the results must be the same.</summary>
public class MessageFilterTests
{
    private static readonly JsonNode Expected =
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Expected", "filters-of-proto-monitor.json")))!;

    /// <summary>The file was written by the code of proto-monitor: each kind of value, compared in every way.</summary>
    [Fact]
    public void Every_comparison_has_the_result_of_proto_monitor()
    {
        var operators = Expected["operators"]!.AsArray().Select(o => (string)o!).ToList();
        var different = new List<string>();
        foreach (var comparison in Expected["comparisons"]!.AsArray())
        {
            var (field, value, results) = ((string)comparison![0]!, (string)comparison[1]!, (string)comparison[2]!);
            for (var i = 0; i < operators.Count; i++)
            {
                var text = $"{field} {operators[i]} {value}";
                if (FilterParser.Parse(text).Matches(new ContentOnly(Expected["content"]!)) != (results[i] == '1'))
                {
                    different.Add(text);
                }
            }
        }

        Assert.Empty(different);
    }

    [Fact]
    public void The_same_texts_are_valid_as_in_proto_monitor()
    {
        foreach (var syntax in Expected["syntax"]!.AsArray())
        {
            Assert.Equal(((string)syntax![0]!, (bool)syntax[1]!), ((string)syntax[0]!, IsValid((string)syntax[0]!)));
        }
    }

    [Fact]
    public void Conditions_are_combined_as_in_proto_monitor()
    {
        var content = new JsonObject { ["temperature"] = 200, ["mode"] = "BAKE", ["zero"] = 0 };
        foreach (var logic in Expected["logic"]!.AsArray())
        {
            Assert.Equal(((string)logic![0]!, (bool)logic[1]!), ((string)logic[0]!, FilterParser.Parse((string)logic[0]!).Matches(new ContentOnly(content))));
        }
    }

    [Theory]
    [InlineData("temperature > ", "value-expected", "14")]
    [InlineData("temperature 5", "operator-expected", "12")]
    [InlineData("> 5", "field-expected", "0")]
    [InlineData("(temperature > 5", "bracket-expected", "16")]
    [InlineData("temperature > 5 names == 'a'", "end-expected", "16")]
    [InlineData("temperature == 'a", "quote-expected", "15")]
    [InlineData("temperature = 5", "character-unexpected", "12")]
    public void An_error_has_a_position(string text, string problem, string position)
    {
        var issue = Create(text)!;
        Assert.Equal(("filter-invalid", problem, position), (issue.Code, issue.Parameters["problem"], issue.Parameters["position"]));
    }

    [Theory]
    [InlineData("temprature > 5", "temprature")]
    [InlineData("temperature > 5 && tray.idd == 1", "tray.idd")]
    [InlineData("trays.id == 1", "trays.id")]
    [InlineData("temperature.x == 1", "temperature.x")]
    [InlineData("names[0].x == 1", "names[0].x")]
    [InlineData("tray[0] == 1", "tray[0]")]
    public void A_field_that_the_message_cannot_have_is_an_error(string text, string field)
    {
        var issue = Create(text)!;
        Assert.Equal(("filter-field-unknown", field), (issue.Code, issue.Parameters["field"]));
        Assert.Equal($"{text.IndexOf(field, StringComparison.Ordinal)}", issue.Parameters["position"]);
    }

    [Theory]
    [InlineData("tray.id == 1")]
    [InlineData("trays[3].id == 1")]
    [InlineData("trays.length > 2")]
    [InlineData("names[0] == a")]
    [InlineData("by_name.any == 1")]
    [InlineData("time > 5")]
    public void A_field_that_the_message_can_have_is_valid(string text) => Assert.Null(Create(text));

    [Fact]
    public void A_very_long_or_deep_filter_is_an_error()
    {
        Assert.Equal("too-deep", Create(new string('(', 1000) + "temperature == 1" + new string(')', 1000))!.Parameters["problem"]);
        Assert.Equal("too-deep", Create(new string('!', 1000) + "temperature == 1")!.Parameters["problem"]);
        Assert.Equal("too-long", Create(new string(' ', 20_000))!.Parameters["problem"]);
    }

    private static Issue? Create(string text) => MessageFilter.Create(text, TestIcd.WithFields(), ["oven.v1.Reading"]).Issue;

    private static bool IsValid(string text)
    {
        try
        {
            FilterParser.Parse(text);
            return true;
        }
        catch (FilterException)
        {
            return false;
        }
    }

    private sealed class ContentOnly(JsonNode content) : IFilterFields
    {
        public bool TryGet(FieldPath path, out JsonNode? value) => path.TryGet(content, out value);
    }
}
