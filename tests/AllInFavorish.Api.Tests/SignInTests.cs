using System.Net;
using System.Net.Http.Headers;
using AllInFavorish.Api.Development;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AllInFavorish.Api.Tests;

/// <summary>Who the server lets in.</summary>
public sealed class SignInTests(LocalServer server)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null)]
    [InlineData("Bearer test-")]
    [InlineData("Bearer test-nobody")]
    [InlineData("Bearer u07")]
    [InlineData("Basic test-u07")]
    public async Task UnknownPerson_IsRefused(string? header)
    {
        using var client = server.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(client, "/v1/groups", header));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task TestIdentity_CannotSignInOutsideDevelopment(string environment)
    {
        await using var deployed = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseEnvironment(environment));
        using var client = deployed.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(client, "/v1/groups", "Bearer test-u07"));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(client, $"/v1/groups/{LocalServer.WeekendCrew}", "Bearer test-u07"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(client, "/openapi/v1.json", null));
    }

    [Fact]
    public void LocalServices_CannotBeAddedOutsideDevelopment()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });

        Assert.Throws<InvalidOperationException>(() => LocalServices.Add(builder));
    }

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string address, string? header)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(address, UriKind.Relative));
        request.Headers.Authorization = header is null ? null : AuthenticationHeaderValue.Parse(header);
        using var response = await client.SendAsync(request, Token);
        return response.StatusCode;
    }
}
