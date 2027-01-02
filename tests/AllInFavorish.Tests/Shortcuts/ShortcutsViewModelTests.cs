using AllInFavorish.Contracts.Shortcuts;
using AllInFavorish.Core.Shortcuts;

namespace AllInFavorish.Tests.Shortcuts;

public sealed class ShortcutsViewModelTests : IDisposable
{
    private readonly StubShortcutService _service = new();
    private readonly ShortcutsViewModel _viewModel;

    public ShortcutsViewModelTests()
    {
        _viewModel = new ShortcutsViewModel(_service);
        _viewModel.Open(StubShortcutService.GroupId, "Hikers");
    }

    public void Dispose() => _viewModel.Dispose();

    [Fact]
    public async Task Opening_ShowsWhoChoseWhatAndTheOwnShortcuts()
    {
        var id = Guid.NewGuid();
        _service.Saved[id] = new("Board games", [StubShortcutService.Dee.MembershipId, StubShortcutService.Taylor.MembershipId]);

        await _viewModel.ActivateAsync();

        Assert.Equal([new("Guys", "Sam", null), new("Girls", "Rae", null)], _viewModel.ReadyMade);
        Assert.Equal([new("Board games", "Dee, Taylor (you)", id)], _viewModel.Own);
        Assert.False(_viewModel.HasNoOwn);
        Assert.Equal("You're in neither", _viewModel.ChoiceText);
    }

    [Fact]
    public async Task Choosing_CorrectingAndTakingBack_MovesOnlyThisPerson()
    {
        await _viewModel.ActivateAsync();

        await _viewModel.ChooseCommand.ExecuteAsync(ShortcutChoice.Girls);
        Assert.Equal(["Sam", "Rae, Taylor (you)"], _viewModel.ReadyMade.Select(item => item.PeopleText));
        Assert.True(_viewModel.IsGirls);

        await _viewModel.ChooseCommand.ExecuteAsync(ShortcutChoice.Guys);
        Assert.Equal(["Sam, Taylor (you)", "Rae"], _viewModel.ReadyMade.Select(item => item.PeopleText));

        await _viewModel.ChooseCommand.ExecuteAsync(ShortcutChoice.None);
        Assert.Equal(["Sam", "Rae"], _viewModel.ReadyMade.Select(item => item.PeopleText));
        Assert.True(_viewModel.IsNeither);
    }

    [Fact]
    public async Task ChoiceThatCannotBeSaved_StaysAsItWas()
    {
        await _viewModel.ActivateAsync();
        _service.Failure = new HttpRequestException();

        await _viewModel.ChooseCommand.ExecuteAsync(ShortcutChoice.Guys);

        Assert.True(_viewModel.IsNeither);
        Assert.True(_viewModel.HasError);
    }

    [Fact]
    public async Task EmptyShortcuts_SaySo()
    {
        _service.Choices.Clear();
        _service.Saved[Guid.NewGuid()] = new("Board games", [Guid.NewGuid()]);

        await _viewModel.ActivateAsync();

        Assert.All(_viewModel.ReadyMade, item => Assert.Equal("Nobody has chosen this yet", item.PeopleText));
        Assert.Equal("Nobody in it is still in the group", Assert.Single(_viewModel.Own).PeopleText);
    }

    [Fact]
    public async Task OfflineRemovedOrSignedOut_HidesEverything()
    {
        await _viewModel.ActivateAsync();

        _service.Failure = new HttpRequestException();
        await _viewModel.ActivateAsync();
        Assert.Equal(ShortcutsState.Unavailable, _viewModel.State);
        Assert.Empty(_viewModel.ReadyMade);

        _service.Failure = null;
        await _viewModel.RetryCommand.ExecuteAsync(null);
        Assert.True(_viewModel.IsReady);

        _service.IsMember = false;
        await _viewModel.ActivateAsync();
        Assert.Equal(ShortcutsState.NotAMember, _viewModel.State);
        Assert.Empty(_viewModel.ReadyMade);

        _service.IsSignedIn = false;
        await _viewModel.ActivateAsync();
        Assert.Equal(ShortcutsState.SignedOut, _viewModel.State);
    }
}
