using System.Net.Http.Headers;
using AllInFavorish.Api.Storage;
using Amazon.DynamoDBv2;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

[assembly: AssemblyFixture(typeof(AllInFavorish.Api.Tests.LocalServer))]

namespace AllInFavorish.Api.Tests;

/// <summary>The real server in memory, with a real DynamoDB Local. Every test shares it and creates its own groups.</summary>
public class LocalServer : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>The demo friends' group, in which Sam (u01) is the owner and Robin (u10) is not a member.</summary>
    public static readonly Guid WeekendCrew = new("6dc6a54e-dd5e-4d26-dbc2-59a924d85308");

    internal IAmazonDynamoDB Database => Services.GetRequiredService<IAmazonDynamoDB>();

    internal string Table => Services.GetRequiredService<IOptions<TableOptions>>().Value.Name;

    /// <summary>Starts the server before the tests, which run at the same time and could otherwise each start one.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask InitializeAsync()
    {
        _ = Server;
        return ValueTask.CompletedTask;
    }

    /// <summary>Creates a client that is signed in as an invented person.</summary>
    /// <param name="person">The person's identifier in the demo file.</param>
    public HttpClient As(string person)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", $"test-{person}");
        return client;
    }

    /// <inheritdoc/>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("LocalDatabase:InMemory", "true");
    }
}
