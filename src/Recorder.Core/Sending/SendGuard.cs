using MessageTransport;
using Recorder.Core.Connections;
using Recorder.Core.Ports;

namespace Recorder.Core.Sending;

/// <summary>
/// The only way to send (REC-032). It checks that the connection allows it, adds the mark, and writes the history.
/// </summary>
public sealed class SendGuard(ConnectionService connections, ISendHistory history, TimeProvider time)
{
    private const int MaxHistory = 200;

    public IReadOnlyList<SentEntry> History => history.Latest(MaxHistory);

    /// <param name="confirmedName">The name of the connection that the user confirmed.</param>
    /// <param name="confirmedSettings">The settings that it had then, without passwords.</param>
    /// <param name="kind">The kind of transport that the messages were made for.</param>
    internal async Task<Outcome<SendSession>> OpenAsync(
        string connectionId, string confirmedName, IReadOnlyDictionary<string, string> confirmedSettings, string kind, string source, long planned, CancellationToken ct)
    {
        if (connections.Find(connectionId) is not var (connection, transport, _))
        {
            return new Issue("connection-missing");
        }

        if (!connection.AllowSending)
        {
            return new Issue("sending-not-allowed", ("name", connection.Name));
        }

        if (connection.Name != confirmedName || !SendSession.SameSettings(connection.Settings, confirmedSettings))
        {
            return new Issue("connection-changed", ("name", connection.Name));
        }

        if (connection.Kind != kind)
        {
            return new Issue("replay-transport-differs");
        }

        var entry = new SentEntry(Guid.NewGuid().ToString("N"), time.GetUtcNow(), null, source, connection.Name, planned, SendCounts.None);
        var session = new SendSession(connections, connection, transport, history, entry, time);
        if (await session.ConnectAsync(ct) is { } issue)
        {
            return issue;
        }

        try
        {
            // Before the first message, so that there is a trace also after a crash.
            history.Write(entry);
            return session;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await session.CloseAsync();
            return new Issue("history-not-stored", ("reason", ex.Message));
        }
    }
}
