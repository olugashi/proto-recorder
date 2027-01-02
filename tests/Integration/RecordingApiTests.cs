using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MessageTransport;
using MessageTransport.RabbitMq;
using RabbitMQ.Client;

namespace Recorder.Integration.Tests;

/// <summary>
/// REC-010 to REC-014: the real program with a real broker, at localhost:5672 or RECORDER_TEST_RABBITMQ. To leave them
/// out: <c>dotnet test --filter Category!=RabbitMq</c>.
/// </summary>
[Trait("Category", "RabbitMq")]
public class RecordingApiTests
{
    private const string Reading = "oven.v1.OvenReading";
    private static readonly string[] Broker = (Environment.GetEnvironmentVariable("RECORDER_TEST_RABBITMQ") ?? "localhost:5672").Split(':');

    private readonly string _exchange = $"recorder-test-{Guid.NewGuid():N}";

    [Fact]
    public async Task Messages_are_recorded_listed_exported_and_imported()
    {
        await using var system = await StartSystem();
        await using var host = await StartHost();
        var connection = await Connect(host);

        var started = await Post(host, "/api/recorder/start", Plan(connection, "temperature > 200"));
        Assert.Equal("Recording", (string)started["state"]!);
        Assert.Equal("recording-running", (string)(await Post(host, "/api/recorder/start", Plan(connection, null)))["code"]!);
        await system.Send(Temperature(250), 3);
        await system.Send(Temperature(100), 2);

        var status = await Post(host, "/api/recorder/stop", null);
        Assert.Equal(("Stopped", 3L, 2L), ((string)status["state"]!, (long)status["messages"]!, (long)status["rejected"]!));

        var recording = (await host.Client.GetFromJsonAsync<JsonArray>("/api/recordings"))!.Single()!;
        var url = $"/api/recordings/{recording["id"]}";
        Assert.Equal((3L, true, "Town Bakery"), ((long)recording["messages"]!, (bool)recording["completed"]!, (string)recording["icdName"]!));
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.PatchAsJsonAsync(url, new { name = "New", description = "" })).StatusCode);

        var file = await host.Client.GetByteArrayAsync(url + "/file");
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.DeleteAsync(url)).StatusCode);
        var imported = await (await host.Client.PostAsync("/api/recordings", new ByteArrayContent(file))).Content.ReadFromJsonAsync<JsonNode>();
        Assert.Equal(("New", 3L), ((string)imported!["name"]!, (long)imported["messages"]!));

        // The password is only in its own file.
        Assert.Equal(["passwords.json"], Directory.GetFiles(host.Folder, "*", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("\"password\"")).Select(Path.GetFileName));
    }

    /// <summary>REC-015.</summary>
    [Fact]
    public async Task The_addresses_of_a_configuration_file_are_used()
    {
        await using var system = await StartSystem();
        await using var host = await StartHost();
        var connection = await Connect(host);
        var url = $"/api/connections/{connection}/addresses";
        var file = $$$"""
            {"Username":"guest","Password":"do-not-keep","RabbitMQComponentsDefinition":{"Messages":[{"Type":"{{{Reading}}}","ExchangeName":"{{{_exchange}}}","RoutingKey":"a"}]}}
            """;

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await host.Client.PutAsync(url, new StringContent("{}"))).StatusCode);
        var answer = await (await host.Client.PutAsync(url, new StringContent(file))).Content.ReadAsStringAsync();
        Assert.Equal(_exchange, (string)JsonNode.Parse(answer)!["addresses"]![Reading]!["parts"]!["exchange"]!);
        await host.Restart();
        Assert.DoesNotContain(Directory.GetFiles(host.Folder, "*", SearchOption.AllDirectories), f => File.ReadAllText(f).Contains("do-not-keep"));

        var plan = Plan(connection, null);
        plan["plan"]!["messages"]![0]!["address"] = null;
        Assert.Equal("Recording", (string)(await Post(host, "/api/recorder/start", plan))["state"]!);
        await system.Send(Temperature(250), 3);
        Assert.Equal(3L, (long)(await Post(host, "/api/recorder/stop", null))["types"]![0]!["messages"]!);
    }

    /// <summary>REC-012: after a crash, everything up to the last two seconds can be opened.</summary>
    [Fact]
    public async Task After_the_program_is_killed_the_recording_remains()
    {
        await using var system = await StartSystem();
        await using var host = await StartHost();
        await Post(host, "/api/recorder/start", Plan(await Connect(host), null));
        await system.Send(Temperature(250), 1000);
        await Task.Delay(TimeSpan.FromSeconds(2));

        await host.Restart();

        var recording = (await host.Client.GetFromJsonAsync<JsonArray>("/api/recordings"))!.Single()!;
        Assert.Equal((1000L, false, false), ((long)recording["messages"]!, (bool)recording["completed"]!, (bool)recording["damaged"]!));
        Assert.Null((string?)(await host.Client.GetFromJsonAsync<JsonNode>("/api/recorder"))!["id"]);
    }

    /// <summary>REC-030 to REC-032: what is replayed is identical to the original, and is recognized.</summary>
    [Fact]
    public async Task A_recording_is_replayed()
    {
        await using var system = await StartSystem();
        await using var host = await StartHost();
        var connection = await Connect(host);
        await Post(host, "/api/recorder/start", Plan(connection, null));
        await system.Send(Temperature(250), 300);
        await system.Send(Temperature(100), 2);
        await Post(host, "/api/recorder/stop", null);
        var recording = (string)(await host.Client.GetFromJsonAsync<JsonArray>("/api/recordings"))!.Single()!["id"]!;

        var summary = await Post(host, "/api/replay/summary", new JsonObject { ["recordingId"] = recording, ["conditions"] = new JsonArray("temperature > 200") });
        Assert.Equal((300L, _exchange), ((long)summary["types"]![0]!["messages"]!, (string)summary["types"]![0]!["addresses"]![0]!["address"]!["parts"]!["exchange"]!));
        var request = new JsonObject
        {
            ["summaryId"] = summary["id"]!.DeepClone(), ["connectionId"] = connection, ["connectionName"] = "Test", ["messages"] = 300,
            ["connectionSettings"] = (await host.Client.GetFromJsonAsync<JsonArray>("/api/connections"))![0]!["settings"]!.DeepClone(),
            ["includeUnrecognized"] = false, ["timing"] = new JsonObject { ["mode"] = "Rate", ["rate"] = 300 }, ["replacements"] = new JsonArray(),
        };
        Assert.Equal("sending-not-allowed", (string)(await Post(host, "/api/replay/start", request))["code"]!);

        var allowed = Connection();
        allowed["allowSending"] = true;
        (await host.Client.PutAsJsonAsync($"/api/connections/{connection}", allowed)).EnsureSuccessStatusCode();
        var plan = Plan(connection, null);
        plan["plan"]!["includeReplayed"] = true;
        await Post(host, "/api/recorder/start", plan);
        Assert.Equal("Running", (string)(await Post(host, "/api/replay/start", request))["state"]!);
        Assert.Equal("Paused", (string)(await Post(host, "/api/replay/pause", null))["state"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await host.Client.DeleteAsync($"/api/recordings/{recording}")).StatusCode);
        await Post(host, "/api/replay/next", null);
        await Post(host, "/api/replay/continue", null);
        JsonNode status;
        do
        {
            await Task.Delay(50);
            status = (await host.Client.GetFromJsonAsync<JsonNode>("/api/replay"))!;
        }
        while ((string)status["state"]! != "Ended");

        Assert.Equal((300L, null), ((long)status["counts"]!["accepted"]!, status["problem"]));
        Assert.Equal(300, (long)(await Post(host, "/api/recorder/stop", null))["messages"]!);
        await host.Restart();
        var sent = (await host.Client.GetFromJsonAsync<JsonArray>("/api/sent"))!.Single()!;
        Assert.Equal(("Test", 300L), ((string)sent["connection"]!, (long)sent["counts"]!["accepted"]!));
    }

    [Fact]
    public async Task Connections_are_tested_and_kept_without_showing_the_password()
    {
        await using var host = await RunningHost.Start();
        var id = await Connect(host);
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.PostAsJsonAsync($"/api/connections/test?id={id}", Connection())).StatusCode);
        var wrong = Connection();
        wrong["secrets"]!["password"] = "wrong";
        Assert.Equal("connection-failed", (string)(await Post(host, "/api/connections/test", wrong))["code"]!);

        await host.Restart();

        var stored = (await host.Client.GetFromJsonAsync<JsonArray>("/api/connections"))!.Single()!;
        Assert.Equal((id, false, "password"), ((string)stored["id"]!, (bool)stored["allowSending"]!, (string)stored["storedSecrets"]![0]!));
        Assert.False(stored["settings"]!.AsObject().ContainsKey("password"));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(host.Folder, "passwords.json")));
        }
    }

    [Fact]
    public async Task Choices_are_saved_and_filters_are_checked()
    {
        await using var host = await StartHost();
        var plan = new JsonObject { ["name"] = "Ovens", ["plan"] = Plan("", "temperature > 200")["plan"]!.DeepClone() };
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.PutAsJsonAsync("/api/plans", plan)).StatusCode);
        await host.Restart();
        var saved = (await host.Client.GetFromJsonAsync<JsonArray>("/api/plans"))!.Single()!;
        Assert.Equal(Reading, (string)saved["plan"]!["messages"]![0]!["typeName"]!);
        await host.Client.DeleteAsync("/api/plans?name=Ovens");
        Assert.Empty((await host.Client.GetFromJsonAsync<JsonArray>("/api/plans"))!);

        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.PostAsJsonAsync("/api/filters/check", new { typeName = Reading, text = "temperature > 200" })).StatusCode);
        Assert.Equal("filter-field-unknown", (string)(await Post(host, "/api/filters/check", new JsonObject { ["typeName"] = Reading, ["text"] = "x == 1" }))["code"]!);
        Assert.Equal("plan-message-missing", (string)(await Post(host, "/api/filters/check", new JsonObject { ["typeName"] = "x", ["text"] = "x == 1" }))["code"]!);
    }

    private static async Task<RunningHost> StartHost()
    {
        var host = await RunningHost.Start();
        var definitions = IcdApiTests.FileOf("Definitions");
        (await host.Client.PutAsync("/api/icd?name=Town%20Bakery&version=1.0.0", new ByteArrayContent(definitions))).EnsureSuccessStatusCode();
        return host;
    }

    private static JsonObject Connection() => new()
    {
        ["name"] = "Test", ["kind"] = "rabbitmq", ["allowSending"] = false, ["secrets"] = new JsonObject { ["password"] = "guest" },
        ["settings"] = new JsonObject { ["host"] = Broker[0], ["port"] = Broker[1], ["virtual_host"] = "/", ["user"] = "guest", ["tls"] = "false" },
    };

    private static async Task<string> Connect(RunningHost host) => (string)(await Post(host, "/api/connections", Connection()))["id"]!;

    private static async Task<JsonNode> Post(RunningHost host, string url, JsonNode? body) =>
        (await (await host.Client.PostAsJsonAsync(url, body)).Content.ReadFromJsonAsync<JsonNode>())!;

    /// <summary>A message in which only the field 2, a double, is set.</summary>
    private static byte[] Temperature(double value) => [0x11, .. BitConverter.GetBytes(value)];

    private JsonObject Plan(string connection, string? filter) => new()
    {
        ["name"] = "", ["connectionId"] = connection,
        ["plan"] = new JsonObject
        {
            ["otherAddresses"] = new JsonArray(),
            ["messages"] = new JsonArray(new JsonObject
            {
                ["typeName"] = Reading, ["filter"] = filter,
                ["address"] = new JsonObject { ["parts"] = new JsonObject { ["exchange"] = _exchange, ["routing_key"] = "a" } },
            }),
        },
    };

    private Task<TestSystem> StartSystem() => TestSystem.Start(_exchange);

    /// <summary>The system that is recorded.</summary>
    private sealed class TestSystem(string exchange, IConnection connection, IChannel channel, IMessageSender sender) : IAsyncDisposable
    {
        public static async Task<TestSystem> Start(string exchange)
        {
            var connection = await new ConnectionFactory { HostName = Broker[0], Port = int.Parse(Broker[1]) }.CreateConnectionAsync();
            var channel = await connection.CreateChannelAsync();
            await channel.ExchangeDeclareAsync(exchange, ExchangeType.Direct);
            var settings = Connection()["settings"]!.AsObject().ToDictionary(s => s.Key, s => (string)s.Value!);
            settings["password"] = "guest";
            return new TestSystem(exchange, connection, channel, await new RabbitMqTransport().OpenSenderAsync(new ConnectionSettings(settings), default));
        }

        public async Task Send(byte[] body, int count)
        {
            var address = new Address(new Dictionary<string, string> { ["exchange"] = exchange, ["routing_key"] = "a" });
            var results = await Task.WhenAll(Enumerable.Range(0, count).Select(_ => sender.SendAsync(new TransportMessage(address, null, [], body), default)));
            Assert.All(results, r => Assert.Equal(SendStatus.Accepted, r.Status));
        }

        public async ValueTask DisposeAsync()
        {
            await sender.DisposeAsync();
            await channel.ExchangeDeleteAsync(exchange);
            await connection.DisposeAsync();
        }
    }
}
