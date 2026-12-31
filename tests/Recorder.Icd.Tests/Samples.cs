using System.Reflection;
using Recorder.Core.Icd;
using Recorder.Icd;

namespace Recorder.Icd.Tests;

internal static class Samples
{
    public static byte[] Package { get; } = File.ReadAllBytes(PathOf("Package"));

    public static byte[] Definitions { get; } = File.ReadAllBytes(PathOf("Definitions"));

    public static IcdCatalog FromPackage { get; } = new IcdLoader().Load(Package).Value!;

    private static string PathOf(string name) => typeof(Samples).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == name).Value!;
}
