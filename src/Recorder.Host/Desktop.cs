using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Recorder.Host;

/// <summary>
/// The differences of the program that a user installs on a computer: it finds its files from any folder, and opens the
/// browser. build/package.mjs turns this on.
/// </summary>
internal static class Desktop
{
    public static bool IsDesktop { get; } = AppContext.TryGetSwitch("ProtoRecorder.Desktop", out var on) && on;

    public static WebApplicationOptions Options(string[] args) =>
        // A shortcut can start the program in any folder.
        IsDesktop ? new() { Args = args, ContentRootPath = AppContext.BaseDirectory } : new() { Args = args };

    public static int Run(WebApplication app)
    {
        var openBrowser = app.Configuration.GetValue("Browser", true);
        // A second start opens the program that already runs.
        var running = (app.Configuration["urls"] ?? Composition.DefaultUrl).Split(';')[0];
        if (IsRecorder(running))
        {
            Console.WriteLine($"proto-recorder is already running at {running}");
            Open(running, openBrowser);
            return 0;
        }

        try
        {
            app.Start();
        }
        catch (IOException e)
        {
            // Another program uses the port.
            Console.Error.WriteLine(e.Message);
            Console.Error.WriteLine("Start the program with another port: --urls http://127.0.0.1:5011");
            if (OperatingSystem.IsWindows() && !Console.IsInputRedirected)
            {
                Console.Error.WriteLine("Press Enter to close this window.");
                Console.ReadLine();
            }

            return 1;
        }

        using var closed = EndWithTheWindow(app);
        var url = app.Urls.First();
        Console.WriteLine($"proto-recorder is running at {url}");
        Console.WriteLine("Close this window to stop it.");
        Open(url, openBrowser);
        app.WaitForShutdown();
        return 0;
    }

    /// <summary>Windows ends the program a few seconds after the user closes its window. A recording ends properly in this time.</summary>
    private static PosixSignalRegistration? EndWithTheWindow(WebApplication app) => !OperatingSystem.IsWindows() ? null
        : PosixSignalRegistration.Create(PosixSignal.SIGHUP, _ =>
        {
            app.Lifetime.StopApplication();
            app.Lifetime.ApplicationStopped.WaitHandle.WaitOne(TimeSpan.FromSeconds(4));
        });

    private static bool IsRecorder(string url)
    {
        try
        {
            // The program runs on this computer, so no proxy is needed.
            using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5) };
            return client.GetStringAsync($"{url}/").GetAwaiter().GetResult().Contains("<title>Proto Recorder</title>", StringComparison.Ordinal);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or UriFormatException or InvalidOperationException)
        {
            return false;
        }
    }

    private static void Open(string url, bool openBrowser)
    {
        if (!openBrowser)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is Win32Exception or PlatformNotSupportedException)
        {
            // The address is on the screen, so the user can open it.
        }
    }
}
