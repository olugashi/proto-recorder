using Microsoft.AspNetCore.Http.Features;
using Recorder.Core;
using Recorder.Core.Filters;
using Recorder.Core.Icd;
using Recorder.Core.Ports;
using Recorder.Core.Recording;
using Recorder.Core.Replay;
using Recorder.Core.Search;

namespace Recorder.Host.Api;

internal static class RecordingEndpoints
{
    public static void MapRecordingEndpoints(this WebApplication app)
    {
        // The current recording, or the last one since the start of the program.
        app.MapGet("/api/recorder", (RecordingService recorder) => recorder.Status);
        app.MapPost("/api/recorder/start", async (StartRequest request, RecordingService recorder, CancellationToken ct) =>
            Answers.Of(await recorder.StartAsync(request.Name, request.ConnectionId, request.Plan, ct)));
        app.MapPost("/api/recorder/stop", async (RecordingService recorder) => await recorder.StopAsync());

        app.MapGet("/api/plans", (PlanService plans) => plans.All);
        app.MapPut("/api/plans", (SavedPlan plan, PlanService plans) => Answers.Of(plans.Save(plan)));
        app.MapDelete("/api/plans", (string name, PlanService plans) => plans.Delete(name));

        // Checks a filter while the user types.
        app.MapPost("/api/filters/check", (FilterRequest request, CurrentIcd icd) =>
            icd.Catalog is not { } catalog ? Answers.Of(new Issue("icd-missing"))
            : !catalog.Types.ContainsKey(request.TypeName) ? Answers.Of(new Issue("plan-message-missing", ("message", request.TypeName)))
            : Answers.Of(MessageFilter.Create(request.Text, catalog, [request.TypeName]).Issue));

        app.MapGet("/api/recordings", (IRecordingStore store) => store.List());

        // These need the file for themselves. The UI starts a search again if it needs one.
        app.MapPatch("/api/recordings/{id}", async (string id, DescriptionRequest request, IRecordingStore store, SearchService searches, ReplayService replays) =>
        {
            if (replays.IsReading(id))
            {
                return Answers.Of(new Issue("recording-in-use"));
            }

            await searches.StopAllAsync(id);
            return Answers.Of(store.Update(id, request.Name, request.Description));
        });
        app.MapDelete("/api/recordings/{id}", async (string id, IRecordingStore store, SearchService searches, ReplayService replays) =>
        {
            if (replays.IsReading(id))
            {
                return Answers.Of(new Issue("recording-in-use"));
            }

            await searches.StopAllAsync(id);
            return Answers.Of(store.Delete(id));
        });
        app.MapGet("/api/recordings/{id}/file", async (string id, IRecordingStore store, SearchService searches) =>
        {
            await searches.StopAllAsync(id);
            var file = store.Export(id);
            return file.Issue is { } issue ? Answers.Of(issue) : Results.Stream(file.Value!, "application/octet-stream", id + ".recording");
        });
        app.MapPost("/api/recordings", async (HttpContext context, IRecordingStore store, CancellationToken ct) =>
        {
            // A recording can have any size.
            context.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize = null;
            return Answers.Of(await store.ImportAsync(context.Request.Body, ct));
        });
    }

    private sealed record StartRequest(string Name, string ConnectionId, RecordingPlan Plan);

    private sealed record FilterRequest(string TypeName, string Text);

    private sealed record DescriptionRequest(string Name, string Description);
}
