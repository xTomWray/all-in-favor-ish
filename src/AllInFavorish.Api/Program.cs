using AllInFavorish.Api.Groups;
using AllInFavorish.Api.Identity;
using AllInFavorish.Api.Storage;
using Amazon.DynamoDBv2;
using Microsoft.AspNetCore.Authentication;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info.Title = "All in Favor-ish";
    return Task.CompletedTask;
}));
builder.Services.AddAuthorization();
builder.Services.Configure<TableOptions>(builder.Configuration.GetSection(TableOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<GroupStore>();

// A developer's computer, and nothing else, gets invented people and a local database. Release builds lack the code.
var isLocal = false;
#if DEBUG
isLocal = builder.Environment.IsDevelopment();
if (isLocal)
{
    AllInFavorish.Api.Development.LocalServices.Add(builder);
}
#endif
if (!isLocal)
{
    builder.Services.AddAuthentication(NoSignInHandler.SchemeName)
        .AddScheme<AuthenticationSchemeOptions, NoSignInHandler>(NoSignInHandler.SchemeName, null);
    builder.Services.AddSingleton<IAmazonDynamoDB>(_ => new AmazonDynamoDBClient());
}

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.MapGroups();
if (isLocal)
{
    app.MapOpenApi();
}

await app.RunAsync();
