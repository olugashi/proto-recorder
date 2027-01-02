using Recorder.Core.Replay;
using Recorder.Core.Sending;

namespace Recorder.Host.Api;

/// <summary>See docs/ux/replay.md.</summary>
internal static class ReplayEndpoints
{
    public static void MapReplayEndpoints(this WebApplication app)
    {
        // The current replay, or the last one since the start of the program.
        app.MapGet("/api/replay", (ReplayService replays) => replays.Status);
        app.MapPost("/api/replay/summary", async (ReplaySource source, ReplayService replays, CancellationToken ct) =>
            Answers.Of(await replays.PrepareAsync(source, ct)));
        app.MapPost("/api/replay/start", async (ReplayRequest request, ReplayService replays, CancellationToken ct) =>
            Answers.Of(await replays.StartAsync(request, ct)));
        app.MapPost("/api/replay/pause", (ReplayService replays) => replays.Pause());
        app.MapPost("/api/replay/continue", async (ReplayService replays, CancellationToken ct) => Answers.Of(await replays.ContinueAsync(ct)));
        app.MapPost("/api/replay/next", async (ReplayService replays, CancellationToken ct) => Answers.Of(await replays.StepAsync(ct)));
        app.MapPost("/api/replay/stop", async (ReplayService replays) => await replays.StopAsync());

        app.MapGet("/api/sent", (SendGuard guard) => guard.History);
    }
}
