using AllInFavorish.Core.Plans;
using AllInFavorish.Core.Rsvps;

namespace AllInFavorish.Tests.Rsvps;

/// <summary>A one-event store whose reads and saves can be held back or made to fail.</summary>
internal sealed class FakeRsvpStore(LocalRsvp item) : IRsvpStore
{
    private readonly Lock _gate = new();

    public LocalRsvp Item { get; set; } = item;

    public ManualResetEventSlim ReadsAllowed { get; } = new(true);

    public ManualResetEventSlim SavesAllowed { get; } = new(true);

    public bool FailSaves { get; set; }

    public bool FailNextSave { get; set; }

    public int Choices => Answers.Count;

    public List<RsvpAnswer> Answers { get; } = [];

    public LocalRsvp? Find(Guid eventId)
    {
        ReadsAllowed.Wait(TimeSpan.FromSeconds(10));
        return eventId == Item.Event.EventId ? Item : null;
    }

    public IReadOnlyList<LocalRsvp> List() => [Item];

    public LocalRsvp Choose(Guid eventId, RsvpAnswer answer)
    {
        SavesAllowed.Wait(TimeSpan.FromSeconds(10));
        if (FailSaves || FailNextSave)
        {
            FailNextSave = false;
            throw new IOException("disk full");
        }

        lock (_gate)
        {
            Answers.Add(answer);
            return Item = Item with
            {
                State = RsvpSyncState.Pending,
                LocalAnswer = answer,
                OperationId = Guid.NewGuid(),
                ChosenForStartsAt = Item.Event.StartsAt,
            };
        }
    }

    public void KeepConfirmed(Guid eventId) => Item = new(Item.Event, RsvpSyncState.Confirmed, null, null, null);

    public void Refresh(EventSnapshot snapshot) => Item = Item with { Event = snapshot };

    public List<PlanDraft> SavedPlans { get; } = [];

    public List<Guid> DeletedPlans { get; } = [];

    public void SavePlan(PlanDraft plan)
    {
        if (FailSaves)
        {
            throw new IOException("disk full");
        }

        SavedPlans.Add(plan);
    }

    public void DeletePlan(Guid planId) => DeletedPlans.Add(planId);

    public RsvpCommand? TakeNext(IReadOnlySet<Guid> skip) => null;

    public void Complete(RsvpCommand command, RsvpOutcome outcome)
    {
    }
}
