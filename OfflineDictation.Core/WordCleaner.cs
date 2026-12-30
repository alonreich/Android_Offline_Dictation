using System.Text;

namespace OfflineDictation.Core;

public readonly record struct DictatedWord(string Text, bool Literal = false);

public static class WordCleaner
{
    private const string Edge = ".,;:?!\"()[]{}…-–—־״“”„«»";

    private static readonly HashSet<string> Fillers = new(StringComparer.OrdinalIgnoreCase)
    {
        "אה", "אהה", "אההה", "אהמ", "אהם", "אממ", "אמממ", "um", "umm", "uh", "uhh", "uhm", "erm",
    };

    private static readonly HashSet<string> Stutters = new(StringComparer.OrdinalIgnoreCase)
    {
        "אני", "אתה", "את", "הוא", "היא", "אנחנו", "הם", "זה", "של", "עם", "על", "אם", "גם", "אבל", "כי", "או", "יש",
        "i", "the", "a", "an", "to", "and", "we", "you", "it", "he", "she", "they", "is", "in", "of", "for", "but", "my",
    };

    private static readonly HashSet<string> SentenceStarters = new(StringComparer.Ordinal)
    {
        "The", "A", "An", "So", "And", "But", "Or", "This", "That", "These", "Those", "It", "He", "She", "We", "You", "They",
        "My", "Your", "Our", "Their", "In", "On", "At", "To", "For", "From", "With", "If", "When", "Then", "There", "Here",
        "No", "Yes", "Not", "What", "Why", "How", "Who", "Where", "Please", "Also", "Because", "Is", "Are", "Do", "Can",
        // Only words that are hardly ever a name: "Will", "Mark" and "New" (York) must keep their capital.
        "See", "Good", "Let", "Let's", "Thanks", "Thank", "Okay", "Now", "Well", "Just", "Maybe", "Could", "Would", "Should", "Did", "Does",
        "Was", "Were", "Have", "Has", "Had", "Get", "Go", "Come", "Call", "Send", "Tell", "Give", "Take", "Make", "Look", "Sorry",
        "Hello", "Hi", "Hey", "It's", "That's", "There's", "What's", "Don't", "Can't", "He's", "She's", "We're", "You're", "They're", "We'll",
        "After", "Before", "While", "Since", "Until", "As", "By", "One", "Some", "All", "Any", "Every", "Another", "Today", "Tomorrow", "Yesterday",
        // More everyday words. Left out on purpose: Will, Mark, May, Rose, Grace, Hope, Bill, New, Red, North, Sunday and other possible names.
        "About", "Above", "Across", "Actually", "Again", "Against", "Ago", "Ahead", "Almost", "Alone", "Along", "Already", "Although", "Always", "Am", "Among", "Answer",
        "Anybody", "Anyone", "Anything", "Anyway", "Anywhere", "Around", "Arrive", "Ask", "Aunt", "Away", "Baby", "Back", "Bad", "Bag", "Be", "Bed", "Been", "Begin",
        "Behind", "Being", "Believe", "Below", "Beside", "Best", "Better", "Between", "Big", "Book", "Both", "Bread", "Breakfast", "Bring", "Brother", "Build", "Bus",
        "Buy", "Came", "Cannot", "Car", "Careful", "Carry", "Change", "Check", "Children", "Choose", "Clean", "Clear", "Close", "Coffee", "Cold", "Couldn't", "Cut",
        "Daughter", "Decide", "Didn't", "Different", "Dinner", "Doctor", "Doesn't", "Dog", "Done", "Door", "Down", "Drink", "Drive", "During", "Each", "Early", "Easy",
        "Eat", "Eight", "Either", "Eleven", "Else", "Email", "End", "Enough", "Even", "Evening", "Everybody", "Everyone", "Everything", "Everywhere", "Exactly", "Expect",
        "Explain", "Family", "Fast", "Father", "Feel", "Few", "Fifteen", "Fifty", "Find", "Finish", "First", "Five", "Fix", "Follow", "Food", "Forget", "Forgot", "Forty",
        "Found", "Four", "Friend", "Friends", "Full", "Fun", "Gave", "Getting", "Goes", "Going", "Gone", "Got", "Great", "Half", "Happy", "Hard", "Hasn't", "Haven't",
        "Having", "Hear", "Heard", "Help", "Her", "Herself", "Him", "Himself", "His", "Hold", "Hot", "Hour", "Hours", "House", "However", "Hundred", "Hungry", "Hurry",
        "Idea", "Important", "Inside", "Instead", "Into", "Isn't", "It'll", "Its", "Itself", "Keep", "Kids", "Kitchen", "Knew", "Know", "Last", "Late", "Later", "Learn",
        "Least", "Leave", "Left", "Less", "Letter", "Listen", "Little", "Live", "Long", "Looking", "Lost", "Lots", "Lunch", "Made", "Making", "Many", "Me", "Mean",
        "Meanwhile", "Meet", "Meeting", "Message", "Milk", "Mine", "Minute", "Minutes", "Missing", "Money", "Month", "More", "Morning", "Most", "Mostly", "Mother",
        "Move", "Much", "Must", "Myself", "Near", "Nearly", "Need", "Never", "Next", "Nice", "Night", "Nine", "Nobody", "None", "Nothing", "Number", "Of", "Off", "Often",
        "Old", "Once", "Only", "Open", "Order", "Other", "Others", "Otherwise", "Ours", "Ourselves", "Out", "Outside", "Over", "Paper", "Part", "Pay", "People",
        "Perhaps", "Phone", "Pick", "Play", "Probably", "Problem", "Pull", "Push", "Put", "Question", "Quick", "Quickly", "Quite", "Rather", "Read", "Ready", "Really",
        "Remember", "Remind", "Reply", "Report", "Right", "Run", "Said", "Same", "Saw", "Say", "School", "Second", "Seems", "Seven", "Several", "Shall", "She'll",
        "Short", "Show", "Shut", "Sick", "Sister", "Sit", "Six", "Sleep", "Slow", "Slowly", "Small", "Somebody", "Someone", "Something", "Sometimes", "Somewhere", "Son",
        "Soon", "Start", "Stay", "Still", "Stop", "Such", "Suddenly", "Sure", "Talk", "Teacher", "Ten", "Than", "Them", "Themselves", "They'll", "They've", "Thing",
        "Things", "Think", "Thirty", "Though", "Thought", "Thousand", "Three", "Through", "Ticket", "Time", "Tired", "Together", "Told", "Tonight", "Too", "Took",
        "Train", "Travel", "Tried", "Try", "Turn", "Twelve", "Twenty", "Twice", "Two", "Under", "Understand", "Unless", "Up", "Us", "Use", "Used", "Using", "Usually",
        "Very", "Visit", "Wait", "Walk", "Want", "Wants", "Warm", "Wash", "Wasn't", "Watch", "Water", "We'd", "We've", "Week", "Weeks", "Went", "Weren't", "Whatever",
        "Whenever", "Where's", "Whether", "Which", "Who's", "Whole", "Whose", "Wife", "Without", "Woman", "Won't", "Wonder", "Work", "Working", "Wouldn't", "Write",
        "Wrong", "Year", "Years", "You'd", "You'll", "You've", "Yours", "Yourself",
    };

