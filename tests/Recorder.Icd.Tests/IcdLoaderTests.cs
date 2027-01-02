using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Google.Protobuf;
using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Icd.Tests;

/// <summary>REC-001: Load an ICD.</summary>
public class IcdLoaderTests
{
    private readonly IcdLoader _loader = new();

    public static TheoryData<bool> BothFiles => [true, false];

    [Theory]
    [MemberData(nameof(BothFiles))]
    public void Both_files_give_the_same_messages(bool package)
    {
        var icd = Load(package);

        var message = icd.Messages.Single(m => m.TypeName == "oven.v1.OvenReading");
        Assert.Equal(("OvenReading", "oven", "oven", "display", 10d),
            (message.Name, message.Module, message.Sender, message.Receiver, message.RateHz));
        Assert.Equal("icd.oven", message.Address!.Parts["exchange"]);
        Assert.Equal("oven.reading", message.Address.Parts["routing_key"]);
        Assert.DoesNotContain(icd.Messages, m => m.TypeName == "common.v1.Dough");
    }

    [Theory]
    [MemberData(nameof(BothFiles))]
    public void Both_files_give_units_ranges_and_descriptions(bool package)
    {
        var icd = Load(package);

        var type = icd.Types["oven.v1.OvenReading"];
        Assert.Equal("Current state of an oven.", type.Description);
        var temperature = type.Fields.Single(f => f.Name == "temperature");
        Assert.Equal(("Temperature of the air.", "°C", 0d, 350d),
            (temperature.Description, temperature.Unit, temperature.Min, temperature.Max));
        Assert.Equal("What the oven does.", icd.Enums["oven.v1.OvenMode"].Description);
    }

    /// <summary>proto-icd after 0.5.0 exports no addresses. It marks a message with one line.</summary>
    [Fact]
    public void A_package_without_addresses_has_its_messages()
    {
        var icd = _loader.Load(PackageWithoutAddresses()).Value!;

        var message = Assert.Single(icd.Messages, m => m.TypeName == "oven.v1.OvenReading");
        Assert.Null(message.Address);
        Assert.Equal(("", "", null), (message.Sender, message.Receiver, message.RateHz));
        Assert.Equal("Current state of an oven.", icd.Types["oven.v1.OvenReading"].Description);
        Assert.DoesNotContain(icd.Messages, m => m.TypeName == "common.v1.Dough");
    }

    [Fact]
    public void A_package_contains_its_name_and_version() =>
        Assert.Equal(("Bakery", "1.0.0"), (Samples.FromPackage.Name, Samples.FromPackage.Version));

    [Theory]
    [InlineData(null, null)]
    [InlineData("Town Bakery", " ")]
    public void Definitions_need_a_name_and_a_version(string? name, string? version)
    {
        var identity = name is null ? null : new IcdIdentity(name, version!);
        Assert.Equal("icd-identity-required", _loader.Load(Samples.Definitions, identity).Issue!.Code);
    }

    [Fact]
    public void A_catalog_can_be_stored_as_json()
    {
        var json = JsonSerializer.Serialize(Samples.FromPackage);
        var copy = JsonSerializer.Deserialize<IcdCatalog>(json)!;
        Assert.Equal(json, JsonSerializer.Serialize(copy));
    }

    [Fact]
    public void A_package_can_be_loaded_again_without_a_restart()
    {
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(Samples.FromPackage.Messages.Count, _loader.Load(Samples.Package).Value!.Messages.Count);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello, this is a text file")]
    public void Another_file_is_refused(string content) =>
        Assert.Equal("icd-file-invalid", _loader.Load(System.Text.Encoding.UTF8.GetBytes(content)).Issue!.Code);

    [Fact]
    public void A_damaged_package_is_refused() =>
        Assert.Equal("icd-package-invalid", _loader.Load(Samples.Package.AsMemory(0, Samples.Package.Length / 2)).Issue!.Code);

    [Fact]
    public void Damaged_definitions_never_throw()
    {
        var random = new Random(1);
        for (var i = 0; i < 4000; i++)
        {
            var file = Samples.Definitions.ToArray();
            // The part after the standard file describes the messages.
            file[random.Next(i % 2 == 0 ? 0 : file.Length - 3000, file.Length)] = (byte)random.Next(256);
            var result = _loader.Load(file.AsMemory(0, i % 3 == 0 ? random.Next(file.Length) : file.Length), new IcdIdentity("a", "1"));
            Assert.True(result.Value is not null || result.Issue is not null);
        }
    }

    [Fact]
    public void A_range_without_an_end_can_be_stored()
    {
        var set = Google.Protobuf.Reflection.FileDescriptorSet.Parser.ParseFrom(Samples.Definitions);
        var field = set.File.Single(f => f.Name == "oven/v1/oven.proto").MessageType[0].Field.Single(f => f.Name == "temperature");
        var options = field.Options.ToByteArray();
        var max = options.AsSpan().LastIndexOf(BitConverter.GetBytes(350d));
        BitConverter.GetBytes(double.PositiveInfinity).CopyTo(options, max);
        field.Options = Google.Protobuf.Reflection.FieldOptions.Parser.ParseFrom(options);

        var icd = _loader.Load(set.ToByteArray(), new IcdIdentity("a", "1")).Value!;

        Assert.Null(icd.Types["oven.v1.OvenReading"].Fields.Single(f => f.Name == "temperature").Max);
        Assert.NotEmpty(JsonSerializer.Serialize(icd));
    }

    [Theory]
    [InlineData("<id></id><version>1</version>")]
    [InlineData("<id>A</id>")]
    public void A_package_without_a_name_or_version_is_refused(string metadata)
    {
        Assert.Equal("It has no name or no version.", _loader.Load(EmptyPackage(metadata)).Issue!.Parameters["reason"]);
    }

    [Fact]
    public void A_package_without_a_library_is_refused()
    {
        var issue = _loader.Load(EmptyPackage("<id>A</id><version>1</version>")).Issue!;
        Assert.Equal("icd-package-invalid", issue.Code);
        Assert.Contains("no library", issue.Parameters["reason"]);
    }

    private static byte[] PackageWithoutAddresses()
    {
        using var stream = new MemoryStream();
        stream.Write(Samples.Package);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, true))
        {
            var comments = archive.Entries.Single(e => e.FullName.StartsWith("lib/", StringComparison.Ordinal) && e.Name.EndsWith(".xml", StringComparison.Ordinal));
            using var file = comments.Open();
            var text = new StreamReader(file).ReadToEnd();
            text = Regex.Replace(text, "Sent by: .*", "Kind: message");
            text = Regex.Replace(text, "(Received by|Messages per second|Exchange|Routing key): .*", "");
            file.SetLength(0);
            file.Write(Encoding.UTF8.GetBytes(text));
        }

        return stream.ToArray();
    }

    private static byte[] EmptyPackage(string metadata)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            using var writer = new StreamWriter(archive.CreateEntry("a.nuspec").Open());
            writer.Write($"<package><metadata>{metadata}</metadata></package>");
        }

        return stream.ToArray();
    }

    private IcdCatalog Load(bool package) => package
        ? Samples.FromPackage
        : _loader.Load(Samples.Definitions, new IcdIdentity("Town Bakery", "1.0.0")).Value!;
}
