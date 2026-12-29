using OfflineDictation.Core;

namespace OfflineDictation.Tests;

public class DraftTests
{
    private static string Say(params string[] pieces)
    {
        var d = new Draft();
        foreach (string p in pieces) d.Commit(p);
        return d.Render();
    }

    [Theory]
    [InlineData("שלום נקודה מה שלומך סימן שאלה", "שלום. מה שלומך?")]
    [InlineData("שלום, פסיק, מה נשמע.", "שלום, מה נשמע")]
    [InlineData("אחת שורה חדשה, שורה חדשה. שתיים", "אחת\n\nשתיים")]
    [InlineData("כן נקודה פסיק לא", "כן; לא")]
    [InlineData("רשימה נקודתיים חלב", "רשימה: חלב")]
    [InlineData("hello period new line how are you question mark", "Hello.\nHow are you?")]
    [InlineData("Hello, comma, world. Period.", "Hello, world.")]
    [InlineData("one press enter two enter three new row four", "One\nTwo\nThree\nFour")]
    [InlineData("wait semicolon stop exclamation mark", "Wait; stop!")]
    public void CommandsActAndAreNeverTyped(string spoken, string expected) => Assert.Equal(expected, Say(spoken));

    [Theory]
    [InlineData("אני בבית. מתי תגיע?", "אני בבית מתי תגיע")]
    [InlineData("I am home. The door is open!", "I am home the door is open")]
    [InlineData("I met him. John was there. I left.", "I met him John was there I left")]
    [InlineData("נפגש ב-8:30, עולה 3.5 שקל.", "נפגש ב-8:30 עולה 3.5 שקל")]
    [InlineData("צה\"ל וכו' וכו'.", "צה\"ל וכו' וכו'")]
    [InlineData("don't stop - now", "Don't stop now")]
    [InlineData("minus -5 and .5", "Minus -5 and .5")]
    public void ModelPunctuationIsRemovedButWordsAndNumbersStay(string spoken, string expected) => Assert.Equal(expected, Say(spoken));

    [Theory]
    [InlineData("אה אני אני אני אגיע בשעה שמונה וחצי", "אני אגיע בשעה שמונה וחצי")]
    [InlineData("um I I think the the door", "I think the door")]
    [InlineData("זה מאוד מאוד טוב לאט לאט", "זה מאוד מאוד טוב לאט לאט")]
    [InlineData("very very good no no", "Very very good no no")]
    [InlineData("אם תבוא", "אם תבוא")]
    public void TidyingIsLight(string spoken, string expected) => Assert.Equal(expected, Say(spoken));

    [Fact]
    public void CommandSplitAcrossPiecesStillWorks() => Assert.Equal("אחת\nשתיים", Say("אחת שורה", "חדשה שתיים"));

    [Fact]
    public void SwitchingLanguageAddsOneSpace() => Assert.Equal("תשלח לי את the file עכשיו", Say("תשלח לי את", "the file.", "עכשיו"));

    [Fact]
    public void UndoRestoresTheLastCommandThenTheOneBefore()
    {
        var d = new Draft();
        d.Commit("מה זה פסיק ומה זה נקודה");
        Assert.Equal("מה זה, ומה זה.", d.Render());
        Assert.True(d.Undo());
        Assert.Equal("מה זה, ומה זה נקודה", d.Render());
        Assert.True(d.Undo());
        Assert.Equal("מה זה פסיק ומה זה נקודה", d.Render());
        Assert.False(d.Undo());
    }

    [Fact]
    public void UndoSemicolonRestoresBothWords()
    {
        var d = new Draft();
        d.Commit("א נקודה פסיק ב");
        d.Undo();
        Assert.Equal("א נקודה פסיק ב", d.Render());
    }

    [Fact]
    public void UndoOfRepeatedCommandOnlyUndoesOne()
    {
        var d = new Draft();
        d.Commit("א שורה חדשה שורה חדשה");
        d.Undo();
        Assert.Equal("א\nשורה חדשה", d.Render());
    }

    [Fact]
    public void PartialIsReplacedNotAppended()
    {
        var d = new Draft();
        d.SetPartial("שלום");
        d.SetPartial("שלום לך נקודה");
        Assert.Equal("שלום לך.", d.Render());
        d.CommitPartial();
        d.SetPartial(null);
        Assert.Equal("שלום לך.", d.Render());
        d.Clear();
        Assert.True(d.IsEmpty);
        Assert.Equal("", d.Render());
    }

    [Fact]
    public void UsersOwnHebrewRecording() => Assert.Equal(
        "אני רוצה לראות גם מה קורה שאומרים\n\nהאם זה באמת מוסיף שתי שורות חדשות או שזה",
        Say("אני רוצה לראות גם מה קורה שאומרים שורה חדשה, שורה חדשה. האם זה באמת מוסיף שתי שורות חדשות, או שזה"));

    [Fact]
    public void AnyHebrewMakesTheLineRightToLeft()
    {
        var d = new Draft();
        d.Commit("hello world new line WhatsApp עובד");
        Assert.Equal([new DraftLine("Hello world", false), new DraftLine("WhatsApp עובד", true)], d.Lines());
    }
}
