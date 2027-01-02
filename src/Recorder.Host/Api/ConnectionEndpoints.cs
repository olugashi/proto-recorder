using Recorder.Core;
using Recorder.Core.Connections;

namespace Recorder.Host.Api;

internal static class ConnectionEndpoints
{
    public static void MapConnectionEndpoints(this WebApplication app)
    {
        app.MapGet("/api/transports", (ConnectionService connections) => connections.Transports);

        // A password is never in a response. The UI learns only that it is stored.
        app.MapGet("/api/connections", (ConnectionService connections) => connections.All.Select(c => Answer(c, connections)));

        app.MapPost("/api/connections", (ConnectionRequest request, ConnectionService connections) => Save(null, request, connections));
        app.MapPut("/api/connections/{id}", (string id, ConnectionRequest request, ConnectionService connections) => Save(id, request, connections));
        app.MapDelete("/api/connections/{id}", (string id, ConnectionService connections) => Answers.Of(connections.Delete(id)));

        // The body is a configuration file. Only its addresses are kept.
        app.MapPut("/api/connections/{id}/addresses", async (string id, HttpRequest request, ConnectionService connections, CancellationToken ct) =>
        {
            using var file = new MemoryStream();
            await request.Body.CopyToAsync(file, ct);
            return Answer(connections.LoadAddresses(id, file.ToArray()), connections);
        });

        // Tests the values in the form. The ID tells where the stored passwords are.
        app.MapPost("/api/connections/test", async (string? id, ConnectionRequest request, ConnectionService connections, CancellationToken ct) =>
            Answers.Of(await connections.TestAsync(id, request.Input, request.Secrets, ct)));
    }

    private static IResult Save(string? id, ConnectionRequest request, ConnectionService connections) =>
        Answer(connections.Save(id, request.Input, request.Secrets), connections);

    private static IResult Answer(Outcome<Connection> result, ConnectionService connections) =>
        result.Issue is { } issue ? Answers.Of(issue) : Results.Ok(Answer(result.Value!, connections));

    private static object Answer(Connection connection, ConnectionService connections) => new
    {
        connection.Id,
        connection.Name,
        connection.Kind,
        connection.AllowSending,
        connection.MarkSent,
        connection.Settings,
        connection.Addresses,
        StoredSecrets = connections.SecretNamesOf(connection.Id),
    };

    /// <param name="Secrets">Only the passwords that the user changed. Null removes one.</param>
    private sealed record ConnectionRequest(
        string Name, string Kind, bool AllowSending, Dictionary<string, string> Settings, Dictionary<string, string?> Secrets,
        bool MarkSent = true)
    {
        public ConnectionInput Input => new(Name, Kind, AllowSending, Settings, MarkSent);
    }
}
