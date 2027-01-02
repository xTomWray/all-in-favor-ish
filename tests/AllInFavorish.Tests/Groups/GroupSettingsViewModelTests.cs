using AllInFavorish.Contracts.Groups;
using AllInFavorish.Core.Groups;
using AllInFavorish.Core.Invitations;
using AllInFavorish.Tests.Invitations;

namespace AllInFavorish.Tests.Groups;

public sealed class GroupSettingsViewModelTests
{
    private readonly StubInvitationService _service = new();
    private readonly GroupSettingsViewModel _viewModel;

    public GroupSettingsViewModelTests() => _viewModel = new GroupSettingsViewModel(_service);

    [Fact]
    public async Task OwnersChoice_IsSavedAtOnce()
    {
        await OpenAsync(GroupRole.Owner);
        Assert.True(_viewModel.IsOwner);
        Assert.False(_viewModel.MembersMayInvite);

        _viewModel.MembersMayInvite = true;

        Assert.Equal(new GroupSettings(AppInvitePolicy.AllMembers), _service.Settings);
        Assert.False(_viewModel.HasError);
    }

    [Fact]
    public async Task UnsavedChoice_GoesBack()
    {
        await OpenAsync(GroupRole.Owner);
        _service.Failure = new HttpRequestException();
        _viewModel.MembersMayInvite = true;
        Assert.False(_viewModel.MembersMayInvite);
        Assert.Equal("Your choice couldn't be saved. Try again when you're online.", _viewModel.ErrorText);

        _service.Failure = null;
        _service.CanSaveSettings = false;
        _viewModel.MembersMayInvite = true;
        Assert.False(_viewModel.MembersMayInvite);
        Assert.Equal("Only the group's owner can change this.", _viewModel.ErrorText);
    }

    [Fact]
    public async Task SomebodyElse_OnlyReads()
    {
        await OpenAsync(GroupRole.Member);
        Assert.False(_viewModel.IsOwner);
        Assert.Equal("Only the owner can offer this group when they invite somebody.", _viewModel.PolicyText);

        _service.Settings = null;
        await _viewModel.RetryCommand.ExecuteAsync(null);
        Assert.Equal(InvitationsState.Unusable, _viewModel.State);
    }

    private Task OpenAsync(GroupRole role) => _viewModel.OpenAsync(new GroupDetails(Guid.NewGuid(), "Weekend Crew", role, []));
}
