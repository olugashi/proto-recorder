using Recorder.Host;
using Recorder.Host.Api;

var builder = WebApplication.CreateBuilder(args);
builder.AddRecorder();

var app = builder.Build();
app.UseLocalRequestGuard();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapIcdEndpoints();
app.Run();

/// <summary>Visible for the integration tests.</summary>
public partial class Program;
