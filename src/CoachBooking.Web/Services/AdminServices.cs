using ClosedXML.Excel;
using CoachBooking.Web.Data;
using CoachBooking.Web.Domain;
using CoachBooking.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CoachBooking.Web.Services;

public record CoachRow(int Id, string Name, CoachType Type, int SeatCount, bool IsActive, int UpcomingJourneys);

public record JourneyRow(
    int Id, string From, string To, DateTime DepartureTime, DateTime ArrivalTime,
    decimal Price, int CoachId, string CoachName, int SeatCount, int SeatsBooked, JourneyStatus Status);

public record CustomerRow(string Id, string FullName, string Email, string? PhoneNumber, int Bookings);

public record DashboardStats(int UpcomingJourneys, int BookingsToday, int SeatsSoldNext7Days, decimal RevenueNext7Days);

public record CoachInput(string Name, CoachType Type, int SeatCount);

public record JourneyInput(int CoachId, string From, string To, DateTime DepartureTime, DateTime ArrivalTime, decimal Price);

public interface IAdminService
{
    Task<DashboardStats> GetDashboardAsync(CancellationToken ct);

    Task<IReadOnlyList<CoachRow>> GetCoachesAsync(CancellationToken ct);
    Task<CoachRow> GetCoachAsync(int id, CancellationToken ct);
    Task<int> CreateCoachAsync(CoachInput input, CancellationToken ct);
    Task UpdateCoachAsync(int id, CoachInput input, CancellationToken ct);
    Task SetCoachActiveAsync(int id, bool active, CancellationToken ct);

    Task<PagedResult<JourneyRow>> GetJourneysAsync(DateOnly? from, bool includePast, int page, int pageSize, CancellationToken ct);
    Task<JourneyRow> GetJourneyAsync(int id, CancellationToken ct);
    Task<int> CreateJourneyAsync(JourneyInput input, CancellationToken ct);
    Task UpdateJourneyAsync(int id, JourneyInput input, CancellationToken ct);
    Task SetJourneyStatusAsync(int id, JourneyStatus status, CancellationToken ct);

    Task<PagedResult<CustomerRow>> GetCustomersAsync(string? search, int page, int pageSize, CancellationToken ct);

    /// <summary>Exports bookings departing in a date range to an Excel file.</summary>
    Task<byte[]> ExportBookingsAsync(DateOnly from, DateOnly to, CancellationToken ct);
}

public class AdminService(AppDbContext db, Clock clock, ILogger<AdminService> logger) : IAdminService
{
    public async Task<DashboardStats> GetDashboardAsync(CancellationToken ct)
    {
        var now = clock.LocalNow;
        var weekAhead = now.AddDays(7);
        var todayStartUtc = DateTime.SpecifyKind(clock.UtcNow.Date, DateTimeKind.Utc);

        var upcoming = await db.Journeys.CountAsync(j => j.Status == JourneyStatus.Scheduled && j.DepartureTime > now, ct);
        var bookingsToday = await db.Bookings.CountAsync(b => b.CreatedAtUtc >= todayStartUtc, ct);

        var nextWeek = db.Bookings.Where(b =>
            b.Status == BookingStatus.Confirmed && b.Journey!.DepartureTime > now && b.Journey.DepartureTime <= weekAhead);

        var seats = await nextWeek.SelectMany(b => b.Seats).CountAsync(ct);

        // Summing decimals isn't supported by SQLite, so total in memory (a week of bookings is small).
        var revenue = (await nextWeek.Select(b => b.TotalPrice).ToListAsync(ct)).Sum();

        return new DashboardStats(upcoming, bookingsToday, seats, revenue);
    }

    // ----- coaches -----

    public async Task<IReadOnlyList<CoachRow>> GetCoachesAsync(CancellationToken ct)
    {
        var now = clock.LocalNow;
        return await db.Coaches
            .AsNoTracking()
            .OrderByDescending(c => c.IsActive).ThenBy(c => c.Name)
            .Select(c => new CoachRow(c.Id, c.Name, c.Type, c.SeatCount, c.IsActive,
                c.Journeys.Count(j => j.DepartureTime > now && j.Status != JourneyStatus.Cancelled)))
            .ToListAsync(ct);
    }

    public async Task<CoachRow> GetCoachAsync(int id, CancellationToken ct) =>
        (await GetCoachesAsync(ct)).FirstOrDefault(c => c.Id == id)
        ?? throw new NotFoundException("That coach wasn't found.");

