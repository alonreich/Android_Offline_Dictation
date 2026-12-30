using OfflineDictation.Core;

namespace OfflineDictation.Tests;

/// <summary>A transcript belongs to one chat, and goes away when the user leaves it.</summary>
public class NoteHomeTests
{
    private const string Chat = "com.whatsapp", Own = "own";
    private static readonly FrontWindow Here = new(7, true, Chat), OtherChat = new(8, true, Chat), Notifications = new(3, false, null), OtherApp = new(9, true, "launcher");

    private static NoteHome Tapped()
    {
        var home = new NoteHome(Own);
        home.Start(7, Chat);
        return home;
    }

    [Fact]
    public void StaysInItsChat()
    {
        Assert.False(Tapped().Left(Here, 10_000));
        Assert.False(Tapped().Left(null, 10_000));
    }

    [Fact]
    public void LeavesWithTheChat()
    {
        foreach (var other in new[] { OtherChat, Notifications, OtherApp }) Assert.True(Tapped().Left(other, 10_000));
    }

    [Fact]
    public void TurningThePhoneKeepsIt()
    {
        var home = Tapped();
        home.Turned(10_000);
        Assert.False(home.Left(Here, 10_100));
        Assert.False(home.Left(OtherChat, 10_500));
        // The new window is its home now.
        Assert.False(home.Left(OtherChat, 60_000));
        Assert.True(home.Left(Here, 60_000));
    }

    [Fact]
    public void TurningThePhoneDoesNotHideThatTheUserLeft()
    {
        var home = Tapped();
        home.Turned(10_000);
        Assert.True(home.Left(Notifications, 10_100));
        Assert.True(home.Left(OtherApp, 10_100));
        Assert.True(home.Left(OtherChat, 10_000 + NoteHome.TurnMs));
    }

    [Fact]
    public void ASharedOneBelongsToTheAppItCameFrom()
    {
        var home = Tapped();
        home.StartAnywhere();
        Assert.False(home.Left(new(5, true, Own), 10_000));
        Assert.False(home.Left(OtherChat, 10_100));
        Assert.False(home.Left(OtherChat, 10_200));
        Assert.True(home.Left(OtherApp, 10_300));
    }

    [Fact]
    public void ASharedOneAlsoGivesWayToTheNotifications()
    {
        var home = new NoteHome(Own);
        Assert.True(home.Left(Notifications, 10_000));
    }
}
