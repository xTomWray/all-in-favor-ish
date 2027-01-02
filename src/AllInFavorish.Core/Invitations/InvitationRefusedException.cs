namespace AllInFavorish.Core.Invitations;

/// <summary>The service answered that it will not do this. Sending the same request again can't help.</summary>
public sealed class InvitationRefusedException : Exception
{
    /// <summary>Creates the exception.</summary>
    public InvitationRefusedException()
        : base("The service refused the invitation.")
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">What happened, without a name or a code.</param>
    public InvitationRefusedException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and its cause.</summary>
    /// <param name="message">What happened, without a name or a code.</param>
    /// <param name="innerException">The cause.</param>
    public InvitationRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates the exception with the service's reason.</summary>
    /// <param name="reason">The reason.</param>
    public InvitationRefusedException(InvitationRefusal reason)
        : this() => Reason = reason;

    /// <summary>Gets the reason.</summary>
    public InvitationRefusal Reason { get; }
}
