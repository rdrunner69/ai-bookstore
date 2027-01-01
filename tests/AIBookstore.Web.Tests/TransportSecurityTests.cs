using System.Net;
using Microsoft.AspNetCore.Hosting;

namespace AIBookstore.Web.Tests;

/// <summary>
/// Review finding #30 (5). A host name other than localhost is used because HSTS skips localhost.
/// </summary>
public class TransportSecurityTests
{
    private static WebTestHost StartProduction() => WebTestHost.Start("Normal", b =>
    {
        b.UseEnvironment("Production");
        // TestServer has no listening port, so HTTPS redirection needs to be told one.
        b.UseSetting("https_port", "443");
        b.UseSetting("Stories:LibraryPath", Path.Combine(Path.GetTempPath(), "no-stories-here"));
    });

    // #30 T5
    [Fact]
    public async Task GetPersonalise_Production_SetsSecureAntiforgeryCookie()
    {
        using var host = StartProduction();
        using var client = host.CreateClientFor("https://books.example");

        var response = await client.GetAsync("/personalise");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = Assert.Single(
            response.Headers.GetValues("Set-Cookie"),
            c => c.Contains("Antiforgery", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("secure", cookie.Split(';', StringSplitOptions.TrimEntries), StringComparer.OrdinalIgnoreCase);
    }

    // #30 T5
    [Theory]
    [InlineData("/")]
    [InlineData("/personalise")]
    public async Task Get_ProductionOverHttp_IsRedirectedToHttpsOrSiteSendsHsts(string path)
    {
        using var host = StartProduction();
        using var http = host.CreateClientFor("http://books.example");
        using var https = host.CreateClientFor("https://books.example");

        var plain = await http.GetAsync(path);
        var secure = await https.GetAsync(path);

        var redirected = (int)plain.StatusCode is 301 or 302 or 307 or 308
            && plain.Headers.Location?.Scheme == "https";
        var hsts = secure.Headers.Contains("Strict-Transport-Security");
        Assert.True(redirected || hsts,
            $"HTTP answered {(int)plain.StatusCode} without an https redirect, and HTTPS sent no Strict-Transport-Security.");
    }
}
