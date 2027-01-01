using System.Net;
using System.Text.Json;
using Serilog.Events;

namespace AIBookstore.Web.Tests;

/// <summary>#50: export, account deletion and nothing personal in any log.</summary>
public class AccountPrivacyTests
{
    private const string Email = "erika.muster@example.org";
    private const string OtherEmail = "otto.other@example.org";

    private static Dictionary<string, string> PasswordField(string password = AccountSite.Password) =>
        new() { ["password"] = password };

    private static async Task<Browser> WithData(AccountSite site, string email, string nickname, string displayName)
    {
        var browser = await site.SignedIn(email);
        await browser.Submit("/account", "account-form", new Dictionary<string, string> { ["displayName"] = displayName });
        await browser.AddChild(nickname, 2020);
        Assert.Contains(site.Rows("ChildProfiles"), _ => true);
        return browser;
    }

    // T29
    [Fact]
    public async Task Export_SignedIn_ReturnsOwnDataAsUncachedJson()
    {
        using var site = new AccountSite();
        await WithData(site, OtherEmail, "Foreignkid", "Foreignname");
        var browser = await WithData(site, Email, "Zibbelchen", "Quillfeather");

        var export = await browser.Submit("/account", "export-form");

        Assert.Equal(HttpStatusCode.OK, export.Status);
        Assert.Equal("application/json", export.Response.Content.Headers.ContentType?.MediaType);
        Assert.True(export.Response.Headers.CacheControl?.NoStore, "Export must be no-store.");
        using var json = JsonDocument.Parse(export.Body);
        foreach (var expected in new[] { Email, "Quillfeather", "Zibbelchen", "2020", "NoticeVersion" })
        {
            Assert.Contains(expected, export.Body, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var forbidden in new[] { "Foreignkid", "Foreignname", OtherEmail, "PasswordHash", "SecurityStamp" })
        {
            Assert.DoesNotContain(forbidden, export.Body, StringComparison.OrdinalIgnoreCase);
        }
    }

    // T30
    [Fact]
    public async Task DeleteAccount_WithPassword_RemovesAllOwnDataAndSignsOut()
    {
        using var site = new AccountSite();
        await WithData(site, OtherEmail, "Foreignkid", "Foreignname");
        var browser = await WithData(site, Email, "Zibbelchen", "Quillfeather");

        await browser.Submit("/account", "delete-account-form", PasswordField());

        Assert.Equal(OtherEmail, Assert.Single(site.Rows("AspNetUsers"))["Email"]);
        Assert.Single(site.Rows("ChildProfiles"));
        Assert.Single(site.Rows("ShopperProfiles"));
        Assert.Single(site.Rows("ConsentRecords"));
        Assert.DoesNotContain(Email, site.DatabaseDump(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("/account/login", (await browser.Get("/account")).Path);
        (await browser.Login(Email, AccountSite.Password)).Document.ById("login-error");
    }

    // T31: the ledger is re-applied after a restore, so it holds ids and a date only.
    [Fact]
    public async Task DeleteAccount_WritesALedgerEntryWithoutPersonalData()
    {
        using var site = new AccountSite();
        var browser = await WithData(site, Email, "Zibbelchen", "Quillfeather");
        var userId = Assert.Single(site.Rows("AspNetUsers"))["Id"];

        await browser.Submit("/account", "delete-account-form", PasswordField());

        var ledger = site.Rows("DeletionLedger");
        var values = ledger.SelectMany(r => r.Values).ToArray();
        Assert.Contains(values, v => string.Equals(v, userId, StringComparison.OrdinalIgnoreCase));
        foreach (var personal in new[] { Email, "Zibbelchen", "Quillfeather" })
        {
            Assert.DoesNotContain(values, v => v.Contains(personal, StringComparison.OrdinalIgnoreCase));
        }
    }

    // T32
    [Fact]
    public async Task DeleteAccount_WrongPassword_KeepsEverything()
    {
        using var site = new AccountSite();
        var browser = await WithData(site, Email, "Zibbelchen", "Quillfeather");

        var page = await browser.Submit("/account", "delete-account-form", PasswordField("Wrong-Passw0rd!1"));

        page.Document.ById("account-error");
        Assert.Single(site.Rows("AspNetUsers"));
        Assert.Single(site.Rows("ChildProfiles"));
    }

    // T33: the whole journey, including its failures, in every log mode.
    [Theory]
    [InlineData("Low")]
    [InlineData("Normal")]
    [InlineData("Verbose")]
    [InlineData("Debug")]
    public async Task AccountJourney_AnyLogMode_LogsNoNameEmailOrPassword(string mode)
    {
        const string wrongPassword = "Wr0ng-Geheimnis!42";
        using var site = new AccountSite(mode: mode);
        var browser = await WithData(site, Email, "Zibbelchen", "Quillfeather");
        var child = (await browser.Page("/account/children")).Document.ById("child-item");
        await browser.Send(child.ById("child-edit-form"), "/account/children/edit", new Dictionary<string, string>
        {
            ["nickname"] = "Wobblekin", ["birthYear"] = "2018", ["wording"] = "boy"
        });
        await browser.AddChild("Snorkelbert", 2019, consent: false);
        await browser.Submit("/account", "export-form");
        await browser.Submit("/account", "logout-form");
        await browser.Login(Email, wrongPassword);
        await browser.Login(Email, AccountSite.Password);
        await browser.Submit("/account", "delete-account-form", PasswordField());
        Assert.Empty(site.Rows("AspNetUsers"));

        var events = site.Host.Sink.Events;

        Assert.NotEmpty(events);
        string[] secrets =
        [
            Email, Uri.EscapeDataString(Email), "erika.muster", AccountSite.Password, wrongPassword,
            "Zibbelchen", "Wobblekin", "Snorkelbert", "Quillfeather"
        ];
        foreach (var secret in secrets)
        {
            Assert.DoesNotContain(events, e => Dump(e).Contains(secret, StringComparison.OrdinalIgnoreCase));
        }
    }

    private static string Dump(LogEvent e) => string.Join(" | ",
        new[] { e.MessageTemplate.Text, e.RenderMessage(), e.Exception?.ToString() ?? "" }
            .Concat(e.Properties.Select(p => $"{p.Key}={p.Value}")));
}
