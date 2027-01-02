namespace AIBookstore.Application.Writing;

// Word targets of story-structure.md section 2. English middle of the range.
internal static class WordBudget
{
    // The words a beat may have: its share of the target, within 10 %. Whole numbers, so the edge is exact.
    public static (long Lowest, long Highest) BeatRange(int targetWords, int share, long shares)
    {
        var budget = (long)targetWords * share;
        return ((budget * 9 + shares * 10 - 1) / (shares * 10), budget * 11 / (shares * 10));
    }

    public static int Target(string ageGroup, int pageCount, string language)
    {
        var (min, max) = (ageGroup, pageCount) switch
        {
            ("preschool", 16) => (200, 400),
            ("preschool", 32) => (500, 900),
            ("class1-4", 16) => (400, 900),
            ("class1-4", 32) => (1200, 2200),
            ("class1-4", 64) => (2500, 4500),
            ("age11-14", 16) => (1200, 2200),
            ("age11-14", 32) => (3000, 5000),
            ("age11-14", 64) => (6000, 10000),
            ("age15-18", 16) => (1800, 3200),
            ("age15-18", 32) => (4000, 7000),
            ("age15-18", 64) => (8000, 15000),
            _ => throw new ArgumentException("This page count is not offered for the age group.")
        };

        var english = (min + max) / 2;

        // German words are longer, so the page limits are 85 % of the English ones.
        return language == "de" ? english * 85 / 100 : english;
    }
}
