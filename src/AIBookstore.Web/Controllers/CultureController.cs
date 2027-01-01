using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

namespace AIBookstore.Web.Controllers;

/// <summary>The language switch. The cookie holds the culture only.</summary>
public sealed class CultureController : Controller
{
    [HttpPost("/culture")]
    [ValidateAntiForgeryToken]
    public IActionResult Set([FromForm] string? culture, [FromForm] string? returnUrl)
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

        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : "/");
    }
}
