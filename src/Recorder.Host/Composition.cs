using System.Text.Json.Serialization;
using Recorder.Core.Icd;
using Recorder.Core.Ports;
using Recorder.Host.Files;
using Recorder.Icd;

namespace Recorder.Host;

/// <summary>Connects the ports to their implementations. No other file of the host uses an adapter.</summary>
internal static class Composition
{
    /// <summary>A NuGet package of an ICD is usually smaller than 1 MB.</summary>
    public const long MaxUploadBytes = 64 * 1024 * 1024;

    public static void AddRecorder(this WebApplicationBuilder builder)
    {
        if (string.IsNullOrEmpty(builder.Configuration["urls"]) && string.IsNullOrEmpty(builder.Configuration["http_ports"]))
        {
            // Only this computer can connect, unless the user chooses another address.
            builder.WebHost.UseUrls("http://127.0.0.1:5010");
        }

        builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = MaxUploadBytes);
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        var data = builder.Configuration["DataFolder"]
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "proto-recorder");
        builder.Services.AddSingleton<ICatalogStore>(s => new CatalogFile(data, s.GetRequiredService<ILogger<CatalogFile>>()));
        builder.Services.AddSingleton<IIcdLoader, IcdLoader>();
        builder.Services.AddSingleton<CurrentIcd>();
    }
}
