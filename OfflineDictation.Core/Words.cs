namespace OfflineDictation.Core;

/// <summary>
/// Every text the user sees. The English text is the key, so the code stays readable; Hebrew is looked up here.
/// Texts must be short and plain: a new text without Hebrew fails the unit test that reads the source.
/// </summary>
public static class Words
{
    public static bool Hebrew { get; set; }

    public static string Get(string english) => Hebrew && Texts.TryGetValue(english, out var hebrew) ? hebrew : english;

    public static string Get(string english, params object[] parts) => string.Format(System.Globalization.CultureInfo.InvariantCulture, Get(english), parts);

    public static bool Knows(string english) => Texts.ContainsKey(english);

    private static readonly Dictionary<string, string> Texts = new()
    {
        // Dictation box
        ["Pause"] = "השהה", ["Resume"] = "המשך", ["Undo"] = "החזר", ["Clear"] = "נקה", ["Close"] = "סגור", ["Insert"] = "הכנס", ["Copy"] = "העתק",
        ["Discard?"] = "למחוק?", ["Insert here?"] = "להכניס כאן?", ["Back to your text"] = "חזרה לטקסט שלך", ["Start dictation"] = "התחל הכתבה", ["Dictation"] = "הכתבה",
        ["Listening"] = "מקשיב", ["Listening. Words appear in a moment…"] = "מקשיב. המילים יופיעו עוד רגע…", ["Paused"] = "מושהה",
        ["Paused, you left the app. Tap Resume"] = "הושהה, יצאת מהאפליקציה. הקש המשך", ["Paused, no speech. Tap Resume"] = "הושהה, אין דיבור. הקש המשך", ["Paused after 10 minutes. Tap Resume"] = "הושהה אחרי 10 דקות. הקש המשך",
        ["Stops in 30 seconds"] = "נעצר בעוד 30 שניות", ["Microphone stopped. Tap Resume"] = "המיקרופון נעצר. הקש המשך",
        ["Speech stopped. Tap Resume"] = "הזיהוי נעצר. הקש המשך", ["Another app is using the microphone"] = "אפליקציה אחרת משתמשת במיקרופון",
        ["Some words were missed. Pause a moment"] = "חלק מהמילים לא נקלטו. עצור לרגע", ["Inserting…"] = "מכניס…",
        ["This is a different text field"] = "זה שדה טקסט אחר", ["This deletes the text"] = "הטקסט יימחק",
        ["Nothing to insert yet"] = "אין עדיין מה להכניס", ["Not for passwords"] = "לא לסיסמאות", ["Tap a text field, then Insert"] = "הקש על שדה טקסט, ואז הכנס",
        ["Check the field. The text may be there"] = "בדוק בשדה. אולי הטקסט כבר שם", ["Your last text is back"] = "הטקסט האחרון חזר",
        ["English is not on this phone"] = "אנגלית לא מותקנת בטלפון", ["New line"] = "שורה חדשה", ["Text Copied"] = "הטקסט הועתק", ["Copied so far"] = "הועתק מה שיש עד עכשיו",
        // Voice notes
        ["Voice note"] = "הודעה קולית", ["Opening…"] = "פותח…", ["Opening… {0}%"] = "פותח… {0}%", ["Transcribing…"] = "מתמלל…", ["Transcribing part {0} of {1}…"] = "מתמלל חלק {0} מתוך {1}…", ["Ready to copy. Improving…"] = "אפשר להעתיק. משפר…", ["Improving part {0} of {1}…"] = "משפר חלק {0} מתוך {1}…",
        ["Quick version. Improve takes about {0} min"] = "גרסה מהירה. שיפור לוקח כ-{0} דק׳", ["Done"] = "מוכן", ["Stopped"] = "נעצר", ["No speech found"] = "לא נמצא דיבור",
        ["Stopped while the phone was locked"] = "נעצר כשהטלפון היה נעול", ["Too long. The limit is 15 minutes"] = "ארוך מדי. עד 15 דקות",
        ["This recording could not be read"] = "אי אפשר לקרוא את ההקלטה", ["Stopped early. Some text may be missing"] = "נעצר באמצע. אולי חסר טקסט",
        ["Could not improve. The quick text is complete"] = "השיפור נכשל. הטקסט המהיר מלא",
        ["Improve"] = "שפר", ["Try again"] = "נסה שוב", ["Wrong note?"] = "לא זו?", ["Read as English"] = "קרא כאנגלית", ["Read as Hebrew"] = "קרא כעברית",
        ["Hebrew"] = "עברית", ["English"] = "אנגלית", ["Transcribe this voice note"] = "תמלל את ההודעה הקולית", ["Searching"] = "מחפש", ["Looking for others…"] = "מחפש אחרות…",
        ["Could not find it. Hold the note, tap Share, then Transcribe"] = "לא נמצא. לחץ ארוכות על ההודעה, שתף, ואז תמלול",
        ["No other one fits"] = "אין הקלטה אחרת מתאימה", ["Play it once in WhatsApp, then tap T"] = "השמע אותה פעם אחת בוואטסאפ, ואז הקש T",
        ["This recording could not be opened"] = "אי אפשר לפתוח את ההקלטה", ["No recording was shared"] = "לא שותפה הקלטה",
        ["Which day?"] = "איזה יום?", ["Look at the date above the voice note"] = "הסתכל בתאריך מעל ההודעה", ["Another day"] = "יום אחר", ["Which time?"] = "איזו שעה?", ["Look at the time on the voice note"] = "הסתכל בשעה שעל ההודעה", ["Is it this one?"] = "זו ההודעה?", ["More"] = "עוד", ["{0}, saved {1}"] = "{0}, נשמר {1}", ["Back"] = "חזרה", ["None of these"] = "אף אחד",
        ["Cancel"] = "ביטול", ["Today"] = "היום", ["Yesterday"] = "אתמול", ["It opens when you close this box"] = "ייפתח כשתסגור את ההכתבה",
        ["The phone was locked. Share the recording again"] = "הטלפון ננעל. שתף שוב את ההקלטה",
        ["It waited too long. Share the recording again"] = "עבר יותר מדי זמן. שתף שוב את ההקלטה",
        ["Finish your text first. Tap the blue bubble"] = "סיים קודם את הטקסט. הקש על הבועה הכחולה",
        // Folder question
        ["Transcribe this note"] = "תמלול ההודעה", ["Two taps, only once. Follow the arrow."] = "שתי הקשות, פעם אחת. עקוב אחרי החץ.",
        ["Only WhatsApp voice notes are read. Nothing leaves your phone."] = "נקראות רק הודעות קוליות מוואטסאפ. שום דבר לא יוצא מהטלפון.",
        ["Not now"] = "לא עכשיו", ["Start"] = "התחל", ["Not allowed yet. Tap T to try again"] = "עדיין לא אושר. הקש T לנסות שוב", ["Allowed. Tap T again"] = "אושר. הקש שוב T",
        ["Wrong folder. Tap T and follow the arrow"] = "תיקייה לא נכונה. הקש T ועקוב אחרי החץ",
        ["Wrong folder. Turn on Voice note access again"] = "תיקייה לא נכונה. הפעל שוב גישה להודעות קוליות",
        // Setup
        ["Ready"] = "מוכן לשימוש", ["1 thing to fix"] = "דבר אחד לתיקון", ["{0} things to fix"] = "{0} דברים לתיקון", ["Tap a text field, then the blue bubble."] = "הקש על שדה טקסט, ואז על הבועה הכחולה.",
        ["Try it here"] = "נסה כאן", ["Settings"] = "הגדרות", ["Fix it"] = "תקן", ["Then:"] = "ואז:", ["Follow the arrow."] = "עקוב אחרי החץ.", ["Tap here"] = "הקש כאן", ["Tap “{0}”"] = "הקש “{0}”", ["then “{0}”"] = "ואז “{0}”", ["Swipe up"] = "החלק למעלה",
        ["Tap {0}"] = "הקש {0}", ["Turn on {0}"] = "הפעל {0}", ["Turn it on"] = "הפעל", ["Turn it off"] = "כבה", ["Wait…"] = "חכה…", ["Now turn it on"] = "עכשיו הפעל", ["Turn it off. Count to 5. Turn it on"] = "כבה. ספור עד 5. הפעל", ["Red page: tick the box, wait, tap OK"] = "דף אדום: סמן, חכה, אישור",
        ["Allow the microphone"] = "אשר מיקרופון", ["It listens only while you dictate."] = "מקשיב רק בזמן הכתבה.", ["Allow alerts"] = "אשר התראות", ["So you know if the bubble stops."] = "כדי שתדע אם הבועה נעצרה.",
        ["Turn on the blue bubble"] = "הפעל את הבועה הכחולה", ["The bubble types your words for you."] = "הבועה כותבת במקומך.",
        ["The blue bubble stopped"] = "הבועה הכחולה נעצרה", ["Restarting the bubble…"] = "מפעיל מחדש את הבועה…", ["This can take 20 seconds."] = "זה יכול לקחת 20 שניות.", ["Turn it off and on again."] = "כבה והפעל שוב.", ["Keep the bubble working"] = "שמור על הבועה פעילה", ["Saving battery can stop it."] = "חיסכון בסוללה עלול לעצור אותה.",
        ["Let the bubble come back"] = "אפשר לבועה לחזור", ["If the phone closes it, it starts again."] = "אם הטלפון סוגר אותה, היא חוזרת.",
        ["Switch is grey?"] = "המתג אפור?", ["Tap ⋮ at the top, then Allow restricted settings."] = "הקש ⋮ למעלה, ואז אישור הגדרות מוגבלות.",
        ["T icons in WhatsApp"] = "סמלי T בוואטסאפ", ["Tap T beside a voice note to transcribe it."] = "הקש T ליד הודעה קולית לתמלול.", ["Voice note access"] = "גישה להודעות קוליות",
        ["Needed for the T icons. Nothing leaves your phone."] = "נדרש לסמלי T. שום דבר לא יוצא מהטלפון.", ["Speech files missing"] = "חסרים קובצי דיבור",
        ["Copy them from the computer: {0}"] = "העתק אותם מהמחשב: {0}", ["accurate Hebrew"] = "עברית מדויקת", ["language detection"] = "זיהוי שפה",
        ["Off"] = "כבוי", ["Click sound: {0}"] = "צליל הקשה: {0}", ["Click sound volume"] = "עוצמת צליל הקשה", ["Silent in silent mode."] = "שקט במצב שקט.",
        ["Bubble side"] = "צד הבועה", ["Left"] = "שמאל", ["Right"] = "ימין",
        // Alerts
        ["{0} → Offline Dictation"] = "\u200F{0} ← Offline Dictation", ["Setup steps"] = "שלבי ההגדרה", ["Bubble alerts"] = "התראות הבועה", ["Tap to fix it."] = "הקש לתיקון.", ["The blue bubble is off"] = "הבועה הכחולה כבויה",
    };
}
