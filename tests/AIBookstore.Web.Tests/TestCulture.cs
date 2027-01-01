namespace AIBookstore.Web.Tests;

/// <summary>
/// The culture cookie in the standard ASP.NET Core format (design section 1). German is the
/// default, so tests that assert English wording send this cookie.
/// </summary>
public static class TestCulture
{
    public const string CookieName = ".AspNetCore.Culture";
    public const string English = "c=en|uic=en";
    public const string German = "c=de-DE|uic=de-DE";

    public static HttpClient UseEnglish(this HttpClient client) => client.UseCulture(English);

    public static HttpClient UseCulture(this HttpClient client, string cookieValue)
    {
        client.DefaultRequestHeaders.Add("Cookie", $"{CookieName}={Uri.EscapeDataString(cookieValue)}");
        return client;
    }
}
