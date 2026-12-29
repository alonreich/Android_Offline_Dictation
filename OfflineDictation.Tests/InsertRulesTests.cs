using OfflineDictation.Core;

namespace OfflineDictation.Tests;

public class InsertRulesTests
{
    private static readonly TargetField Chat = new("com.whatsapp", 7, 0x4001);

    [Fact]
    public void MarkIsAddedOnlyWhenAHebrewLineStartsWithEnglish()
    {
        Assert.Equal("\u200FWhatsApp עובד", TextDirection.ForInsert("WhatsApp עובד"));
        Assert.Equal("שלום WhatsApp", TextDirection.ForInsert("שלום WhatsApp"));
        Assert.Equal("Hello\n\u200Fok טוב", TextDirection.ForInsert("Hello\nok טוב"));
    }

    [Theory]
    [InlineData("", "שלום", "שלום")]
    [InlineData("היי", "שלום", " שלום")]
    [InlineData("היי ", "שלום", "שלום")]
    [InlineData("hi", ", there", ", there")]
    public void SpaceBeforeInsertOnlyWhenNeeded(string before, string draft, string expected) =>
        Assert.Equal(expected, InsertRules.Prepare(before, draft));

    [Fact]
    public void DecidesSafely()
    {
        Assert.Equal(InsertDecision.Insert, InsertRules.Decide(Chat, Chat, "x"));
        Assert.Equal(InsertDecision.AskFieldChanged, InsertRules.Decide(Chat, Chat with { Package = "other" }, "x"));
        Assert.Equal(InsertDecision.AskFieldChanged, InsertRules.Decide(null, Chat, "x"));
        Assert.Equal(InsertDecision.NoField, InsertRules.Decide(Chat, null, "x"));
        Assert.Equal(InsertDecision.NothingToInsert, InsertRules.Decide(Chat, Chat, " \n"));
    }

    [Theory]
    [InlineData(0x81), InlineData(0x91), InlineData(0xE1), InlineData(0x12)]
    public void NeverTypesIntoPasswords(int inputType) =>
        Assert.Equal(InsertDecision.RefusePassword, InsertRules.Decide(Chat, Chat with { InputType = inputType }, "x"));

    [Fact]
    public void ArrivalIsChecked()
    {
        Assert.True(InsertRules.Arrived("היי שלום", " שלום"));
        Assert.False(InsertRules.Arrived("היי", " שלום"));
        Assert.False(InsertRules.Arrived(null, "x"));
    }

    [Theory]
    [InlineData("well Hello", "Hello", "Hello", "")]
    [InlineData("well Hello", "Hello", "Hello there", " there")]
    [InlineData("well ", "Hello", "Hello", "Hello")]
    [InlineData(null, "Hello", "Hello", "Hello")]
    [InlineData("well Hello", "", "Hello", "Hello")]
    [InlineData("well Hello", "Hello", "Bye", "Bye")]
    public void ARetryAddsOnlyWhatIsMissing(string? before, string unconfirmed, string draft, string missing) =>
        Assert.Equal(missing, InsertRules.Missing(before, unconfirmed, draft));
}
