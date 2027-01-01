using Microsoft.AspNetCore.Mvc;

namespace AIBookstore.Web.Controllers;

/// <summary>Localised error pages. Takes the status code only; exception details are never read.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ErrorController : Controller
{
    // Any method: a failed POST is re-executed as a POST.
    [Route("/error/{code:int}")]
    public IActionResult Index(int code)
    {
        if (code is < 400 or > 599) code = StatusCodes.Status404NotFound;
        Response.StatusCode = code;
        return View(code);
    }
}
