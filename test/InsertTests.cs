using OfflineDictation.Core;

namespace OfflineDictation.Tests.Regression;

public class InsertTests
{
    private const string Said = "The blue folder";

    [Fact] // Issue 1: the keyboard moved the cursor behind the next word, so the insert was not recognised and was written twice.
    public void TextThatArrivedIsRecognisedWhereverTheCursorEndsUp()
    {
        Assert.True(InsertRules.Arrived(new("", "World"), new(Said + " World", ""), Said + " "));
        Assert.True(InsertRules.Arrived(new("", "World"), new("", Said + "World"), Said));
        Assert.True(InsertRules.Arrived(new("", ""), new(Said, ""), Said));
        Assert.False(InsertRules.Arrived(new("", "World"), new("", "World"), Said));
        Assert.False(InsertRules.Arrived(new("", ""), null, Said));
    }

    [Fact]
    public void AnOldCopyOfTheSameTextIsNotTakenForTheNewOne()
    {
        var was = new Around(Said, "");
        Assert.False(InsertRules.Arrived(was, was, Said));
        Assert.True(InsertRules.Arrived(was, new(Said + " " + Said, ""), Said));
    }

    [Fact]
    public void ARetryFindsTheTextBehindTheCursorAndWritesNothingTwice()
    {
        Assert.Equal("", InsertRules.Missing(Said + "World", Said, Said));
        Assert.Equal(" there", InsertRules.Missing(Said + " World", Said, Said + " there"));
        // The field had one copy before the insert and still has one: nothing arrived.
        Assert.Equal(Said, InsertRules.Missing(Said, Said, Said, alreadyThere: 1));
        Assert.Equal("", InsertRules.Missing(Said + " " + Said, Said, Said, alreadyThere: 1));
    }

    [Fact] // Issue 2: two chats have message fields with the same id.
    public void AFieldWithTheSameIdInAnotherChatIsAskedAbout()
    {
        var chat = new TargetField("com.example.chat", 7, 1, Node: 100);
        Assert.Equal(InsertDecision.AskFieldChanged, InsertRules.Decide(chat, chat with { Node = 200 }, "x"));
        Assert.Equal(InsertDecision.AskFieldChanged, InsertRules.Decide(chat, chat with { Node = 0 }, "x"));
        Assert.Equal(InsertDecision.Insert, InsertRules.Decide(chat, chat, "x"));
    }

    [Theory] // Issue 5: "folderWorld".
    [InlineData("", "folder", "World", "folder ")]
    [InlineData("the", "blue", "folder", " blue ")]
    [InlineData("the ", "blue", " folder", "blue")]
    [InlineData("the", "folder", ".", " folder")]
    [InlineData("the", "folder", "\nNext", " folder")]
    [InlineData("שלום", "לך", "חבר", " לך ")]
    [InlineData("", "line\n", "Next", "line\n")]
    public void SpacesAreAddedOnBothSidesWhenNeeded(string before, string draft, string after, string expected) =>
        Assert.Equal(expected, InsertRules.Prepare(before, draft, after));
}
