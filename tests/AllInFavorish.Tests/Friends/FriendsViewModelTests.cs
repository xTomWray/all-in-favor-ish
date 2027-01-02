using AllInFavorish.Contracts.Friends;
using AllInFavorish.Core.Friends;

namespace AllInFavorish.Tests.Friends;

public sealed class FriendsViewModelTests : IDisposable
{
    private static readonly BlockedPerson Kim = new(Guid.NewGuid(), "Kim");

    private readonly StubFriendService _service = new();
    private readonly FriendsViewModel _viewModel;

    public FriendsViewModelTests() => _viewModel = new FriendsViewModel(_service);

    public void Dispose() => _viewModel.Dispose();

    [Fact]
    public async Task Opening_ShowsFriendsBlocksAndTheChoiceWithoutSavingIt()
    {
        _service.Blocked.Add(Kim);

        await _viewModel.ActivateAsync();

        Assert.Equal(FriendsState.Ready, _viewModel.State);
        Assert.Equal([StubFriendService.Jules], _viewModel.Friends);
        Assert.Equal([Kim], _viewModel.Blocked);
        Assert.True(_viewModel.IsListed);
        Assert.Empty(_service.Saves);
    }

    [Fact]
    public async Task Offline_HidesAnOldListUntilTheServiceAnswers()
    {
        await _viewModel.ActivateAsync();
        _service.Failure = new HttpRequestException();

        await _viewModel.ActivateAsync();

        Assert.Empty(_viewModel.Friends);
        Assert.Equal(FriendsState.Unavailable, _viewModel.State);
        Assert.False(_viewModel.CanChoose);

        _service.Failure = null;
        await _viewModel.RetryCommand.ExecuteAsync(null);
        Assert.Single(_viewModel.Friends);
    }

    [Fact]
    public async Task SignedOut_ShowsNobody()
    {
        await _viewModel.ActivateAsync();
        _service.IsSignedIn = false;

        await _viewModel.ActivateAsync();

        Assert.Equal(FriendsState.SignedOut, _viewModel.State);
        Assert.Empty(_viewModel.Friends);
    }

    [Fact]
    public async Task OptOut_IsSavedAtOnce()
    {
        await _viewModel.ActivateAsync();

        _viewModel.IsListed = false;

        Assert.False(_service.Settings.ShowInFriendsLists);
        Assert.Null(_viewModel.ErrorText);
    }

    [Fact]
    public async Task PrivateFriendsList_IsSavedWithoutChangingTheOtherChoice()
    {
        await _viewModel.ActivateAsync();

        _viewModel.SharesList = false;

        Assert.Equal(new FriendSettings(ShowInFriendsLists: true, ShareFriendsList: false), _service.Settings);
        Assert.Single(_service.Saves);
    }

    [Fact]
    public async Task OptOut_ThatCannotBeSaved_GoesBackAndSaysSo()
    {
        await _viewModel.ActivateAsync();
        _service.Failure = new HttpRequestException();

        _viewModel.IsListed = false;

        Assert.True(_viewModel.IsListed);
        Assert.True(_viewModel.HasError);
        Assert.Single(_service.Saves);
    }

    [Fact]
    public async Task QuickTaps_AreSavedOneAfterAnotherAndTheLastOneWins()
    {
        await _viewModel.ActivateAsync();
        var gate = new TaskCompletionSource();
        _service.SaveGate = gate.Task;

        _viewModel.IsListed = false;
        _viewModel.IsListed = true;
        Assert.Equal([new(ShowInFriendsLists: false, ShareFriendsList: true)], _service.Saves);
        gate.SetResult();

        Assert.Equal([false, true], _service.Saves.Select(saved => saved.ShowInFriendsLists));
        Assert.True(_service.Settings.ShowInFriendsLists);
        Assert.True(_viewModel.IsListed);
    }

    [Fact]
    public async Task Unblock_RemovesThePersonFromTheList()
    {
        _service.Blocked.Add(Kim);
        await _viewModel.ActivateAsync();

        await _viewModel.UnblockCommand.ExecuteAsync(Kim);

        Assert.Empty(_viewModel.Blocked);
        Assert.False(_viewModel.HasBlocked);
    }

    [Fact]
    public async Task Unblock_Offline_KeepsThePersonAndSaysSo()
    {
        _service.Blocked.Add(Kim);
        await _viewModel.ActivateAsync();
        _service.Failure = new HttpRequestException();

        await _viewModel.UnblockCommand.ExecuteAsync(Kim);

        Assert.Equal([Kim], _viewModel.Blocked);
        Assert.Contains("Kim", _viewModel.ErrorText, StringComparison.Ordinal);
    }
}
