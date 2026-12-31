using System.IO.Compression;
using System.Reflection;
using System.Runtime.Loader;
using System.Xml;
using System.Xml.Linq;
using Google.Protobuf;
using Google.Protobuf.Reflection;
using Recorder.Core;

namespace Recorder.Icd;

/// <summary>
/// A NuGet package with the C# classes that protoc generated. The classes contain the complete definitions, and are
/// loaded only to read them. Reading runs code from the package, so the user must trust it. After
/// <see cref="Dispose"/> nothing of it is used.
/// </summary>
internal sealed class IcdPackage : IDisposable
{
    /// <summary>Protects against a small file that unpacks to a very large one.</summary>
    private const long MaxUnpackedBytes = 256 * 1024 * 1024;

    private static readonly string[] Frameworks =
        ["net10.0", "net9.0", "net8.0", "net7.0", "net6.0", "net5.0", "netstandard2.1", "netstandard2.0"];

    private readonly LoadContext _context;

    private IcdPackage(string name, string version, LoadContext context, IReadOnlyList<FileDescriptor> files, IComments comments) =>
        (Name, Version, _context, Files, Comments) = (name, version, context, files, comments);

    public string Name { get; }

    public string Version { get; }

    public IReadOnlyList<FileDescriptor> Files { get; }

    public IComments Comments { get; }

    public static IcdPackage Open(ReadOnlyMemory<byte> file)
    {
        LoadContext? context = null;
        try
        {
            using var archive = new ZipArchive(new MemoryStream(file.ToArray()), ZipArchiveMode.Read);
            var unpacked = 0L;
            var (name, version) = Identity(archive, ref unpacked);
            var library = Library(archive);

            var assemblies = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            var comments = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in library)
            {
                if (HasExtension(entry, ".dll"))
                {
                    assemblies[Path.GetFileNameWithoutExtension(entry.Name)] = Unpack(entry, ref unpacked);
                }
                else if (HasExtension(entry, ".xml"))
                {
                    foreach (var member in Xml(Unpack(entry, ref unpacked)).Descendants("member"))
                    {
                        comments[(string?)member.Attribute("name") ?? ""] = member.Element("summary")?.Value ?? "";
                    }
                }
            }

            context = new LoadContext(assemblies);
            var files = context.Load().SelectMany(Definitions).DistinctBy(f => f.Name).ToList();
            return new IcdPackage(name, version, context, files, new DocumentationComments(comments));
        }
        catch (Exception ex) when (ex is not (IcdFileException or OutOfMemoryException))
        {
            context?.Unload();

            // The assemblies come from outside, so loading them can fail in many ways.
            var reason = ex;
            while (reason is TargetInvocationException or TypeInitializationException or FileLoadException or ReflectionTypeLoadException
                   && (reason.InnerException ?? (reason as ReflectionTypeLoadException)?.LoaderExceptions.FirstOrDefault()) is { } inner)
            {
                reason = inner;
            }

            throw reason as IcdFileException ?? new IcdFileException(new Issue("icd-package-invalid", ("reason", reason.Message)));
        }
        catch (IcdFileException)
        {
            context?.Unload();
            throw;
        }
    }

    public void Dispose() => _context.Unload();

    private static (string Name, string Version) Identity(ZipArchive archive, ref long unpacked)
    {
        var entry = archive.Entries.FirstOrDefault(e => !e.FullName.Contains('/') && HasExtension(e, ".nuspec"))
            ?? throw new IcdFileException(new Issue("icd-package-invalid", ("reason", "It contains no .nuspec file.")));
        var metadata = Xml(Unpack(entry, ref unpacked)).Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "metadata");
        string Value(string name) => metadata?.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim() ?? "";
        return Value("id") != "" && Value("version") != ""
            ? (Value("id"), Value("version"))
            : throw new IcdFileException(new Issue("icd-package-invalid", ("reason", "It has no name or no version.")));
    }

    /// <summary>Returns the files for the newest framework. The layout is lib/framework/file.</summary>
    private static List<ZipArchiveEntry> Library(ZipArchive archive)
    {
        var byFramework = archive.Entries
            .Select(e => (Entry: e, Parts: e.FullName.Replace('\\', '/').Split('/')))
            .Where(e => e.Parts.Length == 3 && e.Parts[0].Equals("lib", StringComparison.OrdinalIgnoreCase) && e.Parts[2] != "")
            .ToLookup(e => e.Parts[1], e => e.Entry, StringComparer.OrdinalIgnoreCase);
        var framework = Frameworks.FirstOrDefault(f => byFramework[f].Any(e => HasExtension(e, ".dll")))
            ?? throw new IcdFileException(new Issue("icd-package-invalid",
                ("reason", $"It contains no library for one of these frameworks: {string.Join(", ", Frameworks)}.")));
        return [.. byFramework[framework]];
    }

    private static bool HasExtension(ZipArchiveEntry entry, string extension) =>
        entry.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

    private static byte[] Unpack(ZipArchiveEntry entry, ref long unpacked)
    {
        using var source = entry.Open();
        using var target = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            unpacked += read;
            if (unpacked > MaxUnpackedBytes)
            {
                throw new IcdFileException(new Issue("icd-package-invalid", ("reason", "Its content is too large.")));
            }

            target.Write(buffer, 0, read);
        }

        return target.ToArray();
    }

    private static XDocument Xml(byte[] content)
    {
        using var reader = XmlReader.Create(new MemoryStream(content),
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XDocument.Load(reader);
    }

    /// <summary>protoc creates one static class with the property Descriptor for each .proto file.</summary>
    private static IEnumerable<FileDescriptor> Definitions(Assembly assembly) => assembly.GetTypes()
        .Where(t => t is { IsAbstract: true, IsSealed: true })
        .Select(t => t.GetProperty("Descriptor", BindingFlags.Public | BindingFlags.Static))
        .Where(p => p?.PropertyType == typeof(FileDescriptor))
        .Select(p => (FileDescriptor)p!.GetValue(null)!);

    private sealed class LoadContext(Dictionary<string, byte[]> assemblies) : AssemblyLoadContext("ICD", isCollectible: true)
    {
        private static readonly AssemblyName Protobuf = typeof(IMessage).Assembly.GetName();

        public IEnumerable<Assembly> Load() => assemblies.Keys
            .Where(name => !name.Equals(Protobuf.Name, StringComparison.OrdinalIgnoreCase))
            .Select(name => LoadFromAssemblyName(new AssemblyName(name)))
            .ToList();

        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name == Protobuf.Name)
            {
                // The definitions must have the types of this program, so the copy in the package is not used.
                return name.Version > Protobuf.Version
                    ? throw new IcdFileException(new Issue("icd-protobuf-too-new",
                        ("needed", $"{name.Version}"), ("available", $"{Protobuf.Version}")))
                    : typeof(IMessage).Assembly;
            }

            return assemblies.TryGetValue(name.Name ?? "", out var content) ? LoadFromStream(new MemoryStream(content)) : null;
        }
    }
}
