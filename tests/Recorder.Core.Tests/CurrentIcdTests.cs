using Recorder.Core.Icd;
using Recorder.Core.Ports;

namespace Recorder.Core.Tests;

/// <summary>REC-001: Load an ICD.</summary>
public class CurrentIcdTests
{
    private static readonly IcdCatalog First = TestIcd.Create();
    private static readonly IcdCatalog Second = First with { Name = "Second" };

    private readonly Store _store = new() { Stored = First };
    private readonly Loader _loader = new() { Result = Second };

    [Fact]
    public void The_stored_icd_is_used_after_a_start() => Assert.Same(First, new CurrentIcd(_loader, _store).Catalog);

    [Fact]
    public void A_replacement_is_stored()
    {
        var icd = new CurrentIcd(_loader, _store);
        Assert.Null(icd.Replace(default, null).Issue);
        Assert.Same(Second, icd.Catalog);
        Assert.Same(Second, _store.Stored);
    }

    [Fact]
    public void The_current_icd_stays_if_the_file_is_refused()
    {
        _loader.Result = new Issue("icd-file-invalid");
        var icd = new CurrentIcd(_loader, _store);
        Assert.Equal("icd-file-invalid", icd.Replace(default, null).Issue!.Code);
        Assert.Same(First, icd.Catalog);
        Assert.Same(First, _store.Stored);
    }

    [Fact]
    public void The_current_icd_stays_if_the_new_one_cannot_be_stored()
    {
        _store.Failure = new IOException("disk full");
        var icd = new CurrentIcd(_loader, _store);
        var issue = icd.Replace(default, null).Issue!;
        Assert.Equal(("icd-not-stored", "disk full"), (issue.Code, issue.Parameters["reason"]));
        Assert.Same(First, icd.Catalog);
    }

    [Fact]
    public void The_icd_cannot_be_replaced_while_it_is_held()
    {
        var icd = new CurrentIcd(_loader, _store);
        var one = icd.Hold();
        using (icd.Hold())
        {
        }

        Assert.Equal("icd-in-use", icd.Replace(default, null).Issue!.Code);
        one.Dispose();
        one.Dispose();
        Assert.Null(icd.Replace(default, null).Issue);
    }

    private sealed class Store : ICatalogStore
    {
        public IcdCatalog? Stored { get; set; }

        public IcdCatalog? Read() => Stored;

        public Exception? Failure { get; set; }

        public void Write(IcdCatalog icd) => Stored = Failure is null ? icd : throw Failure;
    }

    private sealed class Loader : IIcdLoader
    {
        public required Outcome<IcdCatalog> Result { get; set; }

        public Outcome<IcdCatalog> Load(ReadOnlyMemory<byte> file, IcdIdentity? identity = null) => Result;
    }
}
