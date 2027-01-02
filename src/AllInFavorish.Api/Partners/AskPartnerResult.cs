namespace AllInFavorish.Api.Partners;

/// <summary>What became of a person's choice of a partner.</summary>
internal enum AskPartnerResult
{
    /// <summary>It is saved. The two are partners if the other person chose the caller, too.</summary>
    Saved,

    /// <summary>Nothing was saved, because the caller isn't in the group.</summary>
    NotAMember,

    /// <summary>Nothing was saved, because the chosen person is the caller or isn't in the group.</summary>
    NotPossible,

    /// <summary>Nothing was saved, because the caller's choice of somebody else has to end first.</summary>
    AlreadyChosen,
}
