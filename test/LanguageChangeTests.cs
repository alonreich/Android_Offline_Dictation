using OfflineDictation.Core;

namespace OfflineDictation.Tests.Regression;

[Collection(LanguageTests.Name)]
public class LanguageChangeTests
{
    [Fact] // Issue 24: a status stayed in the old language.
    public void TheStatusFollowsTheLanguageOfThePhone()
    {
        var phone = new FakeNotePhone();
        using var note = new VoiceNoteViewModel(phone, () => new float[AudioTools.Rate]);
        phone.Until(() => note.State.Status == "Done");
        var dictation = new FakeDictationPhone { Result = InsertResult.NotConfirmed };
        using var box = dictation.Said();
        box.Insert();
        dictation.Until(() => box.State.CanCopy);
        try
        {
            Words.Hebrew = true;
            Assert.Equal("מוכן", note.State.Status);
            Assert.Equal("בדוק בשדה. אולי הטקסט כבר שם", box.State.Status);
        }
        finally { Words.Hebrew = false; }
        Assert.Equal("Done", note.State.Status);
    }
}
