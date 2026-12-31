using Recorder.Core.Icd;

namespace Recorder.Core.Ports;

/// <summary>Reads a file that proto-icd created. A new kind of file is an addition to the implementation.</summary>
public interface IIcdLoader
{
    /// <summary>
    /// Returns the ICD, or an issue if the file is not a valid ICD. It never throws because of the content of the file.
    /// </summary>
    /// <param name="identity">Used only if the file does not contain its name and version.</param>
    Outcome<IcdCatalog> Load(ReadOnlyMemory<byte> file, IcdIdentity? identity = null);
}

public sealed record IcdIdentity(string Name, string Version);
