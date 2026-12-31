using Recorder.Transports.RabbitMq;

namespace Recorder.Core.Tests;

/// <summary>REC-002: the address in the ICD.</summary>
public class RabbitMqAddressRulesTests
{
    private readonly RabbitMqAddressRules _rules = new();

    [Theory]
    [InlineData("a.b", "a.b", true)]
    [InlineData("a.*", "a.b", true)]
    [InlineData("a.*", "a.b.c", false)]
    [InlineData("a.*", "a", false)]
    [InlineData("#", "", true)]
    [InlineData("a.#", "a", true)]
    [InlineData("a.#.d", "a.b.c.d", true)]
    [InlineData("a.#.d", "a.b.c", false)]
    [InlineData("#.b.*", "a.b.b.c", true)]
    [InlineData("a.b", "a.c", false)]
    public void Wildcards_follow_the_rules_of_a_topic_exchange(string pattern, string key, bool expected) =>
        Assert.Equal(expected, _rules.Match(TestIcd.Address("x", pattern), TestIcd.Address("x", key)) > 0);

    [Fact]
    public void An_exact_address_is_better_than_a_wildcard_and_an_exchange_alone()
    {
        int Rank(string exchange, string key) => _rules.Match(TestIcd.Address(exchange, key), TestIcd.Address("x", "a.b"));
        int[] ranks = [Rank("x", "a.b"), Rank("", "a.b"), Rank("x", "a.*"), Rank("", "#"), Rank("x", ""), Rank("", ""), Rank("y", "a.b")];
        Assert.Equal([7, 6, 5, 4, 3, 0, 0], ranks);
    }

    [Fact(Timeout = 5000)]
    public async Task Many_wildcards_do_not_block()
    {
        var pattern = string.Join('.', Enumerable.Repeat("#.a", 40));
        var key = string.Join('.', Enumerable.Repeat("a", 100)) + ".b";
        Assert.Equal(0, await Task.Run(() => _rules.Match(TestIcd.Address("x", pattern), TestIcd.Address("x", key))));
    }
}
