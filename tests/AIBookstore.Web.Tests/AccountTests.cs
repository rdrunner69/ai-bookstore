using System.Net;

namespace AIBookstore.Web.Tests;

/// <summary>#50, design section 2: register, confirm, sign in and out, lockout and the account page.</summary>
public class AccountTests
{
    private const string Email = "erika.muster@example.org";

    // T1
    [Fact]
    public async Task Register_Adult_SendsOneConfirmationLinkAndStoresNoPlainPassword()
    {
        using var site = new AccountSite();

        await site.Register(site.NewBrowser(), Email);

        var sent = Assert.Single(site.Mail.Confirmations);
        Assert.Equal(Email, sent.Email);
        Assert.Equal(Email, Assert.Single(site.Rows("AspNetUsers"))["Email"]);
        Assert.DoesNotContain(AccountSite.Password, site.DatabaseDump());
    }

    // T2
    [Theory]
    [InlineData("adult", "false")]
    [InlineData("confirmPassword", "Other-Passw0rd!")]
    [InlineData("email", "not-an-address")]
    public async Task Register_InvalidInput_ShowsErrorAndCreatesNoUser(string field, string value)
    {
        using var site = new AccountSite();
        var fields = AccountSite.RegisterFields(Email);
        fields[field] = value;

        var page = await site.NewBrowser().Submit("/account/register", "register-form", fields);

        page.Document.ById("register-error");
        Assert.Empty(site.Rows("AspNetUsers"));
        Assert.Empty(site.Mail.Confirmations);
    }

    // T3
    [Fact]
    public async Task Register_ExistingAddress_CreatesNoSecondUser()
    {
        using var site = new AccountSite();
        await site.Register(site.NewBrowser(), Email);

        await site.NewBrowser().Submit("/account/register", "register-form",
            AccountSite.RegisterFields(Email, "Another-Passw0rd!7"));

        Assert.Single(site.Rows("AspNetUsers"));
    }

    // T4
    [Fact]
    public async Task Login_UnconfirmedAddress_DoesNotSignIn()
    {
        using var site = new AccountSite();
        var browser = site.NewBrowser();
        await site.Register(browser, Email);

        var page = await browser.Login(Email, AccountSite.Password);

        page.Document.ById("login-error");
        Assert.Equal("/account/login", (await browser.Get("/account")).Path);
    }

    // T5
    [Fact]
    public async Task LoginAndLogout_ConfirmedUser_OpensAndClosesTheAccount()
    {
        using var site = new AccountSite();
        var browser = await site.SignedIn(Email);

        var account = await browser.Page("/account");
        Assert.Equal(Email, account.Document.ById("account-email").Text());

        await browser.Submit("/account", "logout-form");

        Assert.Equal("/account/login", (await browser.Get("/account")).Path);
    }

    // T6
    [Theory]
    [InlineData("/account")]
    [InlineData("/account/children")]
    public async Task Get_Anonymous_IsSentToSignIn(string path)
    {
        using var site = new AccountSite();

        var page = await site.NewBrowser().Get(path);

        Assert.Equal("/account/login", page.Path);
        page.Document.ById("login-form");
    }

    // T7: an unknown address and a wrong password look the same.
    [Fact]
    public async Task Login_WrongPasswordOrUnknownAddress_ShowsTheSameError()
    {
        using var site = new AccountSite();
        var browser = site.NewBrowser();
        await site.Register(browser, Email);
        await site.Confirm(browser, Email);

        var wrong = await browser.Login(Email, "Wrong-Passw0rd!1");
        var unknown = await browser.Login("nobody@example.org", "Wrong-Passw0rd!1");

        Assert.Equal(wrong.Document.ById("login-error").Text(), unknown.Document.ById("login-error").Text());
        Assert.Equal("/account/login", (await browser.Get("/account")).Path);
    }

    // T8
    [Fact]
    public async Task Login_AfterFiveWrongPasswords_RefusesTheRightOne()
    {
        using var site = new AccountSite();
        var browser = site.NewBrowser();
        await site.Register(browser, Email);
        await site.Confirm(browser, Email);
        for (var i = 0; i < 5; i++) await browser.Login(Email, "Wrong-Passw0rd!1");

        var page = await browser.Login(Email, AccountSite.Password);

        page.Document.ById("login-locked");
        Assert.Equal("/account/login", (await browser.Get("/account")).Path);
    }

