using Recorder.Host.Api;
using Recorder.Host;

var builder = WebApplication.CreateBuilder(args);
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
app.Run();

/// <summary>Visible for the integration tests.</summary>
public partial class Program;
