using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using AIBookstore.Application.Accounts;
using AIBookstore.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Localization;

namespace AIBookstore.Web.Controllers;

/// <summary>Design section 2. Nothing entered here is ever logged.</summary>
[Route("account")]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountController(
    UserManager<IdentityUser<Guid>> users,
    SignInManager<IdentityUser<Guid>> signIn,
    IEmailSender<IdentityUser<Guid>> mail,
    IFamilyService family,
    IStringLocalizer<Account> text,
    IConfiguration config) : Controller
{
    private const int MaxDisplayNameLength = 50;

    // Relaxed, so that the download stays readable; it is a JSON file, never part of a page.
    private static readonly JsonSerializerOptions ExportJson = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    [HttpGet("register")]
    public IActionResult Register() => View(new RegisterViewModel("", []));

    [HttpPost("register")]
    public async Task<IActionResult> Register(string? email, string? password, string? confirmPassword, string? adult)
    {
        email = email?.Trim() ?? "";
        var errors = new List<string>();
        if (email.Length > 254 || email.Any(char.IsWhiteSpace) || !new EmailAddressAttribute().IsValid(email)
            || email.Length == 0)
        {
            errors.Add(text["Identity_InvalidEmail"]);
        }

        if (string.IsNullOrEmpty(password) || password.Length > 128) errors.Add(text["PasswordLength"]);
        else if (password != confirmPassword) errors.Add(text["PasswordsDiffer"]);
        if (adult != "true") errors.Add(text["AdultRequired"]);
        if (errors.Count > 0) return View(new RegisterViewModel(email, errors));

        var user = new IdentityUser<Guid> { Id = Guid.NewGuid(), UserName = email, Email = email };
        var result = await users.CreateAsync(user, password!);
        if (!result.Succeeded)
        {
            // A known address gets the same answer as a new one, so nobody can probe for accounts.
            if (result.Errors.All(e => e.Code is "DuplicateUserName" or "DuplicateEmail")) return View("RegisterDone");
            return View(new RegisterViewModel(email, result.Errors.Select(e => e.Description).ToList()));
        }

        try
        {
            await mail.SendConfirmationLinkAsync(user, email, await ConfirmationLink(user));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Without the mail the account could never be used, so it is not kept.
            await users.DeleteAsync(user);
            return View(new RegisterViewModel(email, [text["MailFailed"]]));
        }

        return View("RegisterDone");
    }

    [HttpGet("confirm")]
    public async Task<IActionResult> Confirm(string? userId, string? code)
    {
        var confirmed = false;
        if (Guid.TryParse(userId, out _) && !string.IsNullOrEmpty(code)
            && await users.FindByIdAsync(userId!) is { } user)
        {
            try
            {
                var token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
                confirmed = (await users.ConfirmEmailAsync(user, token)).Succeeded;
            }
            catch (FormatException)
            {
                // A damaged link.
            }
        }

        ViewData["ReturnUrl"] = "/account/login";
        return View(confirmed);
    }

    [HttpGet("login")]
    public IActionResult Login(string? returnUrl) => View(new LoginViewModel("", returnUrl));

    [HttpPost("login")]
    public async Task<IActionResult> Login(string? email, string? password, string? returnUrl)
    {
        email = email?.Trim() ?? "";
        var user = email.Length == 0 ? null : await users.FindByEmailAsync(email);
        if (user is null) return View(new LoginViewModel(email, returnUrl, Failed: true));

        var result = await signIn.PasswordSignInAsync(user, password ?? "", isPersistent: false, lockoutOnFailure: true);
        if (result.IsLockedOut) return View(new LoginViewModel(email, returnUrl, Locked: true));
        if (!result.Succeeded) return View(new LoginViewModel(email, returnUrl, Failed: true));

        var culture = await family.UiCultureAsync(user.Id);
        if (culture is not null && SiteCultures.All.Contains(culture))
        {
            Response.Cookies.Append(
                CookieRequestCultureProvider.DefaultCookieName,
                CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
                new CookieOptions
                {
                    SameSite = SameSiteMode.Lax, Secure = Request.IsHttps, IsEssential = true, HttpOnly = true,
                    Expires = DateTimeOffset.UtcNow.AddYears(1)
                });
        }

        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/account");
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return LocalRedirect("/account/login");
    }

    [Authorize]
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var user = await users.GetUserAsync(User);
        return user is null ? await SignedOut() : await AccountPage(user);
    }

    [Authorize]
    [HttpPost("")]
    public async Task<IActionResult> Save(string? displayName)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return await SignedOut();

        var name = displayName?.Trim() ?? "";
        if (name.Length > MaxDisplayNameLength || name.Any(char.IsControl))
        {
            return await AccountPage(user, "DisplayNameInvalid");
        }

        await family.SaveProfileAsync(user.Id, name, System.Globalization.CultureInfo.CurrentUICulture.Name);
        return LocalRedirect("/account");
    }

    [Authorize]
    [HttpPost("export")]
    public async Task<IActionResult> Export()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return await SignedOut();

        var data = await family.ExportAsync(user.Id);
        var export = new
        {
            Account = new { user.Email, user.EmailConfirmed, data.DisplayName, data.UiCulture },
            data.Children,
            data.Consents
        };
        return File(JsonSerializer.SerializeToUtf8Bytes(export, ExportJson), "application/json", "aibookstore-export.json");
    }

    [Authorize]
    [HttpPost("delete")]
    public async Task<IActionResult> Delete(string? password)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return await SignedOut();

        var check = await signIn.CheckPasswordSignInAsync(user, password ?? "", lockoutOnFailure: true);
        if (!check.Succeeded) return await AccountPage(user, "WrongPassword");

        await family.StageAccountDeletionAsync(user.Id);
        var result = await users.DeleteAsync(user);
        if (!result.Succeeded) return StatusCode(StatusCodes.Status500InternalServerError);

        return await SignedOut();
    }

    private async Task<IActionResult> SignedOut()
    {
        await signIn.SignOutAsync();
        return LocalRedirect("/account/login");
    }

    private async Task<IActionResult> AccountPage(IdentityUser<Guid> user, string? errorKey = null)
    {
        ViewData["ReturnUrl"] = "/account";
        return View("Index", new AccountViewModel(user.Email ?? "", await family.DisplayNameAsync(user.Id) ?? "", errorKey));
    }

    // Site:BaseUrl, when set, keeps a forged Host header out of the mail.
    private async Task<string> ConfirmationLink(IdentityUser<Guid> user)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var baseUrl = config["Site:BaseUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl)) baseUrl = $"{Request.Scheme}://{Request.Host}{Request.PathBase}";

        return QueryHelpers.AddQueryString(baseUrl.TrimEnd('/') + "/account/confirm", new Dictionary<string, string?>
        {
            ["userId"] = user.Id.ToString(),
            ["code"] = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token))
        });
    }
}
