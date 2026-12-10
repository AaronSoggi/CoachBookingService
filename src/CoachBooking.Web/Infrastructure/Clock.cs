using Microsoft.Extensions.Options;

namespace CoachBooking.Web.Infrastructure;

/// <summary>"Now" in UK local time, which is how journeys are timetabled. Wraps TimeProvider so tests can freeze it.</summary>
public class Clock(TimeProvider timeProvider, IOptions<BookingOptions> options)
{
    private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZone);

    public DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;
    public DateTime LocalNow => TimeZoneInfo.ConvertTimeFromUtc(UtcNow, _zone);
    public DateOnly Today => DateOnly.FromDateTime(LocalNow);
}

/// <summary>A request that breaks a booking rule (shown to the user as a validation message).</summary>
public class BookingRuleException(string message) : Exception(message);

/// <summary>Something that doesn't exist, or that this user isn't allowed to see. Returned as 404.</summary>
public class NotFoundException(string message) : Exception(message);

/// <summary>One or more chosen seats were taken by someone else first.</summary>
public class SeatsTakenException(IReadOnlyList<string> seats)
    : Exception($"Sorry, {string.Join(", ", seats)} {(seats.Count == 1 ? "has" : "have")} just been booked by someone else. Please choose again.")
{
    public IReadOnlyList<string> Seats { get; } = seats;
}

/// <summary>TempData keys for one-off success and error messages shown at the top of the next page.</summary>
public static class Flash
{
    public const string Success = "Success";
    public const string Error = "Error";
}
