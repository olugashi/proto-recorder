using System.Text;
using MessageTransport.RabbitMq;

namespace MessageTransport.Tests;

/// <summary>REC-015, without a broker.</summary>
public class RabbitMqAddressFileTests
{
    private const string Complete = """
        {
          "HostName": "localhost", "Port": "5672", "Password": "secret", // A comment.
          "RabbitMQComponentsDefinition": {
            "Exchanges": [ { "Name": "bakery", "Type": "topic" } ],
            "Messages": [
              { "Type": "oven.v1.OvenReading", "ExchangeName": "bakery", "RoutingKey": "bakery.oven.reading" },
              { "Type": "oven.v1.OvenAlarm", "ExchangeName": "alarms" },
            ]
          }
        }
        """;

    [Theory]
    [InlineData("")]
    [InlineData("\uFEFF")]
    public void The_address_of_each_message_is_read(string start)
    {
        var addresses = Read(start + Complete);
        Assert.Equal(["oven.v1.OvenReading", "oven.v1.OvenAlarm"], addresses.Keys);
        Assert.Equal(new() { ["exchange"] = "bakery", ["routing_key"] = "bakery.oven.reading" }, addresses["oven.v1.OvenReading"].Parts.ToDictionary());
        Assert.Equal("", addresses["oven.v1.OvenAlarm"].Parts["routing_key"]);
    }

    [Theory]
    [InlineData("{\n\"Password\": secret }", "It is not valid JSON. Look at line 2.")]
    [InlineData("", "It is not valid JSON. Look at line 1.")]
    [InlineData("[]", "It has no list \"Messages\" in \"RabbitMQComponentsDefinition\".")]
    [InlineData("""{"RabbitMQComponentsDefinition":{"Messages":{}}}""", "It has no list \"Messages\" in \"RabbitMQComponentsDefinition\".")]
    [InlineData("""{"RabbitMQComponentsDefinition":{"Messages":[]}}""", "The list \"Messages\" is empty.")]
    [InlineData("""{"RabbitMQComponentsDefinition":{"Messages":[1]}}""", "An entry of \"Messages\" has no valid \"Type\".")]
    [InlineData("""{"RabbitMQComponentsDefinition":{"Messages":[{"Type":"a.B","ExchangeName":""}]}}""", "An entry of \"Messages\" has no valid \"ExchangeName\".")]
    [InlineData("""{"RabbitMQComponentsDefinition":{"Messages":[{"Type":"a.B","ExchangeName":"x","RoutingKey":5}]}}""", "An entry of \"Messages\" has no valid \"RoutingKey\".")]
    [InlineData("""{"RabbitMQComponentsDefinition":{"Messages":[{"Type":"\ud800","ExchangeName":"x"}]}}""", "It contains a text that is not valid.")]
    [InlineData("""{"RabbitMQComponentsDefinition":{"Messages":[{"Type":"a.B","ExchangeName":"x"},{"Type":"a.B","ExchangeName":"y"}]}}""", "The message a.B has more than one address.")]
    public void A_wrong_file_is_refused_with_the_reason(string file, string reason) =>
        Assert.Equal(reason, Assert.Throws<TransportException>(() => Read(file)).Message);

    private static IReadOnlyDictionary<string, Address> Read(string file) => new RabbitMqTransport().ReadAddresses(Encoding.UTF8.GetBytes(file));
}
