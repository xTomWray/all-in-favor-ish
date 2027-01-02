using AllInFavorish.Api.Friends;
using AllInFavorish.Api.Groups;
using AllInFavorish.Api.Identity;
using AllInFavorish.Contracts.Friends;
using Microsoft.Extensions.DependencyInjection;

namespace AllInFavorish.Api.Tests.Friends;

/// <summary>The rules for friendships on a real DynamoDB Local. Each test invents its own people.</summary>
public sealed class FriendStoreTests(LocalServer server)
{
    private readonly Caller _taylor = Invent("Taylor");
    private readonly Caller _jules = Invent("Jules");
    private readonly Caller _morgan = Invent("Morgan Reed");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private FriendStore Store => server.Services.GetRequiredService<FriendStore>();

    [Fact]
    public async Task Connect_MakesOneFriendshipForBothWithoutAGroup()
    {
        var friendship = await ConnectAsync(_taylor, _jules);

        Assert.Equal([new FriendSummary(friendship, "Jules")], await Store.ListAsync(_taylor, Token));
        Assert.Equal([new FriendSummary(friendship, "Taylor")], await Store.ListAsync(_jules, Token));
        Assert.Empty(await server.Services.GetRequiredService<GroupStore>().ListAsync(_taylor, Token));
    }