    public async Task<int> CreateCoachAsync(CoachInput input, CancellationToken ct)
    {
        var coach = new Coach { Name = input.Name.Trim(), Type = input.Type, SeatCount = input.SeatCount };
        db.Coaches.Add(coach);
        await db.SaveChangesAsync(ct);
        return coach.Id;
    }

    public async Task UpdateCoachAsync(int id, CoachInput input, CancellationToken ct)
    {
        var coach = await db.Coaches.FindAsync([id], ct) ?? throw new NotFoundException("That coach wasn't found.");

        if (input.SeatCount < coach.SeatCount)
        {
            // Shrinking a coach could remove seats people have already booked.
            var now = clock.LocalNow;
            var bookedLabels = await db.BookingSeats
                .Where(s => db.Journeys.Any(j => j.Id == s.JourneyId && j.CoachId == id && j.DepartureTime > now))
                .Select(s => s.SeatLabel)
                .ToListAsync(ct);

            var outOfRange = bookedLabels.Where(l => !SeatLayout.IsValid(l, input.SeatCount)).Distinct().ToList();
            if (outOfRange.Count > 0)
            {
                throw new BookingRuleException(
                    $"Can't reduce to {input.SeatCount} seats: seats {string.Join(", ", outOfRange.Take(5))} are booked on upcoming journeys.");
            }
        }

        coach.Name = input.Name.Trim();
        coach.Type = input.Type;
        coach.SeatCount = input.SeatCount;
        await db.SaveChangesAsync(ct);
    }

    public async Task SetCoachActiveAsync(int id, bool active, CancellationToken ct)
    {
        var coach = await db.Coaches.FindAsync([id], ct) ?? throw new NotFoundException("That coach wasn't found.");
        coach.IsActive = active;
        await db.SaveChangesAsync(ct);
    }

    // ----- journeys -----

