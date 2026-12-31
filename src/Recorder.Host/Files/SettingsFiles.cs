using System.Text.Json;
using Recorder.Core.Connections;
using Recorder.Core.Ports;
using Recorder.Core.Recording;
using Recorder.Core.Search;

namespace Recorder.Host.Files;

/// <summary>
/// Stores the settings as JSON files in the data folder. The passwords are in a file of their own, which only the user of
/// this computer can read. They are not encrypted: a key would have to be stored next to them.
/// </summary>
internal sealed class SettingsFiles : ISettingsStore
{
    private static readonly JsonSerializerOptions Options =
        new() { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, WriteIndented = true };

    private readonly string _folder;
    private readonly ILogger<SettingsFiles> _logger;
    private volatile IReadOnlyList<Connection> _connections;
    private volatile IReadOnlyList<SavedPlan> _plans;
    private volatile IReadOnlyList<SavedFilter> _filters;
    private volatile IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> _secrets;

    public SettingsFiles(string folder, ILogger<SettingsFiles> logger)
    {
        (_folder, _logger) = (folder, logger);
        _connections = Read<List<Connection>>("connections.json") ?? [];
        _plans = Read<List<SavedPlan>>("plans.json") ?? [];
        _filters = Read<List<SavedFilter>>("filters.json") ?? [];
        _secrets = Read<Dictionary<string, IReadOnlyDictionary<string, string>>>("passwords.json") ?? [];
    }

    public IReadOnlyList<Connection> Connections => _connections;

    public IReadOnlyList<SavedPlan> Plans => _plans;

    public IReadOnlyList<SavedFilter> Filters => _filters;

    public IReadOnlyDictionary<string, string> SecretsOf(string connectionId) =>
        _secrets.GetValueOrDefault(connectionId) ?? new Dictionary<string, string>();

    public void WriteConnections(
        IReadOnlyList<Connection> connections, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> secrets)
    {
        // The passwords first: a password without a connection is harmless.
        Write("passwords.json", secrets, secret: true);
        _secrets = secrets;
        Write("connections.json", connections);
        _connections = connections;
    }

    public void WritePlans(IReadOnlyList<SavedPlan> plans)
    {
        Write("plans.json", plans);
        _plans = plans;
    }

    public void WriteFilters(IReadOnlyList<SavedFilter> filters)
    {
        Write("filters.json", filters);
        _filters = filters;
    }

    private T? Read<T>(string name)
        where T : class
    {
        var path = Path.Combine(_folder, name);
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), Options) : null;
        }
        catch (JsonException)
        {
            // The next change writes a new file, so the damaged one is kept for the user.
            File.Move(path, path + ".damaged", overwrite: true);
            _logger.LogWarning("The settings {Path} are damaged. They were renamed, and the program starts without them.", path);
            return null;
        }
    }

    private void Write<T>(string name, T value, bool secret = false)
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, name);
        var temporary = path + ".new";
        File.Delete(temporary);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (secret && !OperatingSystem.IsWindows())
        {
            // On Windows, the data folder is in the profile of the user, which others cannot read.
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (var file = new FileStream(temporary, options))
        {
            JsonSerializer.Serialize(file, value, Options);
            file.Flush(flushToDisk: true);
        }

        File.Move(temporary, path, overwrite: true);
    }
}
