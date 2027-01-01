using System.Security.Claims;
using AIBookstore.Application.Accounts;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

namespace AIBookstore.Web.Controllers;

/// <summary>The language switch. The cookie holds the culture only.</summary>
public sealed class CultureController : Controller
{
    [HttpPost("/culture")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Set([FromForm] string? culture, [FromForm] string? returnUrl)
    {
        // Only a value from the fixed list reaches the cookie.
        var chosen = SiteCultures.All.FirstOrDefault(c => c == culture);
        if (chosen is null) return BadRequest();

        Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(chosen)),
            new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddYears(1),
                HttpOnly = true,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Secure = Request.IsHttps
            });

        // A signed-in user keeps the choice for the next sign-in. Without accounts there is no service.
        if (Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            && HttpContext.RequestServices.GetService<IFamilyService>() is { } family)
        {
            await family.RememberCultureAsync(userId, chosen);
        }

        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : "/");
    }
}
