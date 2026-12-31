using Recorder.Core;
using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Host.Api;

internal static class IcdEndpoints
{
    public static void MapIcdEndpoints(this WebApplication app)
    {
        // The ICD, or 204 if none is loaded.
        app.MapGet("/api/icd", (CurrentIcd icd) => icd.Catalog is { } catalog ? Results.Ok(catalog) : Results.NoContent());

        // The body is the file. Name and version are needed only for a file that does not contain them.
        app.MapPut("/api/icd", async (HttpRequest request, string? name, string? version, CurrentIcd icd, CancellationToken ct) =>
        {
            using var file = new MemoryStream();
            await request.Body.CopyToAsync(file, ct);
            var identity = name is null && version is null ? null : new IcdIdentity(name ?? "", version ?? "");
            var result = icd.Replace(file.ToArray(), identity);
            return result.Issue is { } issue ? Refused(issue) : Results.Ok(result.Value);
        });
    }

    private static IResult Refused(Issue issue) =>
        Results.Json(issue, statusCode: issue.Code == "icd-in-use" ? StatusCodes.Status409Conflict : StatusCodes.Status422UnprocessableEntity);
}
