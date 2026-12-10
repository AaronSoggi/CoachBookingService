using System.ComponentModel.DataAnnotations;
using CoachBooking.Web.Domain;
using CoachBooking.Web.Services;

namespace CoachBooking.Web.Models;

// ===== Search & journeys =====

public class SearchViewModel
{
    [Required, Display(Name = "From")]
    public string? From { get; set; }

    [Required, Display(Name = "To")]
    public string? To { get; set; }

    [Required, DataType(DataType.Date), Display(Name = "Leaving from")]
    public DateOnly? DateFrom { get; set; }

    [Required, DataType(DataType.Date), Display(Name = "Leaving by")]
    public DateOnly? DateTo { get; set; }

    /// <summary>Stations for the From/To dropdowns.</summary>
    public IReadOnlyList<string> Stations { get; set; } = [];
}

public class SearchResultsViewModel
{
    public required SearchViewModel Search { get; init; }
    public IReadOnlyList<JourneySummary> Results { get; init; } = [];
}

public class JourneyDetailsViewModel
{
    public required JourneySummary Journey { get; init; }

    /// <summary>JSON endpoint the seat-map JavaScript loads (see SeatMap).</summary>
    public required string SeatMapUrl { get; init; }

    /// <summary>Where the seat map sends the customer when they continue: add journeyId, ticketType and seats.</summary>
    public required string CheckoutUrl { get; init; }
}

// ===== Booking =====

public class CheckoutViewModel
{
    public required Quote Quote { get; init; }
}

public class MyBookingsViewModel
{
    public IReadOnlyList<BookingSummary> Upcoming { get; init; } = [];
    public IReadOnlyList<BookingSummary> Past { get; init; } = [];
}

public class BookingDetailsViewModel
{
    public required BookingSummary Booking { get; init; }
    public bool CanCancel { get; init; }
    public int CancellationHours { get; init; }
}

// ===== Account =====

public class RegisterViewModel
{
    [Required, StringLength(50), Display(Name = "First name")]
    public string FirstName { get; set; } = string.Empty;

    [Required, StringLength(50), Display(Name = "Last name")]
    public string LastName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = string.Empty;

    [Phone, Display(Name = "Phone number")]
    public string? PhoneNumber { get; set; }

    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 8)]
    public string Password { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "The passwords don't match."), Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}

public class LoginViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Display(Name = "Remember me")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

public class ProfileViewModel
{
    [Required, StringLength(50), Display(Name = "First name")]
    public string FirstName { get; set; } = string.Empty;

    [Required, StringLength(50), Display(Name = "Last name")]
    public string LastName { get; set; } = string.Empty;

    [Phone, Display(Name = "Phone number")]
    public string? PhoneNumber { get; set; }

    /// <summary>Shown but not editable.</summary>
    public string Email { get; set; } = string.Empty;
}

// ===== Admin =====

public class CoachFormViewModel
{
    public int? Id { get; set; }

    [Required, StringLength(60)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public CoachType Type { get; set; }

    [Range(4, 90), Display(Name = "Number of seats")]
    public int SeatCount { get; set; } = 49;
}

public class JourneyFormViewModel
{
    public int? Id { get; set; }

    [Required, Display(Name = "Coach")]
    public int? CoachId { get; set; }

    [Required, StringLength(60)]
    public string From { get; set; } = string.Empty;

    [Required, StringLength(60)]
    public string To { get; set; } = string.Empty;

    [Required, Display(Name = "Departs")]
    public DateTime? DepartureTime { get; set; }

    [Required, Display(Name = "Arrives")]
    public DateTime? ArrivalTime { get; set; }

    [Range(0.01, 1000), Display(Name = "Single fare (£)")]
    public decimal Price { get; set; }

    /// <summary>Active coaches for the dropdown.</summary>
    public IReadOnlyList<CoachRow> Coaches { get; set; } = [];
}

public class AdminBookingsViewModel
{
    public string? Search { get; init; }
    public DateOnly? Date { get; init; }
    public BookingStatus? Status { get; init; }
    public required PagedResult<BookingSummary> Results { get; init; }
}

public class AdminJourneysViewModel
{
    public DateOnly? From { get; init; }
    public bool IncludePast { get; init; }
    public required PagedResult<JourneyRow> Results { get; init; }
}

public class AdminCustomersViewModel
{
    public string? Search { get; init; }
    public required PagedResult<CustomerRow> Results { get; init; }
}
