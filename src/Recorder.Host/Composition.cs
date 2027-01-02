using System.Text.Json.Serialization;
using MessageTransport;
using MessageTransport.RabbitMq;
using Recorder.Core.Connections;
using Recorder.Core.Icd;
using Recorder.Core.Ports;
using Recorder.Core.Recording;
using Recorder.Core.Replay;
using Recorder.Core.Search;
using Recorder.Core.Sending;
using Recorder.Host.Files;
using Recorder.Icd;
using Recorder.Storage.Sqlite;

namespace Recorder.Host;

/// <summary>Connects the ports to their implementations. No other file of the host uses an adapter.</summary>
internal static class Composition
{
    public const string DefaultUrl = "http://127.0.0.1:5010";

    /// <summary>A NuGet package of an ICD is usually smaller than 1 MB.</summary>
    public const long MaxUploadBytes = 64 * 1024 * 1024;

    public static void AddRecorder(this WebApplicationBuilder builder)
    {
        if (string.IsNullOrEmpty(builder.Configuration["urls"]) && string.IsNullOrEmpty(builder.Configuration["http_ports"]))
        {
            // Only this computer can connect, unless the user chooses another address.
            builder.WebHost.UseUrls(DefaultUrl);
        }

        builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = MaxUploadBytes);
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());

            // A request without a required value is refused, instead of failing later.
            o.SerializerOptions.RespectNullableAnnotations = true;
            o.SerializerOptions.RespectRequiredConstructorParameters = true;

            // The content of a message can be 100 levels deep, and each level has up to three in JSON.
            o.SerializerOptions.MaxDepth = 400;
        });

        var data = builder.Configuration["DataFolder"]
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "proto-recorder");
        builder.Services.AddSingleton<ICatalogStore>(s => new CatalogFile(data, s.GetRequiredService<ILogger<CatalogFile>>()));
        builder.Services.AddSingleton<IIcdLoader, IcdLoader>();
        builder.Services.AddSingleton<IMessageCodec, MessageCodec>();
        builder.Services.AddSingleton<ISettingsStore>(s => new SettingsFiles(data, s.GetRequiredService<ILogger<SettingsFiles>>()));
        builder.Services.AddSingleton<IRecordingStore>(new RecordingStore(Path.Combine(data, "recordings"), TimeProvider.System));
        builder.Services.AddSingleton<ISendHistory>(new SendHistoryFile(data));
        builder.Services.AddSingleton<CurrentIcd>();
        builder.Services.AddSingleton<ConnectionService>();
        builder.Services.AddSingleton<PlanService>();
        builder.Services.AddSingleton<RecordingService>();
        builder.Services.AddSingleton<SearchService>();
        builder.Services.AddSingleton<FilterService>();
        builder.Services.AddSingleton<SendGuard>();
        builder.Services.AddSingleton<ReplayService>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(RecordingLimits.Default);

        // One line for each kind of transport.
        builder.Services.AddSingleton<ITransport, RabbitMqTransport>();
    }
}
