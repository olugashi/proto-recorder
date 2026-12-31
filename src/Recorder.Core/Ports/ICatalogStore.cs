using Recorder.Core.Icd;

namespace Recorder.Core.Ports;

/// <summary>Keeps the ICD for the next start of the program.</summary>
public interface ICatalogStore
{
    /// <summary>Returns null if no ICD is stored, or if it cannot be read.</summary>
    IcdCatalog? Read();

    /// <summary>Replaces the stored ICD. If it fails with an IOException or an UnauthorizedAccessException, the previous one stays.</summary>
    void Write(IcdCatalog icd);
}
