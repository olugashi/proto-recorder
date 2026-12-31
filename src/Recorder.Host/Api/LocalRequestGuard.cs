namespace Recorder.Host.Api;

/// <summary>
/// Rejects requests that another web site in the browser of the user could send to this program: requests from another
/// origin, and requests with a foreign host name (DNS rebinding).
/// </summary>
internal static class LocalRequestGuard
{
    public static void UseLocalRequestGuard(this WebApplication app)
    {
        var hosts = (app.Configuration["Hosts"]?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [])
            .Concat(["127.0.0.1", "localhost", "[::1]"]).ToHashSet(StringComparer.OrdinalIgnoreCase);

        app.Use(async (context, next) =>
        {
            var request = context.Request;
            var origin = request.Headers.Origin.ToString();
            var foreign = (origin != "" && origin != $"{request.Scheme}://{request.Host}")
                || request.Headers["Sec-Fetch-Site"].ToString() is "cross-site" or "same-site";

            // A link from another site may open the start page, but nothing else.
            var opensPage = HttpMethods.IsGet(request.Method) && request.Headers["Sec-Fetch-Mode"] == "navigate"
                && !request.Path.StartsWithSegments("/api");
            if (!hosts.Contains(request.Host.Host) || (foreign && !opensPage))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            context.Response.Headers.ContentSecurityPolicy =
                "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; frame-ancestors 'none'";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            await next();
        });
    }
}
