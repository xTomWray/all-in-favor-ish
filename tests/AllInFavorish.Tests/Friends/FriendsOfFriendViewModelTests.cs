using AllInFavorish.Core.Friends;

namespace AllInFavorish.Tests.Friends;

public sealed class FriendsOfFriendViewModelTests : IDisposable
{
    private readonly StubFriendService _service = new();
    private readonly FriendsOfFriendViewModel _viewModel;

    public FriendsOfFriendViewModelTests()
    {
        _viewModel = new FriendsOfFriendViewModel(_service, new NoWaiting());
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
        Assert.False(_viewModel.CanSearch);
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
    public async Task PrivateList_SaysSoAndHasNoSearch()
    {
        _service.IsListShared = false;

        await _viewModel.ActivateAsync();

        Assert.Empty(_viewModel.People);
        Assert.Equal("Jules Park keeps this list private", _viewModel.StateText);
        Assert.False(_viewModel.CanSearch);
        Assert.False(_viewModel.CanRetry);
    }

    [Fact]
    public async Task ServerThatNeverAnswers_EndsInAnErrorWithTryAgain()
    {
        // HttpClient ends a request that takes too long like this.
        _service.Failure = new TaskCanceledException();

        await _viewModel.ActivateAsync();

        Assert.Equal(FriendsState.Unavailable, _viewModel.State);
        Assert.True(_viewModel.CanRetry);
    }

    [Fact]
    public async Task BlockedPerson_LeavesTheList()
    {
        await _viewModel.ActivateAsync();

        await _viewModel.BlockPersonCommand.ExecuteAsync(_viewModel.People[0]);

        Assert.Equal("Morgan Reed", Assert.Single(_viewModel.People).DisplayName);
        Assert.Null(_viewModel.ErrorText);
    }

    [Fact]
    public async Task Block_Offline_SaysSo()
    {
        await _viewModel.ActivateAsync();
        _service.Failure = new HttpRequestException();

        await _viewModel.BlockPersonCommand.ExecuteAsync(_viewModel.People[0]);

        Assert.Contains("Ari Finch", _viewModel.ErrorText, StringComparison.Ordinal);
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
