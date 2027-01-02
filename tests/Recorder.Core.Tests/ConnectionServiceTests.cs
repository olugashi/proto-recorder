using MessageTransport.Tests;
using Recorder.Core.Connections;

namespace Recorder.Core.Tests;

/// <summary>REC-010.</summary>
public class ConnectionServiceTests
{
    private readonly MemorySettings _store = new();
    private readonly ConnectionService _service;

    public ConnectionServiceTests() => _service = new ConnectionService([new InMemoryTransport()], _store);

    [Fact]
    public void A_password_is_kept_replaced_and_removed()
    {
        var id = Save(null, "A", new() { ["password"] = "1" }).Value!.Id;
        Assert.Equal("1", _store.SecretsOf(id)["password"]);

        Save(id, "B", []);
        Assert.Equal("1", _store.SecretsOf(id)["password"]);

        Save(id, "B", new() { ["password"] = "2" });
        Assert.Equal("2", _store.SecretsOf(id)["password"]);

        Save(id, "B", new() { ["password"] = null });
        Assert.Empty(_service.SecretNamesOf(id));
        Assert.Equal("B", Assert.Single(_service.All).Name);
    }

    /// <summary>A mistake of a client must not write a password into the file of the connections.</summary>
    [Fact]
    public void A_password_among_the_settings_is_not_stored_there()
    {
        var input = new ConnectionInput("A", "memory", false, new Dictionary<string, string> { ["password"] = "1", ["other"] = "2" });
        Assert.Empty(_service.Save(null, input, new Dictionary<string, string?>()).Value!.Settings);
    }

    [Fact]
    public void Wrong_input_is_refused()
    {
        var id = Save(null, "A", []).Value!.Id;
        Assert.Equal("connection-name-used", Save(null, " a ", []).Issue!.Code);
        Assert.Equal("connection-name-required", Save(null, " ", []).Issue!.Code);
        Assert.Equal("connection-missing", Save("x", "C", []).Issue!.Code);
        Assert.Equal("transport-missing", _service.Save(null, new("C", "x", false, new Dictionary<string, string>()), new Dictionary<string, string?>()).Issue!.Code);
        Assert.Null(_service.Delete(id));
        Assert.Equal("connection-missing", _service.Delete(id)!.Code);
    }

    /// <summary>REC-015.</summary>
    [Fact]
    public void Addresses_are_kept_until_another_file_is_loaded()
    {
        var id = Save(null, "A", new() { ["password"] = "1" }).Value!.Id;
        Assert.Null(_service.LoadAddresses(id, """{"oven.v1.Reading":"first"}"""u8.ToArray()).Issue);
        Save(id, "B", []);
        Assert.Equal(TestIcd.Topic("first"), _service.All[0].Addresses!["oven.v1.Reading"]);
        Assert.Equal("1", _store.SecretsOf(id)["password"]);

        Assert.Equal("addresses-invalid", _service.LoadAddresses(id, "x"u8.ToArray()).Issue!.Code);
        Assert.Equal("connection-missing", _service.LoadAddresses("x", "{}"u8.ToArray()).Issue!.Code);
        Assert.Single(_service.All[0].Addresses!);

        _service.LoadAddresses(id, """{"shop.v1.Order":"second"}"""u8.ToArray());
        Assert.Equal(["shop.v1.Order"], _service.All[0].Addresses!.Keys);
    }

    [Fact]
    public async Task A_test_uses_the_stored_password_unless_another_is_typed()
    {
        var id = Save(null, "A", new() { ["password"] = "wrong" }).Value!.Id;
        var input = new ConnectionInput("A", "memory", false, new Dictionary<string, string>());
        Assert.Equal("connection-failed", (await _service.TestAsync(id, input, new Dictionary<string, string?>(), default))!.Code);
        Assert.Null(await _service.TestAsync(id, input, new Dictionary<string, string?> { ["password"] = "right" }, default));
        Assert.Null(await _service.TestAsync(null, input, new Dictionary<string, string?>(), default));
    }

    private Outcome<Connection> Save(string? id, string name, Dictionary<string, string?> secrets) =>
        _service.Save(id, new ConnectionInput(name, "memory", false, new Dictionary<string, string>()), secrets);
}
