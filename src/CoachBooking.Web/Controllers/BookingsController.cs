using System.Security.Claims;
using CoachBooking.Web.Domain;
using CoachBooking.Web.Infrastructure;
using CoachBooking.Web.Models;
using CoachBooking.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CoachBooking.Web.Controllers;

/// <summary>Customer bookings. Signed-out customers are sent to log in and brought back afterwards.</summary>
[Authorize(Roles = Roles.Customer)]
[Route("bookings")]
public class BookingsController(IBookingService bookings, Clock clock, IOptions<BookingOptions> options) : Controller
{
    private string CustomerId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    /// <summary>
    /// Review and (demo) payment page. A GET so the selection survives the login redirect.
    /// Example: /bookings/checkout?journeyId=3&amp;ticketType=Return&amp;seats=4A&amp;seats=4B
    /// View: Views/Bookings/Checkout.cshtml (model: CheckoutViewModel).
    /// </summary>
    [HttpGet("checkout")]
    public async Task<IActionResult> Checkout(int journeyId, TicketType ticketType, [FromQuery] string[] seats, CancellationToken ct)
    {
        try
        {
            var quote = await bookings.QuoteAsync(journeyId, ticketType, seats, ct);
            return View(new CheckoutViewModel { Quote = quote });
        }
        catch (Exception ex) when (ex is BookingRuleException or SeatsTakenException)
        {
            TempData[Flash.Error] = ex.Message;
            return RedirectToAction(nameof(JourneysController.Details), "Journeys", new { id = journeyId });
        }
    }

    /// <summary>
    /// Confirms the booking. The checkout form posts journeyId, ticketType and seats (one hidden input per seat).
    /// No card details are collected or stored: payment is a demo step.
    /// </summary>
    [HttpPost("confirm")]
    public async Task<IActionResult> Confirm(int journeyId, TicketType ticketType, string[] seats, CancellationToken ct)
    {
        try
        {
            var booking = await bookings.CreateAsync(CustomerId, journeyId, ticketType, seats, ct);
            TempData[Flash.Success] = $"You're booked! Your reference is {booking.Reference}.";
            return RedirectToAction(nameof(Details), new { reference = booking.Reference });
        }
        catch (Exception ex) when (ex is BookingRuleException or SeatsTakenException)
        {
            TempData[Flash.Error] = ex.Message;
            return RedirectToAction(nameof(JourneysController.Details), "Journeys", new { id = journeyId });
        }
    }

    /// <summary>The customer's bookings. View: Views/Bookings/Index.cshtml (model: MyBookingsViewModel).</summary>
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var all = await bookings.GetForCustomerAsync(CustomerId, ct);
        var now = clock.LocalNow;

        return View(new MyBookingsViewModel
        {
            Upcoming = all.Where(b => b.IsUpcoming(now)).OrderBy(b => b.DepartureTime).ToList(),
            Past = all.Where(b => !b.IsUpcoming(now)).ToList()
        });
    }

    /// <summary>One booking. View: Views/Bookings/Details.cshtml (model: BookingDetailsViewModel).</summary>
    [HttpGet("{reference}")]
    public async Task<IActionResult> Details(string reference, CancellationToken ct)
    {
        var booking = await bookings.GetForCustomerAsync(CustomerId, reference, ct);
        var hours = options.Value.CancellationHours;

        return View(new BookingDetailsViewModel
        {
            Booking = booking,
            CanCancel = booking.Status == BookingStatus.Confirmed && booking.DepartureTime > clock.LocalNow.AddHours(hours),
            CancellationHours = hours
        });
    }

    [HttpPost("{reference}/cancel")]
    public async Task<IActionResult> Cancel(string reference, CancellationToken ct)
    {
        try
        {
            await bookings.CancelForCustomerAsync(CustomerId, reference, ct);
            TempData[Flash.Success] = $"Booking {reference} has been cancelled.";
        }
        catch (BookingRuleException ex)
        {
            TempData[Flash.Error] = ex.Message;
        }

        return RedirectToAction(nameof(Details), new { reference });
    }
}