    // T9
    [Fact]
    public async Task AccountPage_SavedShopperName_IsShownAndStoredEncrypted()
    {
        using var site = new AccountSite();
        var browser = await site.SignedIn(Email);

        await browser.Submit("/account", "account-form", new Dictionary<string, string> { ["displayName"] = "Quillfeather" });

        var page = await browser.Page("/account");
        var input = page.Document.ById("account-form").QuerySelector("input[name='displayName']");
        Assert.Equal("Quillfeather", input?.GetAttribute("value"));
        Assert.Single(site.Rows("ShopperProfiles"));
        Assert.DoesNotContain("Quillfeather", site.DatabaseDump());
    }

    // T10: German by default, English by the culture cookie.
    [Theory]
    [InlineData("/account/register")]
    [InlineData("/account/login")]
    public async Task Get_SignInPages_AreGermanAndEnglish(string path)
    {
        using var site = new AccountSite();

        var german = (await site.NewBrowser().Page(path)).Document;
        var english = (await site.NewBrowser(english: true).Page(path)).Document;

        Assert.StartsWith("de", german.DocumentElement.GetAttribute("lang"));
        Assert.Equal("en", english.DocumentElement.GetAttribute("lang"));
        Assert.NotEqual(Heading(german), Heading(english));
    }

    // T11
    [Theory]
    [InlineData("/account")]
    [InlineData("/account/children")]
    public async Task Get_SignedInPages_AreGermanAndEnglish(string path)
    {
        using var site = new AccountSite();
        var german = await site.SignedIn(Email);
        var english = await site.SignedIn("john.sample@example.org", english: true);

        var de = (await german.Page(path)).Document;
        var en = (await english.Page(path)).Document;

        Assert.NotEqual(Heading(de), Heading(en));
    }

    // T12: password rules come from Identity and must be translated too.
    [Fact]
    public async Task Register_WeakPassword_ExplainsInTheChosenLanguage()
    {
        using var site = new AccountSite();

        var german = await site.NewBrowser().Submit("/account/register", "register-form",
            AccountSite.RegisterFields(Email, "abc"));
        var english = await site.NewBrowser(english: true).Submit("/account/register", "register-form",
            AccountSite.RegisterFields(Email, "abc"));

        var de = german.Document.ById("register-error").Text();
        Assert.NotEqual(de, english.Document.ById("register-error").Text());
        Assert.DoesNotContain("Passwords must", de);
        Assert.Empty(site.Rows("AspNetUsers"));
    }

    // T13
    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Login_OutsideDevelopment_SetsSecureHttpOnlySignInCookie(string environment)
    {
        using var site = new AccountSite(environment);

        var browser = await site.SignedIn(Email);

        var cookie = Assert.Single(browser.SetCookies, c => c.StartsWith(".AspNetCore.Identity.Application="));
        var parts = cookie.ToLowerInvariant().Split(';', StringSplitOptions.TrimEntries);
        Assert.Contains("secure", parts);
        Assert.Contains("httponly", parts);
        Assert.All(browser.SetCookies.Where(c => c.StartsWith(".AspNetCore.Antiforgery")),
            c => Assert.Contains("secure", c.ToLowerInvariant().Split(';', StringSplitOptions.TrimEntries)));
    }

    // T14
    [Theory]
    [InlineData("/account/register")]
    [InlineData("/account/login")]
    [InlineData("/account/logout")]
    [InlineData("/account")]
    [InlineData("/account/children")]
    [InlineData("/account/children/edit")]
    [InlineData("/account/children/delete")]
    [InlineData("/account/consent/withdraw")]
    [InlineData("/account/export")]
    [InlineData("/account/delete")]
    public async Task Post_WithoutAntiforgeryToken_IsRefused(string path)
    {
        using var site = new AccountSite();
        var browser = await site.SignedIn(Email);

        var response = await browser.Post(path, new Dictionary<string, string> { ["password"] = AccountSite.Password });

        Assert.Equal(HttpStatusCode.BadRequest, response.Status);
        Assert.Single(site.Rows("AspNetUsers"));
    }

    // T15: without a database the site runs and account pages are off.
    [Fact]
    public async Task Get_WithoutConnectionString_AccountPagesAreOff()
    {
        using var host = WebTestHost.Start("Normal");

        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/account/register")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/")).StatusCode);
    }

    private static string Heading(AngleSharp.Html.Dom.IHtmlDocument page)
    {
        var heading = page.QuerySelector("main h1")?.TextContent.Trim();
        Assert.False(string.IsNullOrEmpty(heading));
        return heading!;
    }
}
