using AllInFavorish.Core.Rsvps;

namespace AllInFavorish.Local.Tests.Rsvps;

/// <summary>An in-memory service for one event that can lose a reply after committing.</summary>
internal sealed class SimulatedRsvpService(EventSnapshot start) : IRsvpService
{
    private readonly Dictionary<Guid, RsvpCommand> _receipts = [];

    public EventSnapshot Current { get; private set; } = start;

    public int Commits { get; private set; }

    public List<RsvpCommand> Received { get; } = [];

    public bool LoseNextReply { get; set; }

    /// <summary>Gets or sets whether a reply waits until the caller gives up.</summary>
    public bool HoldReplies { get; set; }

    public bool Offline { get; set; }

    public bool Revoked { get; set; }

    public void MoveTo(DateTimeOffset start) => Current = Current with
    {
        StartsAt = start,
        EditVersion = Current.EditVersion + 1,
        ScheduleRevision = Current.ScheduleRevision + 1,
        GoingCount = 0,
    };

    public void Rename(string title) => Current = Current with { Title = title, EditVersion = Current.EditVersion + 1 };

    public void Cancel() => Current = Current with { IsCancelled = true, EditVersion = Current.EditVersion + 1 };

    /// <summary>Commits an answer from this person's other phone.</summary>
    public void AnswerElsewhere(RsvpAnswer answer) => Commit(answer);

    public async Task<RsvpOutcome> SendAsync(RsvpCommand command, CancellationToken cancellationToken)
    {
        if (Offline)
        {
            throw new HttpRequestException("offline");
        }

        Received.Add(command);
        var outcome = Handle(command);
        if (LoseNextReply)
        {
            LoseNextReply = false;
            throw new HttpRequestException("reply lost");
        }

        if (HoldReplies)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        return outcome;
    }

    private RsvpOutcome Handle(RsvpCommand command)
    {
        if (Revoked)
        {
            return new RsvpOutcome.AccessDenied();
        }

        if (_receipts.TryGetValue(command.OperationId, out var first))
        {
            return first == command
                ? new RsvpOutcome.Accepted(Current)
                : throw new InvalidOperationException("The identifier was reused for a different request.");
        }

        if (Current.IsCancelled || command.ScheduleRevision != Current.ScheduleRevision
            || command.BaseAnswerVersion != Current.AnswerVersion)
        {
            return new RsvpOutcome.Conflict(Current);
        }

        Commit(command.Answer);
        _receipts.Add(command.OperationId, command);
        return new RsvpOutcome.Accepted(Current);
    }

    private void Commit(RsvpAnswer answer)
    {
        Commits++;
        Current = Current with
        {
            ConfirmedAnswer = answer,
            AnswerVersion = Current.AnswerVersion + 1,
            GoingCount = answer == RsvpAnswer.Going ? 1 : 0,
        };
    }
}
