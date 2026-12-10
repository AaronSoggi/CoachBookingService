using CoachBooking.Web.Domain;
using CoachBooking.Web.Infrastructure;
using CoachBooking.Web.Models;
using CoachBooking.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoachBooking.Web.Areas.Admin.Controllers;

/// <summary>Base for every admin page: Admin role only, lives under /admin.</summary>
[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
public abstract class AdminControllerBase : Controller
{
    protected void Success(string message) => TempData[Flash.Success] = message;
    protected void Error(string message) => TempData[Flash.Error] = message;
}

public class DashboardController(IAdminService admin) : AdminControllerBase
{
    /// <summary>View: Areas/Admin/Views/Dashboard/Index.cshtml (model: DashboardStats).</summary>
    public async Task<IActionResult> Index(CancellationToken ct) => View(await admin.GetDashboardAsync(ct));
}

public class CoachesController(IAdminService admin) : AdminControllerBase
{
    /// <summary>View: Areas/Admin/Views/Coaches/Index.cshtml (model: IReadOnlyList&lt;CoachRow&gt;).</summary>
    public async Task<IActionResult> Index(CancellationToken ct) => View(await admin.GetCoachesAsync(ct));

    /// <summary>View: Areas/Admin/Views/Coaches/Form.cshtml (model: CoachFormViewModel), shared by create and edit.</summary>
    public IActionResult Create() => View("Form", new CoachFormViewModel());

    [HttpPost]
    public async Task<IActionResult> Create(CoachFormViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View("Form", model);

        await admin.CreateCoachAsync(new CoachInput(model.Name, model.Type, model.SeatCount), ct);
        Success($"Coach '{model.Name}' added.");
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var coach = await admin.GetCoachAsync(id, ct);
        return View("Form", new CoachFormViewModel { Id = coach.Id, Name = coach.Name, Type = coach.Type, SeatCount = coach.SeatCount });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, CoachFormViewModel model, CancellationToken ct)
    {
        model.Id = id;
        if (!ModelState.IsValid) return View("Form", model);

        try
        {
            await admin.UpdateCoachAsync(id, new CoachInput(model.Name, model.Type, model.SeatCount), ct);
            Success($"Coach '{model.Name}' updated.");
            return RedirectToAction(nameof(Index));
        }
        catch (BookingRuleException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View("Form", model);
        }
    }

    [HttpPost]
    public async Task<IActionResult> SetActive(int id, bool active, CancellationToken ct)
    {
        await admin.SetCoachActiveAsync(id, active, ct);
        Success(active ? "Coach reactivated." : "Coach retired. It won't be offered for new journeys.");
        return RedirectToAction(nameof(Index));
    }
}

public class JourneysController(IAdminService admin) : AdminControllerBase
{
    /// <summary>View: Areas/Admin/Views/Journeys/Index.cshtml (model: AdminJourneysViewModel).</summary>
    public async Task<IActionResult> Index(DateOnly? from, bool includePast = false, int page = 1, CancellationToken ct = default) =>
        View(new AdminJourneysViewModel
        {
            From = from,
            IncludePast = includePast,
            Results = await admin.GetJourneysAsync(from, includePast, page, 25, ct)
        });

    /// <summary>View: Areas/Admin/Views/Journeys/Form.cshtml (model: JourneyFormViewModel), shared by create and edit.</summary>
    public async Task<IActionResult> Create(CancellationToken ct) =>
        View("Form", await WithCoachesAsync(new JourneyFormViewModel(), ct));

    [HttpPost]
    public async Task<IActionResult> Create(JourneyFormViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View("Form", await WithCoachesAsync(model, ct));

        try
        {
            await admin.CreateJourneyAsync(ToInput(model), ct);
            Success($"Journey {model.From} → {model.To} added.");
            return RedirectToAction(nameof(Index));
        }
        catch (BookingRuleException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View("Form", await WithCoachesAsync(model, ct));
        }
    }

    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var j = await admin.GetJourneyAsync(id, ct);
        var model = new JourneyFormViewModel
        {
            Id = j.Id, CoachId = j.CoachId, From = j.From, To = j.To,
            DepartureTime = j.DepartureTime, ArrivalTime = j.ArrivalTime, Price = j.Price
        };

        return View("Form", await WithCoachesAsync(model, ct));
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, JourneyFormViewModel model, CancellationToken ct)
    {
        model.Id = id;
        if (!ModelState.IsValid) return View("Form", await WithCoachesAsync(model, ct));

        try
        {
            await admin.UpdateJourneyAsync(id, ToInput(model), ct);
            Success("Journey updated.");
            return RedirectToAction(nameof(Index));
        }
        catch (BookingRuleException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View("Form", await WithCoachesAsync(model, ct));
        }
    }

    /// <summary>Suspend, reinstate or cancel a journey. Cancelling also cancels its bookings.</summary>
    [HttpPost]
    public async Task<IActionResult> SetStatus(int id, JourneyStatus status, CancellationToken ct)
    {
        await admin.SetJourneyStatusAsync(id, status, ct);
        Success(status switch
        {
            JourneyStatus.Cancelled => "Journey cancelled, along with its bookings.",
            JourneyStatus.Suspended => "Journey suspended. Customers can see it but can't book.",
            _ => "Journey reinstated."
        });
        return RedirectToAction(nameof(Index));
    }

    private async Task<JourneyFormViewModel> WithCoachesAsync(JourneyFormViewModel model, CancellationToken ct)
    {
        model.Coaches = (await admin.GetCoachesAsync(ct)).Where(c => c.IsActive || c.Id == model.CoachId).ToList();
        return model;
    }

    private static JourneyInput ToInput(JourneyFormViewModel m) =>
        new(m.CoachId!.Value, m.From, m.To, m.DepartureTime!.Value, m.ArrivalTime!.Value, m.Price);
}

public class BookingsController(IBookingService bookings, IAdminService admin, Clock clock) : AdminControllerBase
{
    /// <summary>View: Areas/Admin/Views/Bookings/Index.cshtml (model: AdminBookingsViewModel).</summary>
    public async Task<IActionResult> Index(string? search, DateOnly? date, BookingStatus? status, int page = 1, CancellationToken ct = default) =>
        View(new AdminBookingsViewModel
        {
            Search = search,
            Date = date,
            Status = status,
            Results = await bookings.SearchAsync(search, date, status, page, 25, ct)
        });

    [HttpPost]
    public async Task<IActionResult> Cancel(string reference, CancellationToken ct)
    {
        await bookings.CancelAsAdminAsync(reference, ct);
        Success($"Booking {reference} cancelled.");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Downloads bookings departing between two dates as an Excel file (defaults to the next 30 days).</summary>
    public async Task<IActionResult> Export(DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var start = from ?? clock.Today;
        var end = to ?? start.AddDays(30);

        if (end < start)
        {
            Error("The end date must be on or after the start date.");
            return RedirectToAction(nameof(Index));
        }

        var file = await admin.ExportBookingsAsync(start, end, ct);
        return File(file, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"bookings-{start:yyyy-MM-dd}-to-{end:yyyy-MM-dd}.xlsx");
    }
}

public class CustomersController(IAdminService admin) : AdminControllerBase
{
    /// <summary>View: Areas/Admin/Views/Customers/Index.cshtml (model: AdminCustomersViewModel).</summary>
    public async Task<IActionResult> Index(string? search, int page = 1, CancellationToken ct = default) =>
        View(new AdminCustomersViewModel { Search = search, Results = await admin.GetCustomersAsync(search, page, 25, ct) });
}
