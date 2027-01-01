using AllInFavorish.Core.Shortcuts;

namespace AllInFavorish.Tests.Shortcuts;

public sealed class ShortcutViewModelTests
{
    private readonly StubShortcutService _service = new();
    private readonly ShortcutViewModel _viewModel;

    public ShortcutViewModelTests() => _viewModel = new ShortcutViewModel(_service);

    private IEnumerable<string> Chosen => _viewModel.People.Where(person => person.IsChosen).Select(person => person.Name);

    [Fact]
    public async Task NewShortcut_StartsFromAReadyMadeOneAndKeepsManualChanges()
    {
        await OpenAsync(null);
        Assert.Empty(Chosen);
        Assert.False(_viewModel.CanDelete);

        _viewModel.AddGuysCommand.Execute(null);
        Person("Dee").IsChosen = true;
        _viewModel.AddGirlsCommand.Execute(null);
        Person("Sam").IsChosen = false;
        _viewModel.Name = "  Board games ";
        await _viewModel.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(_service.Saved).Value;
        Assert.Equal("Board games", saved.Name);
        Assert.Equal([StubShortcutService.Dee.MembershipId, StubShortcutService.Rae.MembershipId], saved.MembershipIds);
        Assert.True(_viewModel.IsDone);
    }

    [Fact]
    public async Task ExistingShortcut_CanBeRenamedAndDeleted()
    {
        var id = Guid.NewGuid();
        _service.Saved[id] = new("Board games", [StubShortcutService.Rae.MembershipId]);
        await OpenAsync(id);
        Assert.Equal("Board games", _viewModel.Name);
        Assert.Equal(["Rae"], Chosen);

        _viewModel.Name = "Game night";
        await _viewModel.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Game night", Assert.Single(_service.Saved).Value.Name);

        await _viewModel.DeleteCommand.ExecuteAsync(null);
        Assert.Empty(_service.Saved);
    }

    [Theory]
    [InlineData("  ", true, "Give your shortcut a name.")]
    [InlineData("guys", true, "You already have a shortcut named “guys”.")]
    [InlineData("BOARD GAMES", true, "You already have a shortcut named “BOARD GAMES”.")]
    [InlineData("Game night", false, "Choose at least one person.")]
    public async Task IncompleteForm_IsNotSent(string name, bool withPeople, string message)
    {
        _service.Saved[Guid.NewGuid()] = new("Board games", [StubShortcutService.Rae.MembershipId]);
        await OpenAsync(null);
        Person("Dee").IsChosen = withPeople;
        _viewModel.Name = name;

        await _viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(message, _viewModel.ErrorText);
        Assert.Empty(_service.SaveAttempts);
    }

    [Fact]
    public async Task RepeatedSave_IsTheSameShortcut()
    {
        await OpenAsync(null);
        _viewModel.AddEveryoneCommand.Execute(null);
        _viewModel.Name = "All of us";
        _service.Failure = new HttpRequestException();
        await _viewModel.SaveCommand.ExecuteAsync(null);
        Assert.False(_viewModel.IsDone);
        Assert.True(_viewModel.HasError);

        _service.Failure = null;
        await _viewModel.SaveCommand.ExecuteAsync(null);

        Assert.True(_viewModel.IsDone);
        Assert.Equal(2, _service.SaveAttempts.Count);
        Assert.Single(_service.SaveAttempts.Distinct());
    }

    [Fact]
    public async Task SomebodyWhoLeft_IsTakenOutBeforeTheNextSave()
    {
        await OpenAsync(null);
        _viewModel.AddEveryoneCommand.Execute(null);
        Person("Sam").IsChosen = false;
        _viewModel.Name = "Game night";
        _service.Members.Remove(StubShortcutService.Dee);

        await _viewModel.SaveCommand.ExecuteAsync(null);

        Assert.False(_viewModel.IsDone);
        Assert.Equal("Somebody has left the group. Check who is chosen, and save again.", _viewModel.ErrorText);
        Assert.Equal("Game night", _viewModel.Name);
        Assert.Equal(["Rae", "Taylor (you)"], Chosen);
    }

    [Fact]
    public async Task Offline_CanBeTriedAgain()
    {
        _service.Failure = new HttpRequestException();
        await OpenAsync(null);
        Assert.True(_viewModel.CanRetry);

        _service.Failure = null;
        await _viewModel.RetryCommand.ExecuteAsync(null);

        Assert.True(_viewModel.IsReady);
        Assert.Equal(4, _viewModel.People.Count);
    }

    private Task OpenAsync(Guid? shortcutId) => _viewModel.OpenAsync(StubShortcutService.GroupId, shortcutId);

    private PersonChoice Person(string name) => _viewModel.People.Single(person => person.Name == name);
}
