using AIBookstore.Application.Accounts;
using AIBookstore.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace AIBookstore.Web.Controllers;

/// <summary>Child profiles. Ids travel in POST bodies only; a foreign id is "not found".</summary>
[Authorize]
[Route("account")]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FamilyController(
    UserManager<IdentityUser<Guid>> users,
    SignInManager<IdentityUser<Guid>> signIn,
    IFamilyService family,
    TimeProvider time) : Controller
{
    private const string ListUrl = "/account/children";

    private int CurrentYear => time.GetLocalNow().Year;

    [HttpGet("children")]
    public async Task<IActionResult> Index() =>
        await users.GetUserAsync(User) is { } user ? await Page(user.Id) : await SignedOut();

    [HttpPost("children")]
    public async Task<IActionResult> Add(string? nickname, string? birthYear, string? wording, string? consent)
    {
        if (await users.GetUserAsync(User) is not { } user) return await SignedOut();

        var input = ChildProfileRules.Validate(nickname, birthYear, wording, CurrentYear, out var error);
        if (input is null) return await Page(user.Id, "Error_" + error);

        var result = await family.AddAsync(user.Id, input, consent == "true");
        return result == ChildResult.Ok ? LocalRedirect(ListUrl) : await Page(user.Id, "Error_" + result);
    }

    [HttpPost("children/edit")]
    public async Task<IActionResult> Edit(Guid id, string? nickname, string? birthYear, string? wording)
    {
        if (await users.GetUserAsync(User) is not { } user) return await SignedOut();
        if (!await family.OwnsAsync(user.Id, id)) return NotFound();

        var input = ChildProfileRules.Validate(nickname, birthYear, wording, CurrentYear, out var error);
        if (input is null) return await Page(user.Id, "Error_" + error);

        return await family.UpdateAsync(user.Id, id, input) == ChildResult.Ok ? LocalRedirect(ListUrl) : NotFound();
    }

    [HttpPost("children/delete")]
    public async Task<IActionResult> Delete(Guid id, string? password)
    {
        if (await users.GetUserAsync(User) is not { } user) return await SignedOut();
        if (!await family.OwnsAsync(user.Id, id)) return NotFound();

        var check = await signIn.CheckPasswordSignInAsync(user, password ?? "", lockoutOnFailure: true);
        if (!check.Succeeded) return await Page(user.Id, "Error_Password");

        return await family.DeleteAsync(user.Id, id) == ChildResult.Ok ? LocalRedirect(ListUrl) : NotFound();
    }

    [HttpPost("consent/withdraw")]
    public async Task<IActionResult> Withdraw()
    {
        if (await users.GetUserAsync(User) is not { } user) return await SignedOut();

        await family.WithdrawConsentAsync(user.Id);
        return LocalRedirect(ListUrl);
    }

    private async Task<IActionResult> Page(Guid ownerId, string? errorKey = null)
    {
        ViewData["ReturnUrl"] = ListUrl;
        var model = new ChildrenViewModel(
            await family.ListAsync(ownerId), await family.HasConsentAsync(ownerId), CurrentYear, errorKey);
        return View("Index", model);
    }

    private async Task<IActionResult> SignedOut()
    {
        await signIn.SignOutAsync();
        return LocalRedirect("/account/login");
    }
}
