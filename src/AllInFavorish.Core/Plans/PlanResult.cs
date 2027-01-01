namespace AllInFavorish.Core.Plans;

/// <summary>Says how a person finished with a plan.</summary>
public enum PlanResult
{
    /// <summary>The person is still working on it.</summary>
    None,

    /// <summary>The plan is saved on this phone.</summary>
    Saved,

    /// <summary>The plan is gone from this phone.</summary>
    Deleted,
}
