using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Recorder.Integration.Tests;

/// <summary>The real program in its own process, with an empty data folder.</summary>
public sealed class RunningHost : IAsyncDisposable
{
    private Process _process = null!;

    public string Folder { get; } = Directory.CreateTempSubdirectory("recorder-").FullName;

    public HttpClient Client { get; private set; } = null!;

    public static async Task<RunningHost> Start()
    {
        var host = new RunningHost();
        await host.Launch();
        return host;
    }

    public async Task Restart()
    {
        await Stop();
        await Launch();
    }

    public async ValueTask DisposeAsync()
    {
        await Stop();
        Directory.Delete(Folder, recursive: true);
    }

    private async Task Launch()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var address = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
        listener.Stop();

        _process = Process.Start(new ProcessStartInfo("dotnet",
            [Path.Combine(AppContext.BaseDirectory, "Recorder.Host.dll"), "--urls", address, "--DataFolder", Folder]))!;
        Client = new HttpClient { BaseAddress = new Uri(address) };
        for (var i = 0; ; i++)
        {
            try
            {
                await Client.GetAsync("/api/icd");
                return;
            }
            catch (HttpRequestException) when (i < 100 && !_process.HasExited)
            {
                await Task.Delay(100);
            }
        }
    }

    private async Task Stop()
    {
        Client.Dispose();
        _process.Kill();
        await _process.WaitForExitAsync();
        _process.Dispose();
    }
}
