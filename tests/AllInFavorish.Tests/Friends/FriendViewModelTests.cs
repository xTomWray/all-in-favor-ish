using AllInFavorish.Core.Friends;

namespace AllInFavorish.Tests.Friends;

public sealed class FriendViewModelTests : IDisposable
{
    private readonly StubFriendService _service = new();
    private readonly FriendViewModel _viewModel;

    public FriendViewModelTests()
    {
        _viewModel = new FriendViewModel(_service, new NoWaiting());
        _viewModel.Open(StubFriendService.Jules);
    }

    public void Dispose() => _viewModel.Dispose();

    [Fact]
    public async Task Opening_ShowsWhomTheFriendKnows()
    {
        await _viewModel.ActivateAsync();

        Assert.Equal("Jules Park", _viewModel.Name);
        Assert.Equal(_service.People, _viewModel.People);
        Assert.Equal(FriendsState.Ready, _viewModel.State);
    }

    [Fact]
    public async Task Search_ShowsMatchesAndSaysWhenThereAreNone()
    {
        await _viewModel.ActivateAsync();

        await SearchAsync(" morgan ");
        Assert.Equal("Morgan Reed", Assert.Single(_viewModel.People).DisplayName);

        await SearchAsync("robin");
        Assert.Empty(_viewModel.People);
        Assert.Equal("Nobody called “robin”", _viewModel.StateText);
    }

    [Fact]
    public async Task OlderSearch_ThatAnswersLast_IsIgnored()
    {
        await _viewModel.ActivateAsync();
        var late = new TaskCompletionSource();
        _service.Gates["ari"] = late.Task;

        await SearchAsync("ari");
        await SearchAsync("morgan");
        late.SetResult();
        await Task.Yield();

        Assert.Equal("Morgan Reed", Assert.Single(_viewModel.People).DisplayName);
    }

    [Fact]
    public async Task EndedFriendship_ShowsNobody()
    {
        await _viewModel.ActivateAsync();
        _service.Friends.Clear();

        await _viewModel.ActivateAsync();

        Assert.Empty(_viewModel.People);
        Assert.Equal(FriendsState.Ended, _viewModel.State);
        Assert.False(_viewModel.IsFriend);
    }

    [Fact]
    public async Task Offline_HidesAnOldList()
    {
        await _viewModel.ActivateAsync();
        _service.Failure = new HttpRequestException();

        await _viewModel.ActivateAsync();

        Assert.Empty(_viewModel.People);
        Assert.True(_viewModel.CanRetry);
    }

    [Fact]
    public async Task Remove_ClosesTheScreen()
    {
        await _viewModel.ActivateAsync();

        await _viewModel.RemoveCommand.ExecuteAsync(null);

        Assert.True(_viewModel.IsDone);
        Assert.Empty(_service.Friends);
    }

    [Fact]
    public async Task Remove_Offline_StaysAndSaysSo()
    {
        await _viewModel.ActivateAsync();
        _service.Failure = new HttpRequestException();

        await _viewModel.RemoveCommand.ExecuteAsync(null);

        Assert.False(_viewModel.IsDone);
        Assert.Contains("Jules Park", _viewModel.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BlockOfAnEndedFriendship_DoesNotClaimThatItWorked()
    {
        await _viewModel.ActivateAsync();
        _service.Friends.Clear();

        await _viewModel.BlockCommand.ExecuteAsync(null);

        Assert.False(_viewModel.IsDone);
        Assert.Equal(FriendsState.Ended, _viewModel.State);
    }

    [Fact]
    public async Task BlockedPerson_LeavesTheList()
    {
        await _viewModel.ActivateAsync();

        await _viewModel.BlockPersonCommand.ExecuteAsync(_viewModel.People[0]);

        Assert.Equal("Morgan Reed", Assert.Single(_viewModel.People).DisplayName);
        Assert.False(_viewModel.IsDone);
    }

    // The search starts by itself. This waits until the service was asked.
    private async Task SearchAsync(string text)
    {
        var before = _service.Searches.Count;
        _viewModel.Search = text;
        for (var turn = 0; turn < 500 && _service.Searches.Count == before; turn++)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        Assert.Equal(text.Trim(), _service.Searches[^1]);
        await Task.Delay(1, TestContext.Current.CancellationToken);
    }

    private sealed class NoWaiting : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            System.CreateTimer(callback, state, TimeSpan.Zero, period);
    }
}
