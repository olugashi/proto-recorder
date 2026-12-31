using Recorder.Core.Icd;
using Recorder.Core.Messages;
using Recorder.Transports.RabbitMq;

namespace Recorder.Core.Tests;

/// <summary>REC-002: Recognize messages.</summary>
public class MessageRecognizerTests
{
    private static readonly IcdCatalog Icd = TestIcd.Create(
        TestIcd.Message("oven.v1.OvenReading", "icd.oven", "oven.reading"),
        TestIcd.Message("oven.v1.OvenAlarm", "icd.oven", "alarm.*"),
        TestIcd.Message("door.v1.Opened", "icd.door", "state"),
        TestIcd.Message("door.v1.Closed", "icd.door", "state"),
        TestIcd.Message("door.v1.Status", null, null));

    [Theory]
    [InlineData("OvenReading")]
    [InlineData("oven.v1.OvenReading")]
    [InlineData("type.googleapis.com/oven.v1.OvenReading")]
    public void The_type_of_the_sender_comes_first(string type) =>
        Assert.Equal("oven.v1.OvenReading", Recognize("icd.oven", "alarm.high", type).Message!.TypeName);

    [Theory]
    [InlineData("oven.reading", "oven.v1.OvenReading")]
    [InlineData("alarm.high", "oven.v1.OvenAlarm")]
    public void The_address_comes_second(string key, string expected) =>
        Assert.Equal(expected, Recognize("icd.oven", key, "something else").Message!.TypeName);

    [Fact]
    public void The_name_in_the_address_comes_last() =>
        Assert.Equal("door.v1.Status", Recognize("other", "a.b.Status").Message!.TypeName);

    [Fact]
    public void Two_messages_with_the_same_address_are_not_guessed()
    {
        var result = Recognize("icd.door", "state");
        Assert.Equal((null, UnrecognizedReason.SeveralMessages), (result.Message, result.Reason));
        Assert.Equal(["Opened", "Closed"], result.Names);
        Assert.Equal("Closed", Recognize("icd.door", "state", "Closed").Message!.Name);
    }

    [Fact]
    public void A_structure_and_an_unknown_address_have_different_reasons()
    {
        Assert.Equal(UnrecognizedReason.Structure, Recognize("x", "y", "Dough").Reason);
        Assert.Equal(UnrecognizedReason.UnknownAddress, Recognize("x", "y").Reason);
    }

    private static Recognition Recognize(string exchange, string key, string? type = null) =>
        new MessageRecognizer(Icd, new RabbitMqAddressRules()).Recognize(TestIcd.Address(exchange, key), type);
}
