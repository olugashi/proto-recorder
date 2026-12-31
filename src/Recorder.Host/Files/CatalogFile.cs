using System.Text.Json;
using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Host.Files;

/// <summary>Stores the ICD as a JSON file in the data folder.</summary>
internal sealed class CatalogFile(string folder, ILogger<CatalogFile> logger) : ICatalogStore
{
    /// <summary>A file without all its values is damaged.</summary>
    private static readonly JsonSerializerOptions Options =
        new() { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    private readonly string _path = Path.Combine(folder, "icd.json");

    public IcdCatalog? Read()
    {
        try
        {
            return File.Exists(_path) ? JsonSerializer.Deserialize<IcdCatalog>(File.ReadAllBytes(_path), Options) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // The program must start, so that the user can load an ICD again.
            logger.LogWarning("The stored ICD {Path} cannot be read: {Message}", _path, ex.Message);
            return null;
        }
    }

    public void Write(IcdCatalog icd)
    {
        Directory.CreateDirectory(folder);
        var temporary = _path + ".new";
        File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(icd, Options));
        File.Move(temporary, _path, overwrite: true);
    }
}
