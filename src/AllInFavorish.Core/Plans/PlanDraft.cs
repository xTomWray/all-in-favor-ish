namespace AllInFavorish.Core.Plans;

/// <summary>What a person fills in to make a plan.</summary>
/// <param name="PlanId">Identifies the plan. Saving the same identifier again changes that plan.</param>
/// <param name="Title">The plan's name. It can't be blank.</param>
/// <param name="StartsAt">When the plan starts.</param>
/// <param name="Venue">Where it takes place, or an empty string.</param>
/// <param name="Notes">Free text, or an empty string.</param>
/// <param name="Address">The venue's street address, or an empty string.</param>
public sealed record PlanDraft(Guid PlanId, string Title, DateTimeOffset StartsAt, string Venue, string Notes, string Address = "");
