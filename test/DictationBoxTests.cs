using OfflineDictation.Core;

namespace OfflineDictation.Tests.Regression;

public class DictationBoxTests
{
    [Fact] // Issue 3: the microphone stayed on after leaving the app.
    public void LeavingTheAppPausesKeepsTheTextAndWaitsForResume()
    {
        var phone = new FakeDictationPhone();
        using var box = phone.Said();
        box.AppInFront("chat");
        box.AppInFront(null);
        box.AppInFront("chat");
        Assert.True(box.State.Listening);
        box.AppInFront("launcher");
        Assert.Equal((false, 0, "First"), (box.State.Listening, phone.Mics, box.State.Text));
        box.AppInFront("chat");
        Assert.False(box.State.Listening);
        box.TogglePause();
        Assert.True(box.State.Listening);
        phone.Speak([1]);
        phone.Until(() => box.State.Text == "First second");
    }

    [Fact]
    public void ResumeInAnotherAppListensThereUntilThatOneIsLeftToo()
    {
        var phone = new FakeDictationPhone();
        using var box = phone.Said();
        box.AppInFront("chat");
        box.AppInFront("notes");
        box.TogglePause();
        box.AppInFront("notes");
        Assert.True(box.State.Listening);
        box.AppInFront("chat");
        Assert.False(box.State.Listening);
    }

    [Fact] // Issue 4: a second Clear lost the first text.
    public void UndoBringsBackEveryClearedText()
    {
        var d = new Draft();
        d.Commit("first text");
        d.Clear();
        d.Commit("second text");
        d.Clear();
        Assert.True(d.Undo());
        Assert.Equal("Second text", d.Render());
        Assert.True(d.CanUndo);
        Assert.True(d.Undo());
        Assert.Equal("First text second text", d.Render());
        Assert.False(d.Undo());
    }

    [Fact] // Issue 6: the box hid the field it asked for. Its text must survive being put aside.
    public void ComingBackFromChoosingAFieldKeepsTheTextAndTheMicrophoneOff()
    {
        var phone = new FakeDictationPhone { Result = InsertResult.NoField };
        using var box = phone.Said();
        box.Insert();
        phone.Until(() => box.State.CanCopy);
        box.BackFromField();
        Assert.Equal(("First", "Paused", true, 0), (box.State.Text, box.State.Status, box.State.CanInsert, phone.Mics));
    }

    [Fact] // Issue 17: a copied text still asked before closing.
    public void ACopiedTextClosesAtOnceButANewerOneAsks()
    {
        var phone = new FakeDictationPhone();
        bool closed = false;
        using var box = phone.Said();
        box.Closed += () => closed = true;
        box.Copied();
        phone.Speak([1]);
        phone.Until(() => box.State.Text == "First second");
        box.Close();
        Assert.Equal((false, BoxAction.Close), (closed, box.State.Confirming));

        using var other = phone.Said();
        bool otherClosed = false;
        other.Closed += () => otherClosed = true;
        other.Copied();
        other.Close();
        Assert.True(otherClosed);
    }

    [Theory] // Issue 21: the side can be chosen without dragging, and holds when the phone is turned.
    [InlineData(1220), InlineData(2712)]
    public void TheBubbleSideHoldsInBothDirections(int width)
    {
        Assert.Equal(24, BubbleSide.X(BubbleSide.LeftEdge, width, 168, 24));
        Assert.True(BubbleSide.IsLeft(BubbleSide.LeftEdge, width, 168));
        Assert.Equal(width - 168 - 24, BubbleSide.X(24, width, 168, 24));
        Assert.False(BubbleSide.IsLeft(24, width, 168));
        Assert.Equal(0, BubbleSide.X(width * 2, width, 168, 24));
    }
}
