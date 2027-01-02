using System.Security.Claims;
using AllInFavorish.Api.Identity;
using Amazon.DynamoDBv2;
using Amazon.Runtime;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AllInFavorish.Api.Development;

/// <summary>Everything that only a developer's computer gets: invented people and a local database.</summary>
internal static class LocalServices
{
    /// <summary>Adds the services. Call this only in the Development environment.</summary>
    /// <param name="builder">The application that is being built.</param>
    public static void Add(WebApplicationBuilder builder)
    {
        if (!builder.Environment.IsDevelopment())
        {
            throw new InvalidOperationException("Invented people can sign in only in the Development environment.");
        }

        var people = TestPeople.Read();
        builder.Services.AddSingleton(people);
        builder.Services.AddAuthentication(TestSignInHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TestSignInHandler>(TestSignInHandler.SchemeName, null);

        builder.Services.Configure<LocalDatabaseOptions>(builder.Configuration.GetSection(LocalDatabaseOptions.Section));
        builder.Services.AddSingleton<LocalDatabase>();

        // The address is known once the database has started. The key is a made-up one that DynamoDB Local asks for, so the
        // computer's own AWS account is never used.
        builder.Services.AddSingleton<IAmazonDynamoDB>(services => new AmazonDynamoDBClient(
            new BasicAWSCredentials("local", "local"),
            new AmazonDynamoDBConfig { ServiceURL = services.GetRequiredService<LocalDatabase>().Address.ToString() }));
        if (builder.Configuration.GetValue<int?>(ProcessWatch.Setting) is { } processId)
        {
            // Before the database, whose first start can take minutes.
            builder.Services.AddHostedService(services =>
                new ProcessWatch(processId, services.GetRequiredService<IHostApplicationLifetime>()));
        }

        builder.Services.AddSingleton<LocalSetup>();
        builder.Services.AddHostedService(services => services.GetRequiredService<LocalSetup>());
    }

    /// <summary>Adds the request with which the app starts the signed-in person's demo over. It is no part of the service.</summary>
    /// <param name="routes">The application's routes.</param>
    public static void MapReset(IEndpointRouteBuilder routes) => routes
        .MapPost("/development/demo/reset", async Task<Results<NoContent, NotFound>> (ClaimsPrincipal user, LocalSetup setup) =>
            await setup.ResetAsync(Caller.From(user).AccountId) ? TypedResults.NoContent() : TypedResults.NotFound())
        .RequireAuthorization()
        .ExcludeFromDescription();
}
