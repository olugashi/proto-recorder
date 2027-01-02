// Measures REC-012 with the running program and a broker at localhost:5672 (guest).
// dotnet run -c Release --project tests/Load -- <address of the program> <messages per second> <seconds> [bytes]
// The program must have an ICD. Its data folder should be an empty one: --DataFolder <folder>
//
// Creates a recording with many messages, for REC-020:
// dotnet run -c Release --project tests/Load -- generate <data folder> <file of the ICD> <messages>
//
// Measures REC-031 with the newest recording, which must be a generated one (100 messages per second at factor 1):
// dotnet run -c Release --project tests/Load -- replay <address of the program> <factor>
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MessageTransport;
using MessageTransport.RabbitMq;
using RabbitMQ.Client;
using Recorder.Load;

if (args[0] == "generate")
{
    Generator.Run(args[1], args[2], int.Parse(args[3]));
    return 0;
}

if (args[0] == "replay")
{
    return await ReplayCheck.RunAsync(args[1], double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture));
}

var (url, rate, seconds, size) = (args[0], int.Parse(args[1]), int.Parse(args[2]), args.Length > 3 ? int.Parse(args[3]) : 1024);
using var client = new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromMinutes(2) };
var settings = new Dictionary<string, string> { ["host"] = "localhost", ["port"] = "5672", ["virtual_host"] = "/", ["user"] = "guest" };
var exchange = $"recorder-load-{Guid.NewGuid():N}";
await using var connection = await new ConnectionFactory { HostName = "localhost" }.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic);
try
{
    var address = new Address(new Dictionary<string, string> { ["exchange"] = exchange, ["routing_key"] = "load" });
    var stored = await Post("/api/connections", new
    {
        name = exchange, kind = RabbitMqTransport.Kind, allowSending = false, settings, secrets = new { password = "guest" },
    });
    await Post("/api/recorder/start", new
    {
        name = "Load", connectionId = (string)stored["id"]!, plan = new { messages = Array.Empty<object>(), otherAddresses = new[] { address } },
    });

    await using var sender = await new RabbitMqTransport().OpenSenderAsync(
        new ConnectionSettings(settings.Append(new("password", "guest")).ToDictionary()), default);
    var body = new byte[size];
    Random.Shared.NextBytes(body);
    var message = new TransportMessage(address, "load.v1.Message", new JsonObject { ["content_type"] = "application/x-protobuf" }, body);
    var watch = Stopwatch.StartNew();
    long sent = 0;
    var refused = 0;
    var pending = new List<Task<SendResult>>();
    while (watch.Elapsed.TotalSeconds < seconds)
    {
        for (var due = (long)(watch.Elapsed.TotalSeconds * rate); sent < due; sent++)
        {
            pending.Add(sender.SendAsync(message, default));
        }

        if (pending.Count > 1000)
        {
            refused += (await Task.WhenAll(pending)).Count(r => r.Status != SendStatus.Accepted);
            pending.Clear();
        }

        await Task.Delay(5);
    }

    refused += (await Task.WhenAll(pending)).Count(r => r.Status != SendStatus.Accepted);
    var sending = watch.Elapsed.TotalSeconds;
    var status = await Post("/api/recorder/stop", new { });
    var messages = (long)status["messages"]!;
    Console.WriteLine($"Sent {sent} messages in {sending:0} s ({sent / sending:0} per second), refused {refused}.");
    Console.WriteLine($"Recorded {messages}, gaps {status["gapCount"]}, size {(long)status["fileSize"]! / 1e6:0} MB, "
        + $"stopping took {watch.Elapsed.TotalSeconds - sending:0.0} s, problem: {status["problem"]?.ToJsonString() ?? "none"}.");
    return messages == sent ? 0 : 1;
}
finally
{
    await channel.ExchangeDeleteAsync(exchange);
}

async Task<JsonNode> Post(string path, object content)
{
    var response = await client.PostAsJsonAsync(path, content);
    var answer = (await response.Content.ReadFromJsonAsync<JsonNode>())!;
    return response.IsSuccessStatusCode ? answer : throw new InvalidOperationException(answer.ToJsonString());
}
