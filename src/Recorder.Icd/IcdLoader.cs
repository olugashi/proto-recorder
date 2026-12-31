using System.IO.Compression;
using Google.Protobuf.Reflection;
using Google.Protobuf;
using Recorder.Core.Icd;
using Recorder.Core.Ports;
using Recorder.Core;

namespace Recorder.Icd;

/// <summary>
/// Loads the two files that proto-icd creates: the NuGet package of a C# export, and <c>baseline.binpb</c>, the
/// definitions of the published version. The content decides which one it is, not the file name.
/// </summary>
public sealed class IcdLoader : IIcdLoader
{
    public Outcome<IcdCatalog> Load(ReadOnlyMemory<byte> file, IcdIdentity? identity = null) =>
        file.Span.StartsWith("PK"u8) ? LoadPackage(file) : LoadDefinitions(file, identity);

    private static Outcome<IcdCatalog> LoadPackage(ReadOnlyMemory<byte> file)
    {
        try
        {
            using var package = IcdPackage.Open(file);
            return CatalogBuilder.Build(package.Name, package.Version, package.Files, package.Comments);
        }
        catch (IcdFileException ex)
        {
            return ex.Issue;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new Issue("icd-package-invalid", ("reason", ex.Message));
        }
    }

    private static Outcome<IcdCatalog> LoadDefinitions(ReadOnlyMemory<byte> file, IcdIdentity? identity)
    {
        try
        {
            var set = FileDescriptorSet.Parser.ParseFrom(file.Span);
            var files = FileDescriptor.BuildFromByteStrings(InOrder(set.File).Select(f => f.ToByteString()));
            if (files.Count == 0)
            {
                return new Issue("icd-file-invalid");
            }

            // The file is checked first, so that nobody types a name for a file that is not an ICD.
            var result = CatalogBuilder.Build(identity?.Name.Trim() ?? "", identity?.Version.Trim() ?? "", files, new SourceComments());
            return result.Value is { Name: "" } or { Version: "" } ? new Issue("icd-identity-required") : result;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Any part of a damaged file can be wrong, and Google.Protobuf then fails in many ways.
            return new Issue("icd-file-invalid");
        }
    }

    /// <summary>Puts each file after the files that it uses, as Google.Protobuf needs it.</summary>
    private static List<FileDescriptorProto> InOrder(IEnumerable<FileDescriptorProto> files)
    {
        var waiting = files.DistinctBy(f => f.Name).ToList();
        var done = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<FileDescriptorProto>();
        while (waiting.Count > 0)
        {
            var ready = waiting.Where(f => f.Dependency.All(done.Contains)).ToList();
            if (ready.Count == 0)
            {
                throw new ArgumentException("A file is missing, or files use each other in a circle.");
            }

            result.AddRange(ready);
            done.UnionWith(ready.Select(f => f.Name));
            waiting.RemoveAll(ready.Contains);
        }

        return result;
    }
}

/// <summary>The file cannot be used, for a reason that the user can understand.</summary>
internal sealed class IcdFileException(Issue issue) : Exception(issue.Code)
{
    public Issue Issue { get; } = issue;
}
