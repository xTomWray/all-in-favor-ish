using System.Text.Json;
using System.Text.Json.Serialization;

namespace AllInFavorish.Mobile.Demo.Fixtures;

/// <summary>A demo file in the <c>allinfavorish.fixture.v1</c> layout. <see cref="FixtureReader"/> creates valid ones.</summary>
/// <remarks>
/// The last three sections tell a tester what to do and expect. They are checked but never imported, so they can't decide
/// an outcome in advance.
/// </remarks>
internal sealed record Fixture(
    string SchemaVersion,
    string Profile,
    string Handling,
    FixtureClock Clock,
    FixtureSafety Safety,
    IReadOnlyList<FixtureArea> Areas,
    IReadOnlyList<FixtureUser> Users,
    FixtureState SimulatedState,
    JsonElement ContextOnly,
    JsonElement Walkthrough,
    JsonElement AppInvitationScenarios)
{
    private readonly string? _viewerId;

    /// <summary>Gets the person whose phone the demo shows at first.</summary>
    [JsonIgnore]
    public string ActorId => Walkthrough.GetProperty("actorId").GetString()!;

    /// <summary>Gets the person whose phone the demo shows. It gives no access to anything.</summary>
    [JsonIgnore]
    public string ViewerId
    {
        get => _viewerId ?? ActorId;
        init => _viewerId = value;
    }
}

/// <summary>The moment at which the demo stands still.</summary>
internal sealed record FixtureClock(string TimeZone, DateTime ReferenceLocal, string Mode);

/// <summary>Promises that the demo reaches nothing outside its own store.</summary>
internal sealed record FixtureSafety(
    bool ProductionAllowed,
    bool LiveNotifications,
    bool ExternalCalendarWrites,
    bool LiveGeocoding,
    bool LiveAccountCreation,
    bool LiveMessages,
    bool ResetOnlyThisFixture);

/// <summary>An invented town.</summary>
internal sealed record FixtureArea(string Id, string Name, bool Fictional, string Precision);

/// <summary>An invented person.</summary>
/// <param name="Id">Identifies the person in the file.</param>
/// <param name="DisplayName">The name that others see.</param>
/// <param name="Aliases">Other names that a search may find.</param>
/// <param name="AreaId">The town.</param>
/// <param name="Picture">The name of a drawn face, or null for none.</param>
internal sealed record FixtureUser(string Id, string DisplayName, IReadOnlyList<string> Aliases, string AreaId, string? Picture = null);

/// <summary>The starting state, which is all that an import copies besides people and areas.</summary>
/// <param name="DefaultUserSettings">The settings that every person starts with.</param>
/// <param name="FriendDiscoveryOptOut">Who doesn't want to be seen in friends' lists.</param>
/// <param name="UndirectedFriendships">Pairs of friends.</param>
/// <param name="Groups">The groups.</param>
/// <param name="Events">The plans.</param>
/// <param name="Couples">Pairs of partners who both agreed, or null for none. Only the local server uses them.</param>
/// <param name="ShortcutChoices">What people chose for themselves, or null when nobody did. Only the local server uses them.</param>
/// <param name="PrivateFriendsLists">Who shows their friends list to nobody, or null for nobody.</param>
internal sealed record FixtureState(
    FixtureSettings DefaultUserSettings,
    IReadOnlyList<string> FriendDiscoveryOptOut,
    IReadOnlyList<IReadOnlyList<string>> UndirectedFriendships,
    IReadOnlyList<FixtureGroup> Groups,
    IReadOnlyList<FixtureEvent> Events,
    IReadOnlyList<IReadOnlyList<string>>? Couples = null,
    FixtureShortcutChoices? ShortcutChoices = null,
    IReadOnlyList<string>? PrivateFriendsLists = null);

/// <summary>Who chose to be in a ready-made shortcut. Everybody else chose neither.</summary>
internal sealed record FixtureShortcutChoices(IReadOnlyList<string> Guys, IReadOnlyList<string> Girls);

/// <summary>The settings that every person starts with.</summary>
internal sealed record FixtureSettings(string FriendDiscovery, bool ShareFreeBusy, bool ShareLocation, bool ExternalCalendarSync);

/// <summary>A group of friends.</summary>
internal sealed record FixtureGroup(string Id, string Name, string OwnerId, IReadOnlyList<string> MemberIds, string AppInvitePolicy);

/// <summary>A plan with either a fixed start, which may be cancelled, or an open poll.</summary>
internal sealed record FixtureEvent(
    string Id,
    string GroupId,
    string Title,
    string Visibility,
    string HostId,
    FixtureAudience MemberAudience,
    IReadOnlyList<JsonElement> GuestGrants,
    string State,
    string TimeZone,
    int DurationMinutes,
    string? Venue = null,
    DateTime? StartLocal = null,
    DateTime? ClosesLocal = null,
    IReadOnlyList<FixtureOption>? Options = null,
    string? Address = null,
    string? Notes = null,
    FixtureAnswers? Answers = null);

/// <summary>The answers that the service confirmed before the demo starts. Everybody else hasn't answered.</summary>
internal sealed record FixtureAnswers(IReadOnlyList<string> Going, IReadOnlyList<string> Maybe, IReadOnlyList<string> CantGo);

/// <summary>A start time that a poll offers.</summary>
internal sealed record FixtureOption(string Id, DateTime StartLocal);

/// <summary>Who can see an event.</summary>
/// <param name="MemberIds">The selected members, or null for everyone in the group.</param>
[JsonConverter(typeof(FixtureAudienceConverter))]
internal sealed record FixtureAudience(IReadOnlyList<string>? MemberIds);

/// <summary>Reads an audience, which is either a list of people or the words for a whole group.</summary>
internal sealed class FixtureAudienceConverter : JsonConverter<FixtureAudience>
{
    private const string WholeGroup = "active_group_members";

    /// <inheritdoc/>
    public override FixtureAudience Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.StartArray)
        {
            return new FixtureAudience(JsonSerializer.Deserialize<string[]>(ref reader, options));
        }

        return reader.TokenType == JsonTokenType.String && reader.ValueTextEquals(WholeGroup)
            ? new FixtureAudience((IReadOnlyList<string>?)null)
            : throw new JsonException($"An audience is a list of people or \"{WholeGroup}\".");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, FixtureAudience value, JsonSerializerOptions options) =>
        throw new NotSupportedException();
}
