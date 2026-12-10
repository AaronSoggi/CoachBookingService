using CoachBooking.Web.Data;
using CoachBooking.Web.Domain;
using CoachBooking.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CoachBooking.Web.Services;

public record BookingSummary(
    string Reference,
    string From,
    string To,
    DateTime DepartureTime,
    DateTime ArrivalTime,
    TicketType TicketType,
    string Seats,
    decimal TotalPrice,
    BookingStatus Status,
    DateTime CreatedAtUtc,
    string CustomerName,
    string CustomerEmail)
{
    public bool IsUpcoming(DateTime localNow) => Status == BookingStatus.Confirmed && DepartureTime > localNow;
}

public record Quote(JourneySummary Journey, TicketType TicketType, IReadOnlyList<string> Seats, decimal TotalPrice);

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public interface IBookingService
{
    /// <summary>Checks a seat selection and prices it, without booking. Used for the checkout page.</summary>
    Task<Quote> QuoteAsync(int journeyId, TicketType ticketType, IEnumerable<string> seats, CancellationToken ct);

    Task<BookingSummary> CreateAsync(string customerId, int journeyId, TicketType ticketType, IEnumerable<string> seats, CancellationToken ct);
    Task<IReadOnlyList<BookingSummary>> GetForCustomerAsync(string customerId, CancellationToken ct);
    Task<BookingSummary> GetForCustomerAsync(string customerId, string reference, CancellationToken ct);
    Task CancelForCustomerAsync(string customerId, string reference, CancellationToken ct);
    Task CancelAsAdminAsync(string reference, CancellationToken ct);
    Task<PagedResult<BookingSummary>> SearchAsync(string? search, DateOnly? departureDate, BookingStatus? status, int page, int pageSize, CancellationToken ct);
}

