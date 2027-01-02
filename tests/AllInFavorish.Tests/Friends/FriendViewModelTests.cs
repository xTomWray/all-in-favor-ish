using System.Globalization;
using AllInFavorish.Core.Friends;
using AllInFavorish.Core.Rsvps;

namespace AllInFavorish.Tests.Friends;

public sealed class FriendViewModelTests : IDisposable
{
    private readonly StubFriendService _service = new();
    private readonly FriendViewModel _viewModel;

    public FriendViewModelTests()
    {
        _viewModel = new FriendViewModel(_service, _service, new NoonOnJanuary4());
        _viewModel.Open(StubFriendService.Jules);
    }

    public void Dispose() => _viewModel.Dispose();

    [Fact]
    public async Task Opening_ShowsTheProfileWithoutLoadingTheirFriends()
    {
        Assert.Equal("Jules Park", _viewModel.Name);

        await _viewModel.ActivateAsync();

        Assert.True(_viewModel.IsReady);
        Assert.Equal("face_11", _viewModel.Picture);
        Assert.Equal(_service.Groups, _viewModel.Groups);
        Assert.Equal("2 friends besides you", _viewModel.FriendCountText);
        Assert.True(_viewModel.CanBrowse);
        Assert.Empty(_service.Searches);
    }

    [Fact]
    public async Task Events_AreThoseFromTodayOnThatAreNotCancelled()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        _service.Events =
        [
            Event("Yesterday", 3, 20), Event("This morning", 4, 9), Event("Concert", 23, 20),
            Event("Cancelled", 24, 20) with { IsCancelled = true },
        ];

        await _viewModel.ActivateAsync();

        Assert.Equal(["This morning", "Concert"], _viewModel.Events.Select(item => item.Title));
        Assert.Equal("Concert, Sat, Jan 23, 20:00", _viewModel.Events[1].Summary);
        Assert.False(_viewModel.HasNoEvents);
    }

    [Fact]
    public async Task Events_ShowTheNextThreeUntilAskedForAll()
    {
        _service.Events =
        [
            Event("One", 5, 20), Event("Two", 6, 20), Event("Three", 7, 20), Event("Four", 8, 20), Event("Five", 9, 20),
        ];

        await _viewModel.ActivateAsync();

        Assert.Equal(["One", "Two", "Three"], _viewModel.Events.Select(item => item.Title));
        Assert.True(_viewModel.HasMoreEvents);
        Assert.Equal("Show all 5", _viewModel.AllEventsText);

        _viewModel.ShowAllEventsCommand.Execute(null);
        Assert.Equal(5, _viewModel.Events.Count);
        Assert.False(_viewModel.HasMoreEvents);

        // Coming back from an event doesn't fold the list again.
        await _viewModel.ActivateAsync();
        Assert.Equal(5, _viewModel.Events.Count);
        Assert.False(_viewModel.HasMoreEvents);
    }

    [Fact]
    public async Task Events_AreNotCalledEmptyWhenThePhoneCannotTell()
    {
        await _viewModel.ActivateAsync();
        Assert.True(_viewModel.HasNoEvents);

        _service.Events = null;
        await _viewModel.ActivateAsync();

        Assert.False(_viewModel.KnowsEvents);
        Assert.False(_viewModel.HasNoEvents);
    }

    [Fact]
    public async Task PrivateList_HidesTheNumberToo()
    {
        _service.IsListShared = false;

        await _viewModel.ActivateAsync();

        Assert.Equal("Jules Park keeps this list private", _viewModel.FriendCountText);
        Assert.False(_viewModel.CanBrowse);
    }

    [Fact]
    public async Task NothingShared_SaysSo()
    {
        _service.Groups.Clear();
        _service.People.Clear();

        await _viewModel.ActivateAsync();

        Assert.True(_viewModel.HasNoGroups);
        Assert.False(_viewModel.CanBrowse);
    }

    [Fact]
    public async Task EndedFriendship_HidesTheDetails()
    {
        await _viewModel.ActivateAsync();
        _service.Friends.Clear();

        await _viewModel.ActivateAsync();

        Assert.Equal(FriendsState.Ended, _viewModel.State);
        Assert.False(_viewModel.IsFriend);
        Assert.False(_viewModel.IsReady);
    }

    [Fact]
    public async Task Offline_HidesOldDetailsUntilTheServiceAnswers()
    {
        await _viewModel.ActivateAsync();
        _service.Failure = new HttpRequestException();

        await _viewModel.ActivateAsync();
        Assert.False(_viewModel.IsReady);
        Assert.True(_viewModel.CanRetry);

        _service.Failure = null;
        await _viewModel.RetryCommand.ExecuteAsync(null);
        Assert.True(_viewModel.IsReady);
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

    private static EventSnapshot Event(string title, int day, int hour) => new(
        Guid.NewGuid(), title, new DateTimeOffset(2027, 1, day, hour, 0, 0, TimeSpan.Zero), "Venue", "Sam Pike", 1, 1, false, 0, null, 0);

    private sealed class NoonOnJanuary4 : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => new(2027, 1, 4, 12, 0, 0, TimeSpan.Zero);
    }
}
