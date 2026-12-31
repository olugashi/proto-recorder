using System.Text.Json.Nodes;
using Bakery.Types.V1;
using Google.Protobuf;
using Google.Protobuf.Reflection;
using Google.Protobuf.WellKnownTypes;
using Recorder.Core.Ports;

namespace Recorder.Icd.Tests;

/// <summary>REC-003: Show content. The classes that protoc generated give the expected result.</summary>
public class MessageCodecTests
{
    private const string AllTypesName = "types.v1.AllTypes";

    private static readonly JsonFormatter Formatter = new(JsonFormatter.Settings.Default
        .WithPreserveProtoFieldNames(true)
        .WithFormatDefaultValues(true)
        .WithTypeRegistry(TypeRegistry.FromMessages(AllTypes.Descriptor)));

    public static TheoryData<string> Names => [.. Messages.Keys];

    private static Dictionary<string, AllTypes> Messages { get; } = new()
    {
        ["empty"] = new(),
        ["largest numbers"] = new()
        {
            ADouble = double.MaxValue, AFloat = float.MaxValue, AnInt32 = int.MaxValue, AnInt64 = long.MaxValue, AUint32 = uint.MaxValue,
            AUint64 = ulong.MaxValue, ASint32 = int.MaxValue, ASint64 = long.MaxValue, AFixed32 = uint.MaxValue, AFixed64 = ulong.MaxValue,
            AnSfixed32 = int.MaxValue, AnSfixed64 = long.MaxValue, ABool = true,
        },
        ["smallest numbers"] = new()
        {
            ADouble = double.MinValue, AFloat = 0.1f, AnInt32 = int.MinValue, AnInt64 = long.MinValue, ASint32 = int.MinValue,
            ASint64 = long.MinValue, AnSfixed32 = int.MinValue, AnSfixed64 = long.MinValue, Color = AllTypes.Types.Color.Blue,
        },
        ["not a number"] = new() { ADouble = double.NaN, AFloat = float.NegativeInfinity, Doubles = { double.PositiveInfinity, -0.5 } },
        ["text and bytes"] = new() { AString = "שלום \"°C\"\n", SomeBytes = ByteString.CopyFrom(0, 255, 7) },
        ["optional with default values"] = new() { OptionalInt32 = 0, OptionalString = "" },
        ["unknown enum value"] = new() { Color = (AllTypes.Types.Color)77, Colors = { AllTypes.Types.Color.Red, (AllTypes.Types.Color)9 } },
        ["structures"] = new() { Inner = new() { Id = 1, Next = new() { Name = "b", Next = new() } }, Inners = { new AllTypes.Types.Inner(), new AllTypes.Types.Inner { Id = 2 } } },
        ["lists"] = new() { Packed = { 1, -1, 300 }, Unpacked = { -5, 5 }, Strings = { "", "a" } },
        ["maps"] = new()
        {
            ByName = { ["a"] = new() { Id = 1 }, [""] = new() }, ByNumber = { [-3] = 0, [0] = 1.5 }, ByBool = { [true] = AllTypes.Types.Color.Red, [false] = 0 },
        },
        ["oneof with a default value"] = new() { ChoiceText = "" },
        ["oneof with a structure"] = new() { ChoiceInner = new() },
        ["standard types"] = new()
        {
            Time = new() { Seconds = 1_700_000_000, Nanos = 120_000_000 }, Duration = new() { Seconds = -1, Nanos = -500 },
            Mask = new() { Paths = { "some_field.other_one" } }, Empty = new(), WrappedInt64 = 0, WrappedString = "a",
            Times = { new Timestamp(), new Timestamp { Seconds = -62135596800, Nanos = 1 } },
        },
        ["any"] = new() { Any = Any.Pack(new AllTypes.Types.Inner { Id = 4 }) },
        ["any with a standard type"] = new() { Any = Any.Pack(new Duration { Seconds = 3 }) },
        ["struct"] = new()
        {
            Struct = new()
            {
                Fields =
                {
                    ["a"] = Value.ForNumber(1.5), ["b"] = Value.ForNull(), ["c"] = Value.ForList(Value.ForBool(true), Value.ForString("x")),
                    ["d"] = Value.ForStruct(new Struct()),
                },
            },
            Value = Value.ForString("text"),
        },
    };

