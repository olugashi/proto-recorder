using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MessageTransport;
using MessageTransport.RabbitMq;
using RabbitMQ.Client;

namespace Recorder.Load;

/// <summary>Replays the newest recording to an own exchange, and compares the times of arrival with the recorded intervals.</summary>
internal static class ReplayCheck
{
    public static async Task<int> RunAsync(string url, double factor)
    {
        using var client = new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromMinutes(2) };
        var settings = new Dictionary<string, string> { ["host"] = "localhost", ["port"] = "5672", ["virtual_host"] = "/", ["user"] = "guest" };
        var exchange = $"recorder-load-{Guid.NewGuid():N}";
        await using var connection = await new ConnectionFactory { HostName = "localhost" }.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic);
        try
        {
            var recording = (await client.GetFromJsonAsync<JsonArray>("/api/recordings"))![0]!;
            var stored = await Post("/api/connections", new
            {
                name = exchange, kind = RabbitMqTransport.Kind, allowSending = true, settings, secrets = new { password = "guest" },
            });
            await using var receiver = await new RabbitMqTransport().OpenReceiverAsync(
                new ConnectionSettings(settings.Append(new("password", "guest")).ToDictionary()),
                [new Address(new Dictionary<string, string> { ["exchange"] = exchange, ["routing_key"] = "#" })], new ArrivalClock(TimeProvider.System), default);
            var arrivals = new List<DateTimeOffset>();
            var reading = Task.Run(async () =>
            {
                await foreach (var item in receiver.ReadAsync(default))
                {
                    if (item is MessageReceived received)
                    {
                        arrivals.Add(received.Time);
                    }
                }
            });

            var summary = await Post("/api/replay/summary", new { recordingId = (string)recording["id"]!, conditions = Array.Empty<string>() });
            var messages = summary["types"]!.AsArray().Sum(t => (long)t!["messages"]!);
            await Post("/api/replay/start", new
            {
                summaryId = (string)summary["id"]!, connectionId = (string)stored["id"]!, connectionName = exchange, connectionSettings = stored["settings"], messages, includeUnrecognized = true,
                timing = new { mode = "Original", factor },
                replacements = new[] { new { typeName = (string?)null, address = new { parts = new Dictionary<string, string> { ["exchange"] = exchange } } } },
            });
            JsonNode status;
            do
            {
                await Task.Delay(500);
                status = (await client.GetFromJsonAsync<JsonNode>("/api/replay"))!;
            }
            while ((string)status["state"]! != "Ended");

            await receiver.StopAsync();
            await reading;

            // The generator writes one message every 10 ms.
            var errors = arrivals.Index().Select(a => ((a.Item - arrivals[0]).TotalMilliseconds) - (a.Index * 10 / factor)).ToList();
            var middle = errors.Order().ElementAt(errors.Count / 2);
            var sorted = errors.Select(e => Math.Abs(e - middle)).Order().ToList();
            Console.WriteLine($"Replayed {status["sent"]} of {messages} at {100 * factor} per second, counts {status["counts"]!.ToJsonString()}, "
                + $"problem {status["problem"]?.ToJsonString() ?? "none"}.");
            Console.WriteLine($"Left more than 10 ms late: {status["late"]} ({100.0 * (long)status["late"]! / messages:0.00} %).");
            Console.WriteLine($"Arrived {arrivals.Count}. Distance from the recorded interval: 50 % {sorted[sorted.Count / 2]:0.0} ms, "
                + $"99 % {sorted[sorted.Count * 99 / 100]:0.0} ms, most {sorted[^1]:0.0} ms.");
            return arrivals.Count == messages && (long)status["late"]! * 100 <= messages ? 0 : 1;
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
    }
}
