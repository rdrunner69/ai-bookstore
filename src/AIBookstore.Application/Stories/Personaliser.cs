namespace AIBookstore.Application.Stories;

public static class Personaliser
{
    // Stub (#35): brace validation for template text. Accepts everything.
    public static void Validate(string body)
    {
    }

    // Stub (#35): replaces the tokens in one piece of text.
    public static string Personalise(string text, ChildName name, ChildWording wording) => string.Empty;

    // Stub (#35): personalises page text. Art notes must stay as they are.
    public static IReadOnlyList<StoryPage> Personalise(
        ParsedStory story,
        IReadOnlyList<StoryPage> pages,
        ChildName name,
        ChildWording wording) => [];
}
