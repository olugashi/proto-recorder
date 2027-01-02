using Recorder.Host.Api;
using Recorder.Host;

var builder = WebApplication.CreateBuilder(Desktop.Options(args));
builder.AddRecorder();

var app = builder.Build();
app.UseLocalRequestGuard();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapIcdEndpoints();
app.MapConnectionEndpoints();
app.MapRecordingEndpoints();
app.MapSearchEndpoints();
app.MapReplayEndpoints();
return Desktop.IsDesktop ? Desktop.Run(app) : Run(app);

static int Run(WebApplication app)
{
    app.Run();
    return 0;
}

/// <summary>Visible for the integration tests.</summary>
public partial class Program;