    [Fact]
    public async Task Connect_AgainFromEitherSideOrAtTheSameMoment_KeepsTheOneFriendship()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(number =>
            number % 2 == 0 ? ConnectAsync(_taylor, _jules) : ConnectAsync(_jules, _taylor)));

        Assert.Single(results.Distinct());
        Assert.Equal(results[0], await ConnectAsync(_jules, _taylor));
        Assert.Single(await Store.ListAsync(_taylor, Token));
    }

    [Fact]
    public async Task Connect_WithOneself_IsAMistake() =>
        await Assert.ThrowsAsync<ArgumentException>(() => Store.ConnectAsync(_taylor, _taylor, Token));

    [Fact]
    public async Task Remove_EndsTheFriendshipForBothAndCanBeRepeated()
    {
        var friendship = await ConnectAsync(_taylor, _jules);

        await Store.RemoveAsync(_jules, friendship, Token);
        await Store.RemoveAsync(_jules, friendship, Token);

        Assert.Empty(await Store.ListAsync(_taylor, Token));
        Assert.Empty(await Store.ListAsync(_jules, Token));
    }

    [Fact]
    public async Task Remove_LateRetry_KeepsAFriendshipThatStartedAgain()
    {
        var first = await ConnectAsync(_taylor, _jules);
        await Store.RemoveAsync(_taylor, first, Token);
        var second = await ConnectAsync(_taylor, _jules);

        await Store.RemoveAsync(_taylor, first, Token);

        Assert.NotEqual(first, second);
        Assert.Equal(second, Assert.Single(await Store.ListAsync(_jules, Token)).FriendshipId);
    }

    [Fact]
    public async Task Remove_WithAFriendshipOfOthers_ChangesNothing()
    {
        var friendship = await ConnectAsync(_taylor, _jules);

        await Store.RemoveAsync(_morgan, friendship, Token);

        Assert.Single(await Store.ListAsync(_taylor, Token));
    }

    [Fact]
    public async Task Browse_AfterTheFriendshipEnded_ShowsNobody()
    {
        var (friendship, person) = await FindMorganAsync();

        await Store.RemoveAsync(_jules, friendship, Token);

        Assert.Null(await Store.BrowseAsync(_taylor, friendship, string.Empty, Token));
        Assert.Null(await Store.SelectAsync(_taylor, friendship, person, Token));
        Assert.False(await Store.BlockAsync(_taylor, person, friendship, Token));
    }

    [Fact]
    public async Task Browse_WithAFriendshipOfOthers_ShowsNobody()
    {
        var (friendship, person) = await FindMorganAsync();
        var stranger = Invent("Stranger");

        Assert.Null(await Store.BrowseAsync(stranger, friendship, string.Empty, Token));
        Assert.Null(await Store.SelectAsync(stranger, friendship, person, Token));

        // The identifier of the friendship between Jules and Morgan is in Taylor's list, and opens nothing either.
        Assert.Null(await Store.BrowseAsync(_taylor, person, string.Empty, Token));
    }

    [Fact]
    public async Task OptOutAfterTheListWasShown_HidesThePersonEverywhere()
    {
        var (friendship, person) = await FindMorganAsync();

        await Store.SaveSettingsAsync(_morgan, new FriendSettings(ShowInFriendsLists: false, ShareFriendsList: true), Token);

        await AssertHiddenAsync(friendship, person);
        Assert.Contains(await Store.ListAsync(_jules, Token), friend => friend.DisplayName == "Morgan Reed");

        await Store.SaveSettingsAsync(_morgan, new FriendSettings(ShowInFriendsLists: true, ShareFriendsList: true), Token);
        Assert.NotNull(await Store.SelectAsync(_taylor, friendship, person, Token));
    }

    [Fact]
    public async Task PrivateList_AfterItWasShown_HidesEverybodyInIt()
    {
        var (friendship, person) = await FindMorganAsync();
        Assert.Equal(1, (await Store.FindAsync(_taylor, friendship, Token))!.FriendCount);

        await Store.SaveSettingsAsync(_jules, new FriendSettings(ShowInFriendsLists: true, ShareFriendsList: false), Token);

        Assert.Null((await Store.FindAsync(_taylor, friendship, Token))!.FriendCount);
        Assert.False((await Store.BrowseAsync(_taylor, friendship, string.Empty, Token))!.IsShared);
        await AssertHiddenAsync(friendship, person);
    }

    [Fact]
    public async Task OptOut_IsOffAtFirstAndStaysSaved()
    {
        Assert.True((await Store.ReadSettingsAsync(_taylor, Token)).ShowInFriendsLists);

        await Store.SaveSettingsAsync(_taylor, new FriendSettings(ShowInFriendsLists: false, ShareFriendsList: true), Token);

        Assert.False((await Store.ReadSettingsAsync(_taylor, Token)).ShowInFriendsLists);
        Assert.True((await Store.ReadSettingsAsync(_jules, Token)).ShowInFriendsLists);
    }

    [Fact]
    public async Task BlockFromAList_HidesBothPeopleFromEachOther()
    {
        var (friendship, person) = await FindMorganAsync();
        var morgansView = Assert.Single(await Store.ListAsync(_morgan, Token)).FriendshipId;
        Assert.Single((await Store.BrowseAsync(_morgan, morgansView, string.Empty, Token))!.People);

        Assert.True(await Store.BlockAsync(_taylor, person, friendship, Token));

        await AssertHiddenAsync(friendship, person);
        Assert.Empty((await Store.BrowseAsync(_morgan, morgansView, string.Empty, Token))!.People);
        Assert.Empty(await Store.ListBlocksAsync(_morgan, Token));
        Assert.Equal([new BlockedPerson(person, "Morgan Reed")], await Store.ListBlocksAsync(_taylor, Token));
        Assert.Equal(2, (await Store.ListAsync(_jules, Token)).Count);
    }

    [Fact]
    public async Task BlockOfAFriend_EndsTheFriendshipAndPreventsANewOne()
    {
        var friendship = await ConnectAsync(_taylor, _jules);

        Assert.True(await Store.BlockAsync(_taylor, friendship, throughFriendshipId: null, Token));
        Assert.True(await Store.BlockAsync(_taylor, friendship, throughFriendshipId: null, Token));

        Assert.Empty(await Store.ListAsync(_taylor, Token));
        Assert.Empty(await Store.ListAsync(_jules, Token));
        Assert.IsType<ConnectResult.Blocked>(await Store.ConnectAsync(_jules, _taylor, Token));
        Assert.IsType<ConnectResult.Blocked>(await Store.ConnectAsync(_taylor, _jules, Token));
    }

    [Fact]
    public async Task Unblock_AllowsANewFriendshipButDoesNotRestoreTheOldOne()
    {
        var friendship = await ConnectAsync(_taylor, _jules);
        await Store.BlockAsync(_taylor, friendship, throughFriendshipId: null, Token);

        // Only the person who made the block can lift it.
        await Store.UnblockAsync(_jules, friendship, Token);
        Assert.Single(await Store.ListBlocksAsync(_taylor, Token));

        await Store.UnblockAsync(_taylor, friendship, Token);
        await Store.UnblockAsync(_taylor, friendship, Token);

        Assert.Empty(await Store.ListBlocksAsync(_taylor, Token));
        Assert.Empty(await Store.ListAsync(_taylor, Token));
        Assert.NotEqual(friendship, await ConnectAsync(_taylor, _jules));
    }

    [Fact]
    public async Task BlockWhileConnecting_NeverLeavesBoth()
    {
        for (var round = 0; round < 5; round++)
        {
            var (one, other) = (Invent("One"), Invent("Other"));
            var first = await ConnectAsync(one, other);

            await Task.WhenAll(
                Store.ConnectAsync(other, one, Token),
                Store.BlockAsync(one, first, throughFriendshipId: null, Token),
                Store.ConnectAsync(one, other, Token));

            Assert.Single(await Store.ListBlocksAsync(one, Token));
            Assert.Empty(await Store.ListAsync(one, Token));
            Assert.Empty(await Store.ListAsync(other, Token));
        }
    }

    [Fact]
    public async Task LongList_IsCompleteAndSorted()
    {
        // More people than one batch of reads can check.
        var friendship = await ConnectAsync(_taylor, _jules);
        var people = Enumerable.Range(100, 45).Select(number => Invent($"Person {number}")).ToList();
        foreach (var person in people)
        {
            await ConnectAsync(_jules, person);
        }

        await Store.SaveSettingsAsync(people[^1], new FriendSettings(ShowInFriendsLists: false, ShareFriendsList: true), Token);

        Assert.Equal(
            people.SkipLast(1).Select(person => person.DisplayName),
            (await Store.BrowseAsync(_taylor, friendship, string.Empty, Token))!.People.Select(person => person.DisplayName));
    }

    private static Caller Invent(string name) => new($"test-{Guid.NewGuid():N}", name);

    private async Task<Guid> ConnectAsync(Caller sender, Caller recipient) =>
        Assert.IsType<ConnectResult.Friends>(await Store.ConnectAsync(sender, recipient, Token)).FriendshipId;

    // Taylor finds Morgan in Jules's list.
    private async Task<(Guid Friendship, Guid Person)> FindMorganAsync()
    {
        var friendship = await ConnectAsync(_taylor, _jules);
        await ConnectAsync(_jules, _morgan);
        var person = Assert.Single((await Store.BrowseAsync(_taylor, friendship, string.Empty, Token))!.People);
        Assert.Equal("Morgan Reed", person.DisplayName);
        return (friendship, person.PersonId);
    }

    private async Task AssertHiddenAsync(Guid friendship, Guid person)
    {
        Assert.Empty((await Store.BrowseAsync(_taylor, friendship, string.Empty, Token))!.People);
        Assert.Empty((await Store.BrowseAsync(_taylor, friendship, "Morgan", Token))!.People);
        Assert.Null(await Store.SelectAsync(_taylor, friendship, person, Token));
    }
}
