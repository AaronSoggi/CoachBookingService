using CoachBooking.Web.Infrastructure;
using CoachBooking.Web.Models;
using CoachBooking.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace CoachBooking.Web.Controllers;

public class HomeController(IJourneyService journeys, Clock clock) : Controller
{
    /// <summary>Home page with the journey search form. View: Views/Home/Index.cshtml (model: SearchViewModel).</summary>
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var today = clock.Today;
        return View(new SearchViewModel
        {
            DateFrom = today,
            DateTo = today.AddDays(7),
            Stations = await journeys.GetStationsAsync(ct)
        });
    }

    /// <summary>Friendly error pages (404, 500 …). View: Views/Home/StatusCode.cshtml (model: int).</summary>
    [Route("error/{code:int}")]
    public new IActionResult StatusCode(int code) => View("StatusCode", code);
}
