namespace AllInFavorish.Core.Groups;

/// <summary>The service answered that it will not create the group. Sending the same request again can't help.</summary>
public sealed class GroupRefusedException : Exception
{
    /// <summary>Creates the exception.</summary>
    public GroupRefusedException()
        : base("The service refused to create the group.")
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">What happened, without the group's name.</param>
    public GroupRefusedException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and its cause.</summary>
    /// <param name="message">What happened, without the group's name.</param>
    /// <param name="innerException">The cause.</param>
    public GroupRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