    public static List<DictatedWord> Split(string? modelText)
    {
        var result = new List<DictatedWord>();
        // The model writes every piece of speech as a new sentence. Only a spoken period makes one, and Draft gives that its capital.
        bool afterModelStop = true;
        foreach (string raw in (modelText ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            string word = Clean(raw);
            if (word.Length > 0)
            {
                if (afterModelStop && SentenceStarters.Contains(word.Replace('’', '\''))) word = word.ToLowerInvariant();
                result.Add(new DictatedWord(word));
            }
            afterModelStop = raw.AsSpan().TrimEnd("\"״”)").EndsWith(".") || raw.EndsWith('?') || raw.EndsWith('!');
        }
        return result;
    }

    public static bool IsFiller(string word) => Fillers.Contains(word);

    public static bool IsStutter(string previous, string word) =>
        Stutters.Contains(word) && string.Equals(previous, word, StringComparison.OrdinalIgnoreCase);

    private static string Clean(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (char c in raw)
        {
            bool niqqud = c is >= '\u0591' and <= '\u05BD' or '\u05BF' or '\u05C1' or '\u05C2' or '\u05C4' or '\u05C5' or '\u05C7';
            bool mark = TextDirection.IsMark(c) || c == '\uFEFF';
            if (!niqqud && !mark) sb.Append(c);
        }
        string s = sb.ToString();
        int start = 0, end = s.Length;
        while (start < end && Edge.Contains(s[start]))
        {
            if (s[start] is '-' or '.' && start + 1 < end && char.IsAsciiDigit(s[start + 1])) break;
            start++;
        }
        while (end > start && Edge.Contains(s[end - 1])) end--;
        return s[start..end];
    }
}
