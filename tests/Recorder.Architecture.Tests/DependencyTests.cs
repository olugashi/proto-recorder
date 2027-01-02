using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Recorder.Architecture.Tests;

/// <summary>Checks the table in docs/architecture.md, and REC-050: Core and the UI do not know any transport.</summary>
public class DependencyTests
{
    private const string Core = "Recorder.Core";
    private const string Transport = "MessageTransport.Abstractions";

    /// <summary>The only packages and projects that each project may use. A new project must be added here on purpose.</summary>
    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        [Transport] = [],
        ["MessageTransport.RabbitMq"] = [Transport, "RabbitMQ.Client"],
        [Core] = [Transport],
        ["Recorder.Icd"] = [Core, "Google.Protobuf"],
        ["Recorder.Storage.Sqlite"] = [Core, "Microsoft.Data.Sqlite"],
        ["Recorder.Host"] = [Core, "Recorder.Icd", "MessageTransport.RabbitMq", "Recorder.Storage.Sqlite"],
    };

    private static readonly string Source = Path.Combine(
        typeof(DependencyTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "Root").Value!, "src");

    [Fact]
    public void Each_project_uses_only_what_the_architecture_allows()
    {
        var projects = Directory.GetFiles(Source, "*.csproj", SearchOption.AllDirectories);
        Assert.NotEmpty(projects);
        foreach (var project in projects)
        {
            var name = Path.GetFileNameWithoutExtension(project);
            Assert.True(Allowed.ContainsKey(name), $"{name} is not in the architecture.");
            var used = XDocument.Load(project).Descendants()
                .Where(e => e.Name.LocalName is "PackageReference" or "ProjectReference" or "Reference")
                .Select(e => (e.Name.LocalName, Include: (string)e.Attribute("Include")!))
                .Select(e => e.LocalName == "ProjectReference" ? Path.GetFileNameWithoutExtension(e.Include.Replace('\\', '/')) : e.Include);
            Assert.Empty(used.Except(Allowed[name]).Select(u => $"{name} must not use {u}."));
        }
    }

    [Theory]
    [InlineData(Core, "*.cs")]
    [InlineData(Transport, "*.cs")]
    [InlineData("recorder-ui/src", "*.ts*")]
    public void Core_and_the_ui_contain_no_name_of_a_transport(string folder, string files)
    {
        var path = Path.Combine(Source, folder);
        Assert.True(Directory.Exists(path));
        var found = Files(path, files)
            .Where(f => Regex.IsMatch(File.ReadAllText(f), "rabbit|amqp|exchange|routing.?key|kafka|mqtt", RegexOptions.IgnoreCase));
        Assert.Empty(found.Select(f => Path.GetRelativePath(Source, f)));
    }

    /// <summary>Every other class of the host uses the ports.</summary>
    [Fact]
    public void Only_the_composition_uses_adapters()
    {
        var path = Path.Combine(Source, "Recorder.Host");
        Assert.True(Directory.Exists(path));
        var found = Files(path, "*.cs").Where(f => Path.GetFileName(f) != "Composition.cs")
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"Recorder\.(Icd|Storage)\b|MessageTransport\.\w"));
        Assert.Empty(found.Select(f => Path.GetRelativePath(Source, f)));
    }

    /// <summary>REC-032: the guard checks every message that leaves the program.</summary>
    [Fact]
    public void Only_the_guard_can_send()
    {
        var found = new[] { Core, "Recorder.Host" }.SelectMany(p => Files(Path.Combine(Source, p), "*.cs"))
            .Where(f => File.ReadAllText(f).Contains("OpenSenderAsync")).Select(Path.GetFileName);
        Assert.Equal(["SendSession.cs"], found);
    }

    private static IEnumerable<string> Files(string path, string pattern) =>
        Directory.EnumerateFiles(path, pattern, SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(path, f).Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj" or "node_modules"));
}
