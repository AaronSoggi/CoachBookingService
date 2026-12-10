using System.ComponentModel.DataAnnotations;

namespace CoachBooking.Web.Infrastructure;

public class BookingOptions
{
    public const string SectionName = "Booking";

    /// <summary>A return ticket costs the single fare × this. The original app used 1.1.</summary>
    [Range(1.0, 3.0)]
    public decimal ReturnMultiplier { get; set; } = 1.1m;

    [Range(1, 20)]
    public int MaxSeatsPerBooking { get; set; } = 6;

    /// <summary>Bookings close this many minutes before departure.</summary>
    [Range(0, 1440)]
    public int CutoffMinutes { get; set; } = 30;

    /// <summary>Customers can cancel up to this many hours before departure.</summary>
    [Range(0, 168)]
    public int CancellationHours { get; set; } = 24;

    [Required]
    public string TimeZone { get; set; } = "Europe/London";
}

/// <summary>Accounts and sample data created on first run. Set passwords with user secrets.</summary>
public class SeedOptions
{
    public const string SectionName = "Seed";

    public string? AdminEmail { get; set; }
    public string? AdminPassword { get; set; }
    public string? DemoCustomerEmail { get; set; }
    public string? DemoCustomerPassword { get; set; }
    public bool SampleData { get; set; }
}
