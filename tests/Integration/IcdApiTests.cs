using System.Net.Http.Json;
using System.Net;
using System.Reflection;
using System.Text.Json.Nodes;

namespace Recorder.Integration.Tests;

/// <summary>REC-001: Load an ICD.</summary>
public class IcdApiTests
{
    [Fact]
    public async Task An_icd_is_loaded_replaced_and_kept_after_a_restart()
    {
        await using var host = await RunningHost.Start();
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.GetAsync("/api/icd")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Put(host, FileOf("Package"))).StatusCode);
        Assert.Equal("Bakery", await Name(host));

        Assert.Equal(HttpStatusCode.OK, (await Put(host, FileOf("Definitions"), "?name=Town%20Bakery&version=1.0.0")).StatusCode);
        Assert.Equal("Town Bakery", await Name(host));

        await host.Restart();
        Assert.Equal("Town Bakery", await Name(host));
    }

    [Fact]
    public async Task A_refused_file_gives_a_reason_and_the_icd_stays()
    {
        await using var host = await RunningHost.Start();
        await Put(host, FileOf("Package"));

        var response = await Put(host, [1, 2, 3]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("icd-file-invalid", (string)(await response.Content.ReadFromJsonAsync<JsonNode>())!["code"]!);

        response = await Put(host, FileOf("Definitions"));
        Assert.Equal("icd-identity-required", (string)(await response.Content.ReadFromJsonAsync<JsonNode>())!["code"]!);
        Assert.Equal("Bakery", await Name(host));
    }

    /// <summary>Version 0.2 stored the sender, the receiver and the rate.</summary>
    [Fact]
    public async Task An_icd_that_an_older_version_stored_is_used()
    {
        await using var host = await RunningHost.Start();
        await File.WriteAllTextAsync(Path.Combine(host.Folder, "icd.json"), """
            {"Name":"Old","Version":"1","Types":{"a.B":{"FullName":"a.B","Description":"","Fields":[]}},"Enums":{},
            "Messages":[{"TypeName":"a.B","Name":"B","Module":"a","Sender":"x","Receiver":"y","RateHz":2,"Address":null}]}
            """);
        await host.Restart();
        Assert.Equal("Old", await Name(host));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("not JSON")]
    [InlineData("""{"Name":"a","Version":"1","Messages":null,"Types":{},"Enums":{}}""")]
    public async Task A_damaged_stored_icd_does_not_stop_the_program(string content)
    {
        await using var host = await RunningHost.Start();
        await File.WriteAllTextAsync(Path.Combine(host.Folder, "icd.json"), content);
        await host.Restart();
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.GetAsync("/api/icd")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Put(host, FileOf("Package"))).StatusCode);
    }

    [Theory]
    [InlineData("Origin", "https://example.com")]
    [InlineData("Host", "example.com")]
    [InlineData("Sec-Fetch-Site", "cross-site")]
    public async Task Another_web_site_cannot_use_the_program(string header, string value)
    {
        await using var host = await RunningHost.Start();
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/icd") { Content = new ByteArrayContent(FileOf("Package")) };
        request.Headers.Add(header, value);
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.SendAsync(request)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.GetAsync("/api/icd")).StatusCode);
    }

    private static Task<HttpResponseMessage> Put(RunningHost host, byte[] file, string query = "") =>
        host.Client.PutAsync("/api/icd" + query, new ByteArrayContent(file));

    private static async Task<string?> Name(RunningHost host) =>
        (string?)(await host.Client.GetFromJsonAsync<JsonNode>("/api/icd"))!["name"];

    internal static byte[] FileOf(string name) => File.ReadAllBytes(typeof(IcdApiTests).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == name).Value!);
}
