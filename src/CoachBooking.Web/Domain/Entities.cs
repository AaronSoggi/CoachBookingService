using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;

namespace CoachBooking.Web.Domain;

/// <summary>Customers and admins. Passwords are hashed by ASP.NET Core Identity.</summary>
public class ApplicationUser : IdentityUser
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;

    public string FullName => $"{FirstName} {LastName}".Trim();
}

public static class Roles
{
    public const string Customer = "Customer";
    public const string Admin = "Admin";
}

public enum CoachType
{
    SingleDecker,
    DoubleDecker,
    Executive
}

public class Coach
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public CoachType Type { get; set; }
    public int SeatCount { get; set; }

    /// <summary>Retired coaches are hidden from new journeys but kept for history.</summary>
    public bool IsActive { get; set; } = true;

    public List<Journey> Journeys { get; set; } = [];
}

public enum JourneyStatus
{
    Scheduled,

    /// <summary>Temporarily unavailable: shown in search but can't be booked.</summary>
    Suspended,

    /// <summary>Called off: hidden from search, and its bookings are cancelled.</summary>
    Cancelled
}

/// <summary>A scheduled coach trip (the original app called this a coach schedule).</summary>
public class Journey
{
    public int Id { get; set; }
    public int CoachId { get; set; }
    public Coach? Coach { get; set; }

    public required string From { get; set; }
    public required string To { get; set; }

    /// <summary>Local UK time.</summary>
    public DateTime DepartureTime { get; set; }
    public DateTime ArrivalTime { get; set; }

    /// <summary>Price of a single ticket for one seat.</summary>
    public decimal Price { get; set; }

    public JourneyStatus Status { get; set; } = JourneyStatus.Scheduled;

    public List<BookingSeat> BookedSeats { get; set; } = [];
}

public enum TicketType
{
    Single,
    Return
}

public enum BookingStatus
{
    Confirmed,
    Cancelled
}

public class Booking
{
    private const string ReferenceAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public int Id { get; set; }
    public required string Reference { get; set; }

    public required string CustomerId { get; set; }
    public ApplicationUser? Customer { get; set; }

    public int JourneyId { get; set; }
    public Journey? Journey { get; set; }

    public TicketType TicketType { get; set; }
    public decimal TotalPrice { get; set; }
    public BookingStatus Status { get; set; } = BookingStatus.Confirmed;

    /// <summary>Seat labels at the time of booking, e.g. "3A, 3B". Kept after cancellation for history.</summary>
    public required string SeatSummary { get; set; }

    public DateTime CreatedAtUtc { get; set; }
    public DateTime? CancelledAtUtc { get; set; }

    /// <summary>Seats currently held. Removed on cancellation so they can be booked again.</summary>
    public List<BookingSeat> Seats { get; set; } = [];

    public static string NewReference() => "CB-" + RandomNumberGenerator.GetString(ReferenceAlphabet, 6);
}

/// <summary>
/// One seat held by a booking. A unique index on (JourneyId, SeatLabel) means the
/// database itself guarantees a seat can never be sold twice.
/// </summary>
public class BookingSeat
{
    public int Id { get; set; }
    public int BookingId { get; set; }
    public Booking? Booking { get; set; }
    public int JourneyId { get; set; }
    public required string SeatLabel { get; set; }
}
