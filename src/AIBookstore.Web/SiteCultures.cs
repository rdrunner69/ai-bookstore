namespace AIBookstore.Web;

public static class SiteCultures
{
    public const string German = "de-DE";
    public const string English = "en";

    public static IReadOnlyList<string> All { get; } = [German, English];
}
