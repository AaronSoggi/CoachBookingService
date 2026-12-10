using CoachBooking.Web.Data;
using CoachBooking.Web.Domain;
using CoachBooking.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CoachBooking.Web.Services;

public record JourneySummary(
    int Id,
    string From,
    string To,
    DateTime DepartureTime,
    DateTime ArrivalTime,
    decimal Price,
    string CoachName,
    CoachType CoachType,
    int SeatsLeft,
    JourneyStatus Status)
{
    public bool CanBook => Status == JourneyStatus.Scheduled && SeatsLeft > 0;
}

public record SeatState(string Label, bool Available);

/// <summary>Everything the seat picker needs. Served as JSON to the JavaScript seat map.</summary>
public record SeatMap(int JourneyId, int SeatsPerRow, decimal SingleFare, decimal ReturnFare, int MaxSeats, IReadOnlyList<SeatState> Seats);

public interface IJourneyService
{
    Task<IReadOnlyList<string>> GetStationsAsync(CancellationToken ct);
    Task<IReadOnlyList<JourneySummary>> SearchAsync(string from, string to, DateOnly dateFrom, DateOnly dateTo, CancellationToken ct);
    Task<JourneySummary> GetAsync(int journeyId, CancellationToken ct);
    Task<SeatMap> GetSeatMapAsync(int journeyId, CancellationToken ct);
}

public class JourneyService(AppDbContext db, Clock clock, IOptions<BookingOptions> options) : IJourneyService
{
    private const int MaxSearchDays = 31;
    private readonly BookingOptions _options = options.Value;

    public async Task<IReadOnlyList<string>> GetStationsAsync(CancellationToken ct)
    {
        var from = db.Journeys.Where(j => j.Status != JourneyStatus.Cancelled).Select(j => j.From);
        var to = db.Journeys.Where(j => j.Status != JourneyStatus.Cancelled).Select(j => j.To);

        return await from.Union(to).OrderBy(s => s).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<JourneySummary>> SearchAsync(string from, string to, DateOnly dateFrom, DateOnly dateTo, CancellationToken ct)
    {
        if (dateTo < dateFrom)
        {
            throw new BookingRuleException("The 'to' date must be on or after the 'from' date.");
        }

        if (dateTo.DayNumber - dateFrom.DayNumber > MaxSearchDays)
        {
            throw new BookingRuleException($"Please search a range of {MaxSearchDays} days or fewer.");
        }

        // Never show journeys that have already left, even if the range includes today.
        var start = dateFrom.ToDateTime(TimeOnly.MinValue);
        var now = clock.LocalNow;
        if (start < now)
        {
            start = now;
        }

        var end = dateTo.AddDays(1).ToDateTime(TimeOnly.MinValue);

        return await SummaryQuery()
            .Where(j => j.From == from && j.To == to && j.DepartureTime >= start && j.DepartureTime < end)
            .Where(j => j.Status != JourneyStatus.Cancelled)
            .OrderBy(j => j.DepartureTime)
            .Select(ToSummary)
            .ToListAsync(ct);
    }

    public async Task<JourneySummary> GetAsync(int journeyId, CancellationToken ct) =>
        await SummaryQuery()
            .Where(j => j.Id == journeyId && j.Status != JourneyStatus.Cancelled)
            .Select(ToSummary)
            .FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("That journey wasn't found.");

    public async Task<SeatMap> GetSeatMapAsync(int journeyId, CancellationToken ct)
    {
        var journey = await db.Journeys
            .AsNoTracking()
            .Where(j => j.Id == journeyId && j.Status != JourneyStatus.Cancelled)
            .Select(j => new { j.Id, j.Price, j.Coach!.SeatCount, j.Status, j.DepartureTime })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("That journey wasn't found.");

        var taken = (await db.BookingSeats
                .Where(s => s.JourneyId == journeyId)
                .Select(s => s.SeatLabel)
                .ToListAsync(ct))
            .ToHashSet();

        // A journey that can't be booked shows every seat as unavailable.
        var bookable = journey.Status == JourneyStatus.Scheduled
            && journey.DepartureTime > clock.LocalNow.AddMinutes(_options.CutoffMinutes);

        var seats = SeatLayout.AllSeats(journey.SeatCount)
            .Select(label => new SeatState(label, bookable && !taken.Contains(label)))
            .ToList();

        return new SeatMap(
            journey.Id,
            SeatLayout.SeatsPerRow,
            PriceCalculator.Total(journey.Price, TicketType.Single, 1, _options.ReturnMultiplier),
            PriceCalculator.Total(journey.Price, TicketType.Return, 1, _options.ReturnMultiplier),
            _options.MaxSeatsPerBooking,
            seats);
    }

    private IQueryable<Journey> SummaryQuery() => db.Journeys.AsNoTracking();

    private static readonly System.Linq.Expressions.Expression<Func<Journey, JourneySummary>> ToSummary = j =>
        new JourneySummary(
            j.Id,
            j.From,
            j.To,
            j.DepartureTime,
            j.ArrivalTime,
            j.Price,
            j.Coach!.Name,
            j.Coach.Type,
            j.Coach.SeatCount - j.BookedSeats.Count,
            j.Status);
}
