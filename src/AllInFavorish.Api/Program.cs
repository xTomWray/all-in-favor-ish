using AllInFavorish.Api.Friends;
using AllInFavorish.Api.Groups;
using AllInFavorish.Api.Identity;
using AllInFavorish.Api.Invitations;
using AllInFavorish.Api.Partners;
using AllInFavorish.Api.Shortcuts;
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

// Without this, unreadable JSON gets 500 in Development and 400 everywhere else.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.Configure<TableOptions>(builder.Configuration.GetSection(TableOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<Table>();
builder.Services.AddSingleton<Couples>();
builder.Services.AddSingleton<GroupStore>();
builder.Services.AddSingleton<MembershipStore>();
builder.Services.AddSingleton<GroupInviteRules>();
builder.Services.AddSingleton<FriendStore>();
builder.Services.AddSingleton<InvitationStore>();
builder.Services.AddSingleton<ShortcutStore>();
builder.Services.AddSingleton<PartnerStore>();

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
app.MapMemberships();
app.MapGroupSettings();
app.MapFriends();
app.MapShortcuts();
app.MapInvitations();
app.MapPartners();
if (isLocal)
{
    app.MapOpenApi();
}

#if DEBUG
if (isLocal)
{
    AllInFavorish.Api.Development.LocalServices.MapReset(app);
}
#endif

await app.RunAsync();