    public async Task<PagedResult<JourneyRow>> GetJourneysAsync(DateOnly? from, bool includePast, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Journeys.AsNoTracking();

        if (from is { } date)
        {
            var start = date.ToDateTime(TimeOnly.MinValue);
            query = query.Where(j => j.DepartureTime >= start);
        }
        else if (!includePast)
        {
            var now = clock.LocalNow;
            query = query.Where(j => j.DepartureTime > now);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(j => j.DepartureTime)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(j => new JourneyRow(j.Id, j.From, j.To, j.DepartureTime, j.ArrivalTime, j.Price,
                j.CoachId, j.Coach!.Name, j.Coach.SeatCount, j.BookedSeats.Count, j.Status))
            .ToListAsync(ct);

        return new PagedResult<JourneyRow>(items, page, pageSize, total);
    }

    public async Task<JourneyRow> GetJourneyAsync(int id, CancellationToken ct) =>
        await db.Journeys.AsNoTracking()
            .Where(j => j.Id == id)
            .Select(j => new JourneyRow(j.Id, j.From, j.To, j.DepartureTime, j.ArrivalTime, j.Price,
                j.CoachId, j.Coach!.Name, j.Coach.SeatCount, j.BookedSeats.Count, j.Status))
            .FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("That journey wasn't found.");

    public async Task<int> CreateJourneyAsync(JourneyInput input, CancellationToken ct)
    {
        await ValidateJourneyAsync(input, excludeId: null, ct);

        var journey = new Journey
        {
            CoachId = input.CoachId,
            From = input.From.Trim(),
            To = input.To.Trim(),
            DepartureTime = input.DepartureTime,
            ArrivalTime = input.ArrivalTime,
            Price = input.Price
        };

        db.Journeys.Add(journey);
        await db.SaveChangesAsync(ct);
        return journey.Id;
    }

    public async Task UpdateJourneyAsync(int id, JourneyInput input, CancellationToken ct)
    {
        var journey = await db.Journeys.FindAsync([id], ct) ?? throw new NotFoundException("That journey wasn't found.");
        await ValidateJourneyAsync(input, excludeId: id, ct);

        if (input.CoachId != journey.CoachId && await db.BookingSeats.AnyAsync(s => s.JourneyId == id, ct))
        {
            throw new BookingRuleException("This journey already has bookings, so its coach can't be changed.");
        }

        journey.CoachId = input.CoachId;
        journey.From = input.From.Trim();
        journey.To = input.To.Trim();
        journey.DepartureTime = input.DepartureTime;
        journey.ArrivalTime = input.ArrivalTime;
        journey.Price = input.Price; // existing bookings keep the price they paid

        await db.SaveChangesAsync(ct);
    }

    public async Task SetJourneyStatusAsync(int id, JourneyStatus status, CancellationToken ct)
    {
        var journey = await db.Journeys.FindAsync([id], ct) ?? throw new NotFoundException("That journey wasn't found.");
        journey.Status = status;

        if (status == JourneyStatus.Cancelled)
        {
            // Cancelling a journey cancels its bookings and frees their seats.
            var bookings = await db.Bookings
                .Include(b => b.Seats)
                .Where(b => b.JourneyId == id && b.Status == BookingStatus.Confirmed)
                .ToListAsync(ct);

            foreach (var booking in bookings)
            {
                booking.Status = BookingStatus.Cancelled;
                booking.CancelledAtUtc = clock.UtcNow;
                db.BookingSeats.RemoveRange(booking.Seats);
            }

            logger.LogInformation("Journey {JourneyId} cancelled with {Count} bookings", id, bookings.Count);
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task ValidateJourneyAsync(JourneyInput input, int? excludeId, CancellationToken ct)
    {
        if (string.Equals(input.From.Trim(), input.To.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new BookingRuleException("Departure and arrival stations must be different.");
        }

        if (input.ArrivalTime <= input.DepartureTime)
        {
            throw new BookingRuleException("Arrival must be after departure.");
        }

        if (!await db.Coaches.AnyAsync(c => c.Id == input.CoachId && c.IsActive, ct))
        {
            throw new BookingRuleException("Please choose an active coach.");
        }

        // A coach can't be in two places at once.
        var clash = await db.Journeys.AnyAsync(j =>
            j.CoachId == input.CoachId &&
            j.Status != JourneyStatus.Cancelled &&
            j.DepartureTime < input.ArrivalTime &&
            input.DepartureTime < j.ArrivalTime &&
            (excludeId == null || j.Id != excludeId), ct);

        if (clash)
        {
            throw new BookingRuleException("That coach is already on another journey at that time.");
        }
    }

    // ----- customers -----

    public async Task<PagedResult<CustomerRow>> GetCustomersAsync(string? search, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var customerRoleId = await db.Roles.Where(r => r.Name == Roles.Customer).Select(r => r.Id).FirstOrDefaultAsync(ct);
        var query = db.Users.AsNoTracking()
            .Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == customerRoleId));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(u => u.Email!.Contains(term) || u.LastName.Contains(term) || u.FirstName.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(u => u.LastName).ThenBy(u => u.FirstName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new CustomerRow(u.Id, u.FirstName + " " + u.LastName, u.Email ?? string.Empty, u.PhoneNumber,
                db.Bookings.Count(b => b.CustomerId == u.Id)))
            .ToListAsync(ct);

        return new PagedResult<CustomerRow>(items, page, pageSize, total);
    }

    // ----- export -----

    public async Task<byte[]> ExportBookingsAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var start = from.ToDateTime(TimeOnly.MinValue);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);

        var rows = await db.Bookings.AsNoTracking()
            .Where(b => b.Journey!.DepartureTime >= start && b.Journey.DepartureTime < end)
            .OrderBy(b => b.Journey!.DepartureTime)
            .Select(b => new
            {
                b.Reference,
                b.Journey!.From,
                b.Journey.To,
                b.Journey.DepartureTime,
                Customer = b.Customer!.FirstName + " " + b.Customer.LastName,
                Email = b.Customer.Email,
                b.TicketType,
                b.SeatSummary,
                b.TotalPrice,
                b.Status
            })
            .ToListAsync(ct);

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Bookings");

        string[] headers = ["Reference", "From", "To", "Departure", "Customer", "Email", "Ticket", "Seats", "Total (£)", "Status"];
        for (var c = 0; c < headers.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = headers[c];
        }

        var row = 2;
        foreach (var r in rows)
        {
            sheet.Cell(row, 1).Value = r.Reference;
            sheet.Cell(row, 2).Value = r.From;
            sheet.Cell(row, 3).Value = r.To;
            sheet.Cell(row, 4).Value = r.DepartureTime;
            sheet.Cell(row, 5).Value = r.Customer;
            sheet.Cell(row, 6).Value = r.Email ?? string.Empty;
            sheet.Cell(row, 7).Value = r.TicketType.ToString();
            sheet.Cell(row, 8).Value = r.SeatSummary;
            sheet.Cell(row, 9).Value = r.TotalPrice;
            sheet.Cell(row, 10).Value = r.Status.ToString();
            row++;
        }

        var header = sheet.Range(1, 1, 1, headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8EEF7");
        sheet.Column(4).Style.DateFormat.Format = "dd/MM/yyyy HH:mm";
        sheet.Column(9).Style.NumberFormat.Format = "0.00";
        sheet.SheetView.FreezeRows(1);
        sheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