    [Theory]
    [MemberData(nameof(Names))]
    public void The_result_is_the_same_as_with_generated_classes(string name)
    {
        var body = Messages[name].ToByteArray();
        var decoded = Decode(AllTypesName, body);
        Assert.Null(decoded.Error);
        Assert.Empty(decoded.Unknown);
        AssertSame(Formatter.Format(AllTypes.Parser.ParseFrom(body)), decoded.Content);
    }

    /// <summary>Two messages after each other are one message: values replace each other, structures and lists grow.</summary>
    [Fact]
    public void Every_combination_of_two_messages_is_merged_as_with_generated_classes()
    {
        foreach (var first in Messages.Values)
        {
            foreach (var second in Messages.Values)
            {
                byte[] body = [.. first.ToByteArray(), .. second.ToByteArray()];
                AssertSame(Formatter.Format(AllTypes.Parser.ParseFrom(body)), Decode(AllTypesName, body).Content);
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Random_damage_is_found_like_with_generated_classes(int seed)
    {
        var random = new Random(seed);
        var bodies = Messages.Values.Select(m => m.ToByteArray()).Where(b => b.Length > 0).ToList();
        var valid = 0;
        for (var i = 0; i < 20000; i++)
        {
            var body = bodies[random.Next(bodies.Count)].ToArray();
            for (var n = random.Next(1, 4); n > 0; n--)
            {
                body[random.Next(body.Length)] = (byte)random.Next(256);
            }

            var decoded = Decode(AllTypesName, body);
            AllTypes message;
            try
            {
                message = AllTypes.Parser.ParseFrom(body);
            }
            catch (Exception ex) when (ex is InvalidProtocolBufferException or InvalidOperationException)
            {
                Assert.True(decoded.Error is not null, $"No error for {Convert.ToHexString(body)}");
                Assert.InRange(decoded.Error.Position, 0, body.Length);
                continue;
            }

            string expected;
            try
            {
                expected = Formatter.Format(message);
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidProtocolBufferException)
            {
                // The formatter refuses some values, such as a date outside its range. They must still be shown.
                continue;
            }

            if (decoded.Error is { } error && (IsReadLeniently(message) || IsNegativeLength(body, error)))
            {
                continue;
            }

            Assert.True(decoded.Error is null, $"{decoded.Error} for {Convert.ToHexString(body)}");

            if (message.Any is { } any && !Samples.FromPackage.Types.ContainsKey(Any.GetTypeName(any.TypeUrl)))
            {
                // The formatter hides an unknown type. This program shows its bytes.
                Assert.Equal(Convert.ToBase64String(any.Value.Span), (string?)decoded.Content["any"]!["value"]);
                continue;
            }

            AssertSame(expected, decoded.Content, Convert.ToHexString(body));
            valid++;
        }

        Assert.True(valid > 1000);
    }

    [Fact]
    public void The_fields_before_the_damage_are_shown()
    {
        var body = new AllTypes { ADouble = 2, AString = "abcdef" }.ToByteArray();
        var decoded = Decode(AllTypesName, body.AsMemory(0, body.Length - 2));
        Assert.Equal(new DecodeError(DecodeErrorCode.Truncated, 11), decoded.Error);
        Assert.Equal(2, (double)decoded.Content["a_double"]!);
    }

    [Fact]
    public void A_damaged_text_does_not_hide_the_other_fields()
    {
        byte[] body = [0x72, 0x02, 0x41, 0xFF, 0x68, 0x01];
        var decoded = Decode(AllTypesName, body);
        Assert.Equal(new DecodeError(DecodeErrorCode.InvalidText, 2), decoded.Error);
        Assert.Equal("A\uFFFD", (string)decoded.Content["a_string"]!);
        Assert.True((bool)decoded.Content["a_bool"]!);
    }

    /// <summary>Such a message is small, and must not stop a recording.</summary>
    [Theory(Timeout = 10000)]
    [InlineData(40, null)]
    [InlineData(20000, DecodeErrorCode.TooDeep)]
    public async Task Any_inside_any_is_limited(int levels, DecodeErrorCode? expected)
    {
        var any = Any.Pack(new Duration());
        for (var i = 0; i < levels; i++)
        {
            any = Any.Pack(any);
        }

        var body = new AllTypes { Any = any }.ToByteArray();
        var decoded = await Task.Run(() => Decode(AllTypesName, body));
        Assert.Equal(expected, decoded.Error?.Code);
        Assert.NotEmpty(decoded.Content.ToJsonString());
    }

    [Fact]
    public void Damage_and_unknown_fields_inside_any_are_reported()
    {
        // Field 1 is 5, field 9 is not in the ICD, and field 2 is a text of which the end is missing.
        var any = new Any { TypeUrl = "x/types.v1.AllTypes.Inner", Value = ByteString.CopyFrom(0x08, 0x05, 0x48, 0x07, 0x12, 0x04, 0x41) };
        var body = new AllTypes { Any = any }.ToByteArray();

        var decoded = Decode(AllTypesName, body);

        Assert.Equal(new DecodeError(DecodeErrorCode.Truncated, body.Length - 1), decoded.Error);
        Assert.Equal(("any", 9), decoded.Unknown.Select(u => (u.Path, u.Number)).Single());
        Assert.Equal(5, (int)decoded.Content["any"]!["id"]!);
    }

    [Fact]
    public void Structures_that_are_too_deep_give_an_error()
    {
        var inner = new AllTypes.Types.Inner();
        for (var i = 0; i < 200; i++)
        {
            inner = new() { Next = inner };
        }

        Assert.Equal(DecodeErrorCode.TooDeep, Decode(AllTypesName, new AllTypes { Inner = inner }.ToByteArray()).Error!.Code);
    }

    [Fact]
    public void Fields_that_are_not_in_the_icd_are_shown_with_their_number()
    {
        // Field 9 is unknown in the structure, and field 200 in the message.
        byte[] inner = [0x08, 0x05, 0x48, 0x96, 0x01];
        byte[] body = [0x8A, 0x01, (byte)inner.Length, .. inner, 0xC2, 0x0C, 0x02, 0x41, 0x42];

        var decoded = Decode("types.v1.OldTypes", body);

        Assert.Null(decoded.Error);
        Assert.Equal(5, (int)decoded.Content["inner"]!["id"]!);
        Assert.Equal([("inner", 9, "9601"), ("", 200, "4142")],
            decoded.Unknown.Select(u => (u.Path, u.Number, Convert.ToHexString(u.Bytes.Span))));
    }

    /// <summary>
    /// The generated classes accept some damage inside maps and wrappers, such as a wire type that does not exist, or a
    /// length after the end. This program reports it.
    /// </summary>
    private static bool IsReadLeniently(AllTypes message) =>
        message.ByName.Count + message.ByNumber.Count + message.ByBool.Count > 0 || message.Struct is not null || message.Value is not null
        || message.WrappedInt64 is not null || message.WrappedString is not null;

    /// <summary>The generated classes read a packed list with a negative length as an empty list.</summary>
    private static bool IsNegativeLength(byte[] body, DecodeError error) =>
        error.Code == DecodeErrorCode.Invalid && new CodedInputStream(body, error.Position, body.Length - error.Position).ReadInt32() < 0;

    private static DecodedMessage Decode(string type, ReadOnlyMemory<byte> body) => new MessageCodec().Decode(Samples.FromPackage, type, body);

    private static void AssertSame(string expected, JsonNode actual, string? input = null)
    {
        var options = new JsonNodeOptions();
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected, options), JsonNode.Parse(actual.ToJsonString())),
            $"{input}\nExpected: {expected}\nActual:   {actual.ToJsonString()}");
    }
}
