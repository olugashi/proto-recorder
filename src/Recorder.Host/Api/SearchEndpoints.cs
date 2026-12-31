using Recorder.Core.Search;

namespace Recorder.Host.Api;

/// <summary>See docs/ux/investigate.md.</summary>
internal static class SearchEndpoints
{
    public static void MapSearchEndpoints(this WebApplication app)
    {
        app.MapGet("/api/recordings/{id}", (string id, SearchService searches) => Answers.Of(searches.Open(id)));
        app.MapGet("/api/recordings/{id}/messages/{number:long}", (string id, long number, SearchService searches) =>
            Answers.Of(searches.Message(id, number)));
        app.MapPost("/api/recordings/{id}/filter/check", (string id, CheckRequest request, SearchService searches) =>
            Answers.Of(searches.Check(id, request.Text)));
        app.MapPost("/api/recordings/{id}/searches", (string id, SearchRequest request, SearchService searches) =>
            Answers.Of(searches.Start(id, request.Conditions)));

        app.MapGet("/api/searches/{search}", (string search, SearchService searches) => Answers.Of(searches.Status(search)));
        app.MapDelete("/api/searches/{search}", async (string search, SearchService searches) =>
        {
            await searches.StopAsync(search);
            return Results.NoContent();
        });
        app.MapGet("/api/searches/{search}/rows", (string search, long from, int count, string[] column, SearchService searches) =>
            Answers.Of(searches.Rows(search, from, count, column)));
        app.MapGet("/api/searches/{search}/timeline", (string search, int buckets, SearchService searches) =>
            Answers.Of(searches.Timeline(search, buckets)));
        app.MapGet("/api/searches/{search}/position", (string search, DateTimeOffset time, SearchService searches) =>
            Answers.Of(searches.PositionOf(search, time)));

        app.MapGet("/api/filters", (FilterService filters) => filters.All);
        app.MapPut("/api/filters", (SavedFilter filter, FilterService filters) => Answers.Of(filters.Save(filter)));
        app.MapDelete("/api/filters", (string name, FilterService filters) => filters.Delete(name));
    }

    private sealed record CheckRequest(string Text);

    private sealed record SearchRequest(IReadOnlyList<string> Conditions);
}
