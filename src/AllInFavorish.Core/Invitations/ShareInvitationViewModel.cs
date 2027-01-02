using AllInFavorish.Contracts.Invitations;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AllInFavorish.Core.Invitations;

/// <summary>Drives the screen that previews one invitation and hands it to the phone's own apps.</summary>
/// <remarks>Every way to share carries the same link. Nothing is recorded, because the phone doesn't say what was sent.</remarks>
/// <param name="composer">Opens the phone's own apps.</param>
public sealed partial class ShareInvitationViewModel(IMessageComposer composer) : ObservableObject
{
    /// <summary>Gets the invitation.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading))]
    [NotifyPropertyChangedFor(nameof(Outcome))]
    [NotifyPropertyChangedFor(nameof(Message))]
    public partial SentInvitation? Invitation { get; private set; }

    /// <summary>Gets whom the invitation is for.</summary>
    public string Heading => Invitation is null ? string.Empty : $"Invitation for {Invitation.RecipientName}";

    /// <summary>Gets what happens when the recipient accepts.</summary>
    public string Outcome => Invitation is null ? string.Empty : InvitationMessage.Outcome(Invitation);

    /// <summary>Gets the whole message.</summary>
    public string Message => Invitation is null ? string.Empty : InvitationMessage.For(Invitation);

    /// <summary>Gets what the phone just did, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    public partial string? Note { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="Note"/> has a message.</summary>
    public bool HasNote => Note is not null;

    /// <summary>Chooses the invitation.</summary>
    /// <param name="invitation">The invitation.</param>
    public void Open(SentInvitation invitation) => Invitation = invitation;

    [RelayCommand]
    private Task TextAsync() => ComposeAsync(() => composer.ComposeTextAsync(Message), "This phone can't write text messages.");

    [RelayCommand]
    private Task EmailAsync() =>
        ComposeAsync(() => composer.ComposeEmailAsync(InvitationMessage.Subject, Message), "This phone has no email app that's set up.");

    [RelayCommand]
    private Task ShareAsync()
    {
        Note = null;
        return composer.ShareAsync(Message);
    }

    [RelayCommand]
    private async Task CopyAsync()
    {
        await composer.CopyAsync(Message);
        Note = "Copied. Paste it wherever you like.";
    }

    private async Task ComposeAsync(Func<Task<bool>> compose, string problem)
    {
        Note = null;
        if (!await compose())
        {
            await composer.CopyAsync(Message);
            Note = $"{problem} The invitation was copied instead, so you can paste it wherever you like.";
        }
    }
}
