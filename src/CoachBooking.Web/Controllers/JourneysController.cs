using CoachBooking.Web.Infrastructure;
using CoachBooking.Web.Models;
using CoachBooking.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace CoachBooking.Web.Controllers;

[Route("journeys")]
public class JourneysController(IJourneyService journeys) : Controller
{
    /// <summary>Search results. View: Views/Journeys/Search.cshtml (model: SearchResultsViewModel).</summary>
    [HttpGet("")]
    public async Task<IActionResult> Search([FromQuery] SearchViewModel search, CancellationToken ct)
    {
        search.Stations = await journeys.GetStationsAsync(ct);

        if (!ModelState.IsValid)
        {
            return View("~/Views/Home/Index.cshtml", search);
        }

        try
        {
            var results = await journeys.SearchAsync(search.From!, search.To!, search.DateFrom!.Value, search.DateTo!.Value, ct);
            return View(new SearchResultsViewModel { Search = search, Results = results });
        }
        catch (BookingRuleException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View("~/Views/Home/Index.cshtml", search);
        }
    }

    /// <summary>Journey page with the seat picker. View: Views/Journeys/Details.cshtml (model: JourneyDetailsViewModel).</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct) =>
        View(new JourneyDetailsViewModel
        {
            Journey = await journeys.GetAsync(id, ct),
            SeatMapUrl = Url.Action(nameof(Seats), new { id })!,
            CheckoutUrl = Url.Action(nameof(BookingsController.Checkout), "Bookings")!
        });

    /// <summary>
    /// Seat availability as JSON, for the seat-map JavaScript:
    /// { journeyId, seatsPerRow, singleFare, returnFare, maxSeats, seats: [{ label: "1A", available: true }, …] }
    /// </summary>
    [HttpGet("{id:int}/seats")]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> Seats(int id, CancellationToken ct) =>
        Json(await journeys.GetSeatMapAsync(id, ct));
}
