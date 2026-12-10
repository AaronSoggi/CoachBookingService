using CoachBooking.Web.Data;
using CoachBooking.Web.Domain;
using CoachBooking.Web.Infrastructure;
using CoachBooking.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CoachBooking.Tests.Services;

/// <summary>
/// A fresh in-memory SQLite database per test, with the clock frozen at
/// 09:00 on Monday 5 January 2026 (UK time = UTC in winter).
/// </summary>
public sealed class TestDb : IDisposable
{
    public static readonly DateTime Now = new(2026, 1, 5, 9, 0, 0);

    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public TestDb()
    {
        _connection.Open(); // the database lives as long as this connection
        using var db = NewContext();
        db.Database.EnsureCreated();
    }

    public BookingOptions Options { get; } = new();
    public Clock Clock => new(new FixedTimeProvider(new DateTimeOffset(Now, TimeSpan.Zero)), Microsoft.Extensions.Options.Options.Create(Options));

    public AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    public BookingService Bookings(AppDbContext db) =>
        new(db, Journeys(db), Clock, Microsoft.Extensions.Options.Options.Create(Options), NullLogger<BookingService>.Instance);

    public JourneyService Journeys(AppDbContext db) =>
        new(db, Clock, Microsoft.Extensions.Options.Options.Create(Options));

    public AdminService Admin(AppDbContext db) =>
        new(db, Clock, NullLogger<AdminService>.Instance);

    public void Dispose() => _connection.Dispose();

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

/// <summary>Known test data: an 8-seat coach (1A–2D), two customers and journeys in different states.</summary>
public sealed class Seeded
{
    public const string Alice = "alice";
    public const string Bob = "bob";

    public int Coach { get; private init; }
    public int Upcoming { get; private init; }      // in 3 days, £10
    public int DepartsSoon { get; private init; }   // in 10 minutes (inside the booking cut-off)
    public int Tomorrow { get; private init; }      // in 20 hours (inside the cancellation window)
    public int Suspended { get; private init; }
    public int CancelledJourney { get; private init; }

    public static Seeded Into(AppDbContext db)
    {
        db.Users.AddRange(
            new ApplicationUser { Id = Alice, UserName = "alice@example.com", Email = "alice@example.com", FirstName = "Alice", LastName = "Able" },
            new ApplicationUser { Id = Bob, UserName = "bob@example.com", Email = "bob@example.com", FirstName = "Bob", LastName = "Baker" });

        var coach = new Coach { Name = "Test Coach", Type = CoachType.SingleDecker, SeatCount = 8 };
        db.Coaches.Add(coach);

        Journey Make(TimeSpan fromNow, JourneyStatus status = JourneyStatus.Scheduled) => new()
        {
            Coach = coach,
            From = "Manchester",
            To = "London",
            DepartureTime = TestDb.Now + fromNow,
            ArrivalTime = TestDb.Now + fromNow + TimeSpan.FromHours(4),
            Price = 10m,
            Status = status
        };

        var upcoming = Make(TimeSpan.FromDays(3));
        var soon = Make(TimeSpan.FromMinutes(10));
        var tomorrow = Make(TimeSpan.FromHours(20));
        var suspended = Make(TimeSpan.FromDays(4), JourneyStatus.Suspended);
        var cancelled = Make(TimeSpan.FromDays(5), JourneyStatus.Cancelled);

        db.Journeys.AddRange(upcoming, soon, tomorrow, suspended, cancelled);
        db.SaveChanges();

        return new Seeded
        {
            Coach = coach.Id,
            Upcoming = upcoming.Id,
            DepartsSoon = soon.Id,
            Tomorrow = tomorrow.Id,
            Suspended = suspended.Id,
            CancelledJourney = cancelled.Id
        };
    }
}
