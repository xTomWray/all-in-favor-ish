using System.Globalization;
using AllInFavorish.Api.Friends;
using AllInFavorish.Api.Groups;
using AllInFavorish.Api.Identity;
using AllInFavorish.Api.Storage;
using AllInFavorish.Contracts.Invitations;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;

namespace AllInFavorish.Api.Invitations;

/// <summary>Keeps invitations to the app in DynamoDB, and turns an accepted one into a friendship and at most one membership.</summary>
/// <remarks>
/// An invitation is either for an account that the sender chose, or for somebody new, whom nobody can verify. The first
/// person to accept the second kind claims it, and nothing else happens until the sender confirms them.
/// </remarks>
/// <param name="database">The DynamoDB client.</param>
/// <param name="table">Reads the table and prepares writes to it.</param>
/// <param name="friends">Finds the invited person and prepares the friendship.</param>
/// <param name="groups">Prepares the membership.</param>
/// <param name="rules">Says who may offer a group.</param>
/// <param name="timeProvider">Supplies the time.</param>
internal sealed class InvitationStore(
    IAmazonDynamoDB database, Table table, FriendStore friends, GroupStore groups, GroupInviteRules rules, TimeProvider timeProvider)
{
    private const int Attempts = 5;
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    /// <summary>Creates an invitation, or returns what an earlier attempt created.</summary>
    /// <param name="caller">The sender.</param>
    /// <param name="invitationId">The same for every retry of one intended invitation.</param>
    /// <param name="request">A request that was checked: it names a new person or a friendship, not both.</param>
    /// <param name="cancellationToken">Stops waiting. The invitation may still have been created.</param>
    /// <returns>The invitation, or why there is none.</returns>
    public async Task<CreateInvitationResult> CreateAsync(
        Caller caller, Guid invitationId, CreateInvitationRequest request, CancellationToken cancellationToken)
    {
        if (await ReadAsync(invitationId, cancellationToken) is { } earlier)
        {
            return Repeat(earlier, caller, request);
        }

        Caller? person = null;
        if (request.FriendshipId is { } friendshipId)
        {
            person = await friends.FindAccountAsync(caller, friendshipId, request.PersonId, cancellationToken);
            if (person is null)
            {
                return new CreateInvitationResult.PersonNotFound();
            }
        }

        (string Name, Guid MembershipId)? group = null;
        if (request.GroupId is { } groupId)
        {
            group = await rules.FindAsync(caller, groupId, cancellationToken);
            if (group is null)
            {
                return new CreateInvitationResult.GroupNotAllowed();
            }
        }

        if (person is not null
            && (await ReadListAsync(caller, TableKeys.SentPrefix, cancellationToken)).Exists(item =>
                IsUnfinished(item) && item.RecipientId == person.AccountId && item.GroupId == request.GroupId))
        {
            return new CreateInvitationResult.AlreadyInvited();
        }

        var now = timeProvider.GetUtcNow();
        var invitation = new Invitation(
            invitationId,
            InvitationCode.Create(invitationId),
            caller,
            person?.DisplayName ?? request.NewPersonName!,
            person?.AccountId,
            request.GroupId,
            group?.Name,
            group?.MembershipId,
            InvitationStatus.Open,
            AcceptedBy: null,
            JoinsGroup: false,
            now,
            now + Lifetime);
        var steps = new List<TransactWriteItem>
        {
            table.PutNew(TableKeys.Invitation(invitationId), invitation.ToItem(Describe(request))),
            table.Put(TableKeys.Sent(caller.AccountId, invitationId), Pointer(invitationId)),
        };
        if (person is not null)
        {
            steps.Add(table.Put(TableKeys.Received(person.AccountId, invitationId), Pointer(invitationId)));
        }

        try
        {
            await WriteAsync(steps, cancellationToken);
            return new CreateInvitationResult.Created(invitation.AsSent());
        }
        catch (TransactionCanceledException)
        {
            // A retry that ran at the same moment was quicker.
            if (await ReadAsync(invitationId, cancellationToken) is { } other)
            {
                return Repeat(other, caller, request);
            }

            throw;
        }
    }

    /// <summary>Lists the caller's unfinished invitations.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>What they sent and what is for them, newest first.</returns>
    public async Task<InvitationList> ListAsync(Caller caller, CancellationToken cancellationToken)
    {
        var sent = await ReadListAsync(caller, TableKeys.SentPrefix, cancellationToken);
        var received = new List<ReceivedInvitation>();
        foreach (var invitation in await ReadListAsync(caller, TableKeys.ReceivedPrefix, cancellationToken))
        {
            if (IsUnfinished(invitation)
                && IsFor(invitation, caller)
                && !await friends.HasBlockAsync(invitation.Sender.AccountId, caller.AccountId, cancellationToken))
            {
                received.Add(await DescribeAsync(invitation, cancellationToken));
            }
        }

        return new InvitationList([.. sent.Where(IsUnfinished).Select(invitation => invitation.AsSent())], received);
    }

    /// <summary>Shows an invitation to whoever has its link. This changes nothing.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="code">The secret from the link.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The invitation, or null when the caller can't use it. The reason stays secret.</returns>
    public async Task<ReceivedInvitation?> OpenAsync(Caller caller, string? code, CancellationToken cancellationToken)
    {
        if (InvitationCode.ReadId(code) is not { } invitationId
            || await ReadAsync(invitationId, cancellationToken) is not { } invitation
            || !MaySee(invitation, caller, code))
        {
            return null;
        }

        if (invitation.AcceptedBy?.AccountId != caller.AccountId
            && (!IsUnfinished(invitation) || await friends.HasBlockAsync(invitation.Sender.AccountId, caller.AccountId, cancellationToken)))
        {
            return null;
        }

        return await DescribeAsync(invitation, cancellationToken);
    }

    /// <summary>Accepts an invitation. A retry returns what the first one recorded, whatever it asks for.</summary>
    /// <param name="caller">The signed-in person.</param>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="code">The secret from the link, or null when the invitation is for the caller's account.</param>
    /// <param name="joinGroup">Whether the caller wants to join the offered group.</param>
    /// <param name="cancellationToken">Stops waiting. It may still have been accepted.</param>
    /// <returns>The recorded outcome, or why nothing happened.</returns>
    public Task<AcceptInvitationResult> AcceptAsync(
        Caller caller, Guid invitationId, string? code, bool joinGroup, CancellationToken cancellationToken) => RetryAsync(
        async () =>
        {
            if (await ReadAsync(invitationId, cancellationToken) is not { } invitation || !MaySee(invitation, caller, code))
            {
                return new AcceptInvitationResult.Unusable();
            }

            if (invitation.AcceptedBy?.AccountId == caller.AccountId)
            {
                return new AcceptInvitationResult.Done(await DescribeAsync(invitation, cancellationToken));
            }

            if (invitation.Status != InvitationStatus.Open || !IsUnfinished(invitation))
            {
                return new AcceptInvitationResult.Unusable();
            }

            if (joinGroup && !await IsGroupAvailableAsync(invitation, cancellationToken))
            {
                return new AcceptInvitationResult.GroupUnavailable();
            }

            var accepted = invitation with { AcceptedBy = caller, JoinsGroup = joinGroup };
            return invitation.RecipientId is null
                ? await ClaimAsync(accepted, cancellationToken)
                : await FinishAsync(accepted, cancellationToken);
        },
        cancellationToken);

    /// <summary>Confirms that the right person accepted an invitation for somebody new. This makes them friends.</summary>
    /// <param name="caller">The sender.</param>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="cancellationToken">Stops waiting. It may still have been confirmed.</param>
    /// <returns>
    /// The outcome. When the group has become unavailable, the invitation is open again for the confirmed person alone, who
    /// then decides whether to be friends without it.
    /// </returns>
    public Task<AcceptInvitationResult> ConfirmAsync(Caller caller, Guid invitationId, CancellationToken cancellationToken) => RetryAsync(
        async () =>
        {
            if (await ReadAsync(invitationId, cancellationToken) is not { AcceptedBy: { } person } invitation
                || invitation.Sender.AccountId != caller.AccountId)
            {
                return new AcceptInvitationResult.Unusable();
            }

            if (invitation.Status == InvitationStatus.Accepted)
            {
                return new AcceptInvitationResult.Done(await DescribeAsync(invitation, cancellationToken));
            }

            if (!IsUnfinished(invitation))
            {
                return new AcceptInvitationResult.Unusable();
            }

            if (!invitation.JoinsGroup || await IsGroupAvailableAsync(invitation, cancellationToken))
            {
                return await FinishAsync(invitation, cancellationToken);
            }

            await WriteAsync(
                [
                    table.Update(
                        TableKeys.Invitation(invitationId),
                        "SET phase = :open, recipientId = :person, recipientName = :name, joinsGroup = :no REMOVE acceptedById, acceptedByName",
                        "phase = :waiting AND acceptedById = :person",
                        new()
                        {
                            [":open"] = new(nameof(InvitationStatus.Open)),
                            [":waiting"] = new(nameof(InvitationStatus.Waiting)),
                            [":person"] = new(person.AccountId),
                            [":name"] = new(person.DisplayName),
                            [":no"] = new() { BOOL = false },
                        }),
                ],
                cancellationToken);
            return new AcceptInvitationResult.GroupUnavailable();
        },
        cancellationToken);

    /// <summary>Withdraws an invitation that isn't finished, also when somebody waits to be confirmed.</summary>
    /// <param name="caller">The sender. Nothing happens when somebody else sent it, or when it was accepted.</param>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="cancellationToken">Stops waiting. It may still have been withdrawn.</param>
    /// <returns>A task that completes once nobody can accept it.</returns>
    public Task WithdrawAsync(Caller caller, Guid invitationId, CancellationToken cancellationToken) => RetryAsync(
        async () =>
        {
            if (await ReadAsync(invitationId, cancellationToken) is { } invitation
                && invitation.Sender.AccountId == caller.AccountId
                && invitation.Status != InvitationStatus.Accepted)
            {
                var removal = table.Delete(TableKeys.Invitation(invitationId));
                removal.Delete.ConditionExpression = "phase = :phase";
                removal.Delete.ExpressionAttributeValues = new() { [":phase"] = new(invitation.Status.ToString()) };
                var steps = new List<TransactWriteItem> { removal, table.Delete(TableKeys.Sent(caller.AccountId, invitationId)) };
                if ((invitation.RecipientId ?? invitation.AcceptedBy?.AccountId) is { } recipientId)
                {
                    steps.Add(table.Delete(TableKeys.Received(recipientId, invitationId)));
                }

                await WriteAsync(steps, cancellationToken);
            }

            return true;
        },
        cancellationToken);

    private static Dictionary<string, AttributeValue> Pointer(Guid invitationId) => new() { ["invitationId"] = new(invitationId.ToString()) };

    // A retry must ask for the same thing. The text is only ever compared.
    private static string Describe(CreateInvitationRequest request) =>
        $"{request.GroupId}/{request.FriendshipId}/{request.PersonId}/{request.NewPersonName}";

    private static CreateInvitationResult Repeat(Invitation earlier, Caller caller, CreateInvitationRequest request) =>
        earlier.Sender.AccountId == caller.AccountId && earlier.Request == Describe(request)
            ? new CreateInvitationResult.Created(earlier.AsSent())
            : new CreateInvitationResult.IdentifierReused();

    private static bool IsFor(Invitation invitation, Caller caller) =>
        invitation.RecipientId == caller.AccountId || invitation.AcceptedBy?.AccountId == caller.AccountId;

    // An invitation for an account, or one that somebody has claimed, is for nobody else, even with the right link.
    private static bool MaySee(Invitation invitation, Caller caller, string? code) =>
        invitation.Sender.AccountId != caller.AccountId
        && (IsFor(invitation, caller) || (invitation is { RecipientId: null, Status: InvitationStatus.Open } && InvitationCode.Matches(invitation.Code, code)));

    private bool IsUnfinished(Invitation invitation) =>
        invitation.Status != InvitationStatus.Accepted && invitation.ExpiresAt > timeProvider.GetUtcNow();

    private async Task<bool> IsGroupAvailableAsync(Invitation invitation, CancellationToken cancellationToken) =>
        invitation is { GroupId: { } groupId, MembershipId: { } membershipId }
        && await rules.IsAvailableAsync(invitation.Sender.AccountId, membershipId, groupId, cancellationToken);

    private async Task<ReceivedInvitation> DescribeAsync(Invitation invitation, CancellationToken cancellationToken) => new(
        invitation.InvitationId,
        invitation.Sender.DisplayName,
        invitation.GroupName is { } name ? new OfferedGroup(name, await IsGroupAvailableAsync(invitation, cancellationToken)) : null,
        invitation.Status,
        invitation.JoinsGroup,
        invitation.ExpiresAt,
        invitation.RecipientId is null);

    // The sender gets a full week to confirm, however late the person accepted.
    private async Task<AcceptInvitationResult> ClaimAsync(Invitation accepted, CancellationToken cancellationToken)
    {
        var person = accepted.AcceptedBy!;
        if (await friends.HasBlockAsync(accepted.Sender.AccountId, person.AccountId, cancellationToken))
        {
            return new AcceptInvitationResult.Unusable();
        }

        var waiting = accepted with { Status = InvitationStatus.Waiting, ExpiresAt = timeProvider.GetUtcNow() + Lifetime };
        var values = Acceptance(waiting, InvitationStatus.Open);
        values[":expires"] = Invitation.Moment(waiting.ExpiresAt);
        values[":now"] = Invitation.Moment(timeProvider.GetUtcNow());
        await WriteAsync(
            [
                table.Update(
                    TableKeys.Invitation(accepted.InvitationId),
                    "SET phase = :phase, acceptedById = :person, acceptedByName = :name, joinsGroup = :joins, expiresAt = :expires",
                    "phase = :before AND attribute_not_exists(recipientId) AND expiresAt > :now",
                    values),
                table.Put(TableKeys.Received(person.AccountId, accepted.InvitationId), Pointer(accepted.InvitationId)),
                .. friends.NoBlockSteps(accepted.Sender.AccountId, person.AccountId),
            ],
            cancellationToken);
        return new AcceptInvitationResult.Done(await DescribeAsync(waiting, cancellationToken));
    }

    // The invitation, the friendship and the membership change together or not at all. Every rule that was read before is
    // checked again in the same transaction.
    private async Task<AcceptInvitationResult> FinishAsync(Invitation accepted, CancellationToken cancellationToken)
    {
        var person = accepted.AcceptedBy!;
        if (await friends.PrepareConnectionAsync(accepted.Sender, person, cancellationToken) is not { } connection)
        {
            return new AcceptInvitationResult.Unusable();
        }

        var finished = accepted with { Status = InvitationStatus.Accepted };
        var values = Acceptance(finished, accepted.Status);
        values[":now"] = Invitation.Moment(timeProvider.GetUtcNow());
        var steps = new List<TransactWriteItem>
        {
            table.Update(
                TableKeys.Invitation(accepted.InvitationId),
                "SET phase = :phase, acceptedById = :person, acceptedByName = :name, joinsGroup = :joins",
                "phase = :before AND expiresAt > :now AND (recipientId = :person OR acceptedById = :person)",
                values),
        };
        steps.AddRange(connection);
        if (accepted is { JoinsGroup: true, GroupId: { } groupId, MembershipId: { } membershipId })
        {
            steps.AddRange(rules.AvailabilitySteps(accepted.Sender.AccountId, membershipId, groupId));
            steps.AddRange(await groups.PrepareJoinAsync(person, groupId, cancellationToken));
        }

        await WriteAsync(steps, cancellationToken);
        return new AcceptInvitationResult.Done(await DescribeAsync(finished, cancellationToken));
    }

    private static Dictionary<string, AttributeValue> Acceptance(Invitation accepted, InvitationStatus before) => new()
    {
        [":before"] = new(before.ToString()),
        [":phase"] = new(accepted.Status.ToString()),
        [":person"] = new(accepted.AcceptedBy!.AccountId),
        [":name"] = new(accepted.AcceptedBy.DisplayName),
        [":joins"] = new() { BOOL = accepted.JoinsGroup },
    };

    private async Task<Invitation?> ReadAsync(Guid invitationId, CancellationToken cancellationToken) =>
        (await table.ReadAllAsync([TableKeys.Invitation(invitationId)], cancellationToken)).Select(Invitation.From).SingleOrDefault();

    private async Task<List<Invitation>> ReadListAsync(Caller caller, string prefix, CancellationToken cancellationToken)
    {
        var pointers = await table.QueryAsync(TableKeys.AccountPartition(caller.AccountId), prefix, cancellationToken);
        var items = await table.ReadAllAsync(
            [.. pointers.Select(item => TableKeys.Invitation(Guid.Parse(item["invitationId"].S, CultureInfo.InvariantCulture)))],
            cancellationToken);
        return [.. items.Select(Invitation.From).OrderByDescending(item => item.CreatedAt).ThenBy(item => item.InvitationId)];
    }

    private async Task WriteAsync(List<TransactWriteItem> steps, CancellationToken cancellationToken) =>
        await database.TransactWriteItemsAsync(new TransactWriteItemsRequest { TransactItems = steps }, cancellationToken);

    // A cancelled transaction means that something changed after it was read. Each attempt reads and decides again.
    private async Task<T> RetryAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await work();
            }
            catch (TransactionCanceledException) when (attempt < Attempts)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20 * attempt), timeProvider, cancellationToken);
            }
        }
    }
}
