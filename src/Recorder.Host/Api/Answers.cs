using Recorder.Core;

namespace Recorder.Host.Api;

/// <summary>Turns the result of an operation into a response. The UI writes the text for the code of an issue.</summary>
internal static class Answers
{
    public static IResult Of<T>(Outcome<T> outcome)
        where T : class => outcome.Issue is { } issue ? Of(issue) : Results.Ok(outcome.Value);

    public static IResult Of(Issue? issue) => issue switch
    {
        null => Results.NoContent(),
        { Code: "connection-missing" or "recording-missing" or "search-missing" or "message-missing" } => Results.Json(issue, statusCode: StatusCodes.Status404NotFound),
        { Code: "icd-in-use" or "recording-running" or "recording-in-use" or "replay-running" or "replay-not-running" } => Results.Json(issue, statusCode: StatusCodes.Status409Conflict),
        _ => Results.Json(issue, statusCode: StatusCodes.Status422UnprocessableEntity),
    };
}
