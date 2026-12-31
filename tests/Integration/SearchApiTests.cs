using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MessageTransport;
using Recorder.Core.Icd;
using Recorder.Core.Ports;
using Recorder.Icd;
using Recorder.Storage.Sqlite;

namespace Recorder.Integration.Tests;

/// <summary>REC-020 and REC-021 with the real program and a real recording. A broker is not needed.</summary>
public class SearchApiTests
{
    private const string Reading = "oven.v1.OvenReading";

    [Fact]
    public async Task A_recording_is_searched()
    {
        await using var host = await RunningHost.Start();
        var url = $"/api/recordings/{Record(host.Folder)}";

        var opened = (await host.Client.GetFromJsonAsync<JsonNode>(url))!;
        Assert.Equal((100L, Reading, 50L), ((long)opened["recording"]!["messages"]!, (string)opened["types"]![0]!, (long)opened["gaps"]![0]!["afterMessage"]!));

        var search = await Post(host, url + "/searches", new { conditions = new[] { "temperature >= 10 && $size == 9", "$message == 'OvenReading'" } });
        var searchUrl = $"/api/searches/{search["id"]}";
        while (!(bool)search["done"]!)
        {
            search = (await host.Client.GetFromJsonAsync<JsonNode>(searchUrl))!;
        }

        Assert.Equal((90L, 100L), ((long)search["matches"]!, (long)search["total"]!));
        var row = (await host.Client.GetFromJsonAsync<JsonNode>(searchUrl + "/rows?from=5&count=2&column=temperature&column=$size"))!["rows"]![0]!;
        Assert.Equal((16L, 15.0, 9), ((long)row["number"]!, (double)row["values"]![0]!, (int)row["values"]![1]!));
        Assert.Equal(90, (await host.Client.GetFromJsonAsync<JsonNode>(searchUrl + "/timeline?buckets=10"))!["matches"]!.AsArray().Sum(n => (int)n!));
        Assert.Equal(20, (int)(await host.Client.GetFromJsonAsync<JsonNode>(searchUrl + "/position?time=2030-01-01T00:00:30Z"))!["index"]!);

        var message = (await host.Client.GetFromJsonAsync<JsonNode>(url + "/messages/16"))!;
        Assert.Equal((15.0, Convert.ToBase64String(Temperature(15))), ((double)message["content"]!["temperature"]!, (string)message["body"]!));

        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.PostAsJsonAsync(url + "/filter/check", new { text = "temperature > 1" })).StatusCode);
        var wrong = await Post(host, url + "/searches", new { conditions = new[] { "$size > 1", "temprature > 1" } });
        Assert.Equal(("filter-field-unknown", "1", "0"),
            ((string)wrong["code"]!, (string)wrong["parameters"]!["condition"]!, (string)wrong["parameters"]!["position"]!));

        Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.PostAsJsonAsync(url + "/searches", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.PutAsJsonAsync("/api/filters", new { name = "x" })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync(searchUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync(searchUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Filters_are_kept()
    {
        await using var host = await RunningHost.Start();
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.PutAsJsonAsync("/api/filters", new { name = "Hot", conditions = new[] { "a > 1" } })).StatusCode);
        await host.Restart();
        Assert.Equal("a > 1", (string)(await host.Client.GetFromJsonAsync<JsonNode>("/api/filters"))![0]!["conditions"]![0]!);
        await host.Client.DeleteAsync("/api/filters?name=Hot");
        Assert.Empty((await host.Client.GetFromJsonAsync<JsonArray>("/api/filters"))!);
    }

    /// <summary>One message for each second, with its number minus 1 as temperature.</summary>
    private static string Record(string folder)
    {
        var start = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var icd = new IcdLoader().Load(File.ReadAllBytes(PathOf("Definitions")), new IcdIdentity("Bakery", "1.0.0")).Value!;
        var address = icd.Messages.Single(m => m.TypeName == Reading).Address!;
        using var writer = new RecordingStore(Path.Combine(folder, "recordings"), TimeProvider.System)
            .Create(new NewRecording("Test", "Broker", "rabbitmq", start, icd));
        var messages = Enumerable.Range(0, 100).Select(i =>
            (RecordingEntry)new RecordedMessage(start.AddSeconds(i), Reading, new TransportMessage(address, null, [], Temperature(i)))).ToList();
        messages.Insert(50, new RecordedGap(start.AddSeconds(50), start.AddSeconds(49.5), GapKind.Disconnected, 0, "Test"));
        writer.Append(messages);
        writer.Complete(start.AddSeconds(100), null);
        return writer.Id;
    }

    private static byte[] Temperature(double value) => [0x11, .. BitConverter.GetBytes(value)];

    private static string PathOf(string name) => typeof(SearchApiTests).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .Cast<System.Reflection.AssemblyMetadataAttribute>().Single(a => a.Key == name).Value!;

    private static async Task<JsonNode> Post(RunningHost host, string url, object body) =>
        (await (await host.Client.PostAsJsonAsync(url, body)).Content.ReadFromJsonAsync<JsonNode>())!;
}