public class BookingService(
    AppDbContext db,
    IJourneyService journeys,
    Clock clock,
    IOptions<BookingOptions> options,
    ILogger<BookingService> logger) : IBookingService
{
    private readonly BookingOptions _options = options.Value;

    public async Task<Quote> QuoteAsync(int journeyId, TicketType ticketType, IEnumerable<string> seats, CancellationToken ct)
    {
        var (journey, labels) = await ValidateSelectionAsync(journeyId, seats, ct);
        var total = PriceCalculator.Total(journey.Price, ticketType, labels.Count, _options.ReturnMultiplier);

        return new Quote(journey, ticketType, labels, total);
    }

    public async Task<BookingSummary> CreateAsync(string customerId, int journeyId, TicketType ticketType, IEnumerable<string> seats, CancellationToken ct)
    {
        var quote = await QuoteAsync(journeyId, ticketType, seats, ct);

        var booking = new Booking
        {
            Reference = Booking.NewReference(),
            CustomerId = customerId,
            JourneyId = journeyId,
            TicketType = ticketType,
            TotalPrice = quote.TotalPrice,
            SeatSummary = string.Join(", ", quote.Seats),
            CreatedAtUtc = clock.UtcNow,
            Seats = quote.Seats.Select(label => new BookingSeat { JourneyId = journeyId, SeatLabel = label }).ToList()
        };

        db.Bookings.Add(booking);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            // Two people can pick the same free seat at the same moment. The unique index on
            // (JourneyId, SeatLabel) makes sure only one wins; tell the other which seats went.
            db.ChangeTracker.Clear();
            var taken = await TakenSeatsAsync(journeyId, quote.Seats, ct);

            if (taken.Count > 0)
            {
                throw new SeatsTakenException(taken);
            }

            logger.LogError(ex, "Failed to save booking for journey {JourneyId}", journeyId);
            throw;
        }

        logger.LogInformation("Booking {Reference} created: journey {JourneyId}, seats {Seats}", booking.Reference, journeyId, booking.SeatSummary);

        return await GetForCustomerAsync(customerId, booking.Reference, ct);
    }

    public async Task<IReadOnlyList<BookingSummary>> GetForCustomerAsync(string customerId, CancellationToken ct) =>
        await SummaryQuery()
            .Where(b => b.CustomerId == customerId)
            .OrderByDescending(b => b.Journey!.DepartureTime)
            .Select(ToSummary)
            .ToListAsync(ct);

    public async Task<BookingSummary> GetForCustomerAsync(string customerId, string reference, CancellationToken ct) =>
        await SummaryQuery()
            .Where(b => b.CustomerId == customerId && b.Reference == reference)
            .Select(ToSummary)
            .FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("That booking wasn't found.");

    public async Task CancelForCustomerAsync(string customerId, string reference, CancellationToken ct)
    {
        // Filtering by customer means one customer can never cancel another's booking.
        var booking = await LoadForCancelAsync(b => b.CustomerId == customerId && b.Reference == reference, ct);

        if (booking.Journey!.DepartureTime <= clock.LocalNow.AddHours(_options.CancellationHours))
        {
            throw new BookingRuleException(
                $"Bookings can only be cancelled online up to {_options.CancellationHours} hours before departure.");
        }

        await CancelAsync(booking, ct);
    }

    public async Task CancelAsAdminAsync(string reference, CancellationToken ct)
    {
        var booking = await LoadForCancelAsync(b => b.Reference == reference, ct);
        await CancelAsync(booking, ct);
    }

    public async Task<PagedResult<BookingSummary>> SearchAsync(
        string? search, DateOnly? departureDate, BookingStatus? status, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = SummaryQuery();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(b =>
                b.Reference.Contains(term) ||
                b.Customer!.Email!.Contains(term) ||
                b.Customer.LastName.Contains(term));
        }

        if (departureDate is { } date)
        {
            var start = date.ToDateTime(TimeOnly.MinValue);
            var end = start.AddDays(1);
            query = query.Where(b => b.Journey!.DepartureTime >= start && b.Journey.DepartureTime < end);
        }

        if (status is { } s)
        {
            query = query.Where(b => b.Status == s);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(b => b.Journey!.DepartureTime)
            .ThenBy(b => b.Reference)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(ToSummary)
            .ToListAsync(ct);

        return new PagedResult<BookingSummary>(items, page, pageSize, total);
    }

    // ----- helpers -----

    private async Task<(JourneySummary Journey, IReadOnlyList<string> Seats)> ValidateSelectionAsync(
        int journeyId, IEnumerable<string> seats, CancellationToken ct)
    {
        var journey = await journeys.GetAsync(journeyId, ct);

        if (journey.Status != JourneyStatus.Scheduled)
        {
            throw new BookingRuleException("This journey is temporarily unavailable. Please choose another.");
        }

        if (journey.DepartureTime <= clock.LocalNow.AddMinutes(_options.CutoffMinutes))
        {
            throw new BookingRuleException($"Online booking closes {_options.CutoffMinutes} minutes before departure.");
        }

        var labels = seats
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(SeatLayout.Normalise)
            .Distinct()
            .ToList();

        if (labels.Count == 0)
        {
            throw new BookingRuleException("Please choose at least one seat.");
        }

        if (labels.Count > _options.MaxSeatsPerBooking)
        {
            throw new BookingRuleException($"You can book up to {_options.MaxSeatsPerBooking} seats at a time.");
        }

        var seatCount = await db.Journeys.Where(j => j.Id == journeyId).Select(j => j.Coach!.SeatCount).FirstAsync(ct);
        var invalid = labels.Where(l => !SeatLayout.IsValid(l, seatCount)).ToList();

        if (invalid.Count > 0)
        {
            throw new BookingRuleException($"{string.Join(", ", invalid)} isn't a seat on this coach.");
        }

        var taken = await TakenSeatsAsync(journeyId, labels, ct);
        if (taken.Count > 0)
        {
            throw new SeatsTakenException(taken);
        }

        // Front-to-back, left-to-right order reads naturally on tickets ("3A, 3B").
        var order = SeatLayout.AllSeats(seatCount);
        labels.Sort((a, b) => IndexOf(order, a).CompareTo(IndexOf(order, b)));

        return (journey, labels);
    }

    private static int IndexOf(IReadOnlyList<string> list, string value)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == value) return i;
        }

        return -1;
    }

    private async Task<IReadOnlyList<string>> TakenSeatsAsync(int journeyId, IReadOnlyList<string> labels, CancellationToken ct) =>
        await db.BookingSeats
            .Where(s => s.JourneyId == journeyId && labels.Contains(s.SeatLabel))
            .Select(s => s.SeatLabel)
            .ToListAsync(ct);

    private async Task<Booking> LoadForCancelAsync(System.Linq.Expressions.Expression<Func<Booking, bool>> filter, CancellationToken ct) =>
        await db.Bookings
            .Include(b => b.Journey)
            .Include(b => b.Seats)
            .FirstOrDefaultAsync(filter, ct)
        ?? throw new NotFoundException("That booking wasn't found.");

    private async Task CancelAsync(Booking booking, CancellationToken ct)
    {
        if (booking.Status == BookingStatus.Cancelled)
        {
            return; // cancelling twice is harmless
        }

        booking.Status = BookingStatus.Cancelled;
        booking.CancelledAtUtc = clock.UtcNow;
        db.BookingSeats.RemoveRange(booking.Seats); // frees the seats for others

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Booking {Reference} cancelled", booking.Reference);
    }

    private IQueryable<Booking> SummaryQuery() => db.Bookings.AsNoTracking();

    private static readonly System.Linq.Expressions.Expression<Func<Booking, BookingSummary>> ToSummary = b =>
        new BookingSummary(
            b.Reference,
            b.Journey!.From,
            b.Journey.To,
            b.Journey.DepartureTime,
            b.Journey.ArrivalTime,
            b.TicketType,
            b.SeatSummary,
            b.TotalPrice,
            b.Status,
            b.CreatedAtUtc,
            b.Customer!.FirstName + " " + b.Customer.LastName,
            b.Customer.Email ?? string.Empty);
}
