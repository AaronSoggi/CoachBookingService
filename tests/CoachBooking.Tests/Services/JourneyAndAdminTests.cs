using CoachBooking.Web.Domain;
using CoachBooking.Web.Infrastructure;
using CoachBooking.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace CoachBooking.Tests.Services;

public sealed class JourneyAndAdminTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private readonly Seeded _data;

    public JourneyAndAdminTests()
    {
        using var db = _testDb.NewContext();
        _data = Seeded.Into(db);
    }

    public void Dispose() => _testDb.Dispose();

    private static readonly DateOnly Today = DateOnly.FromDateTime(TestDb.Now);

    [Fact]
    public async Task Search_returns_bookable_and_suspended_journeys_but_not_cancelled_ones()
    {
        await using var db = _testDb.NewContext();

        var results = await _testDb.Journeys(db).SearchAsync("Manchester", "London", Today, Today.AddDays(7), default);

        Assert.DoesNotContain(results, j => j.Id == _data.CancelledJourney);
        Assert.Contains(results, j => j.Id == _data.Suspended && !j.CanBook);
        Assert.Contains(results, j => j.Id == _data.Upcoming && j.CanBook);
    }

    [Fact]
    public async Task Search_rejects_a_backwards_date_range()
    {
        await using var db = _testDb.NewContext();

        await Assert.ThrowsAsync<BookingRuleException>(() =>
            _testDb.Journeys(db).SearchAsync("Manchester", "London", Today.AddDays(3), Today, default));
    }

    [Fact]
    public async Task Seat_map_shows_booked_seats_as_unavailable_and_counts_seats_left()
    {
        await using var db = _testDb.NewContext();
        await _testDb.Bookings(db).CreateAsync(Seeded.Alice, _data.Upcoming, TicketType.Single, ["1A", "2D"], default);

        var map = await _testDb.Journeys(db).GetSeatMapAsync(_data.Upcoming, default);
        var summary = await _testDb.Journeys(db).GetAsync(_data.Upcoming, default);

        Assert.Equal(8, map.Seats.Count);
        Assert.False(map.Seats.Single(s => s.Label == "1A").Available);
        Assert.True(map.Seats.Single(s => s.Label == "1B").Available);
        Assert.Equal(11.00m, map.ReturnFare);
        Assert.Equal(6, summary.SeatsLeft);
    }

    [Fact]
    public async Task Suspended_journey_seat_map_has_nothing_available()
    {
        await using var db = _testDb.NewContext();

        var map = await _testDb.Journeys(db).GetSeatMapAsync(_data.Suspended, default);

        Assert.DoesNotContain(map.Seats, s => s.Available);
    }

    [Fact]
    public async Task Cancelling_a_journey_cancels_its_bookings_and_frees_the_seats()
    {
        await using var db = _testDb.NewContext();
        await _testDb.Bookings(db).CreateAsync(Seeded.Alice, _data.Upcoming, TicketType.Single, ["1A"], default);

        await _testDb.Admin(db).SetJourneyStatusAsync(_data.Upcoming, JourneyStatus.Cancelled, default);

        Assert.All(await db.Bookings.Where(b => b.JourneyId == _data.Upcoming).ToListAsync(),
            b => Assert.Equal(BookingStatus.Cancelled, b.Status));
        Assert.False(await db.BookingSeats.AnyAsync(s => s.JourneyId == _data.Upcoming));
    }

    [Fact]
    public async Task A_coach_cannot_be_on_two_journeys_at_once()
    {
        await using var db = _testDb.NewContext();
        var departs = TestDb.Now.AddDays(3).AddHours(1); // overlaps the seeded "upcoming" journey

        await Assert.ThrowsAsync<BookingRuleException>(() => _testDb.Admin(db).CreateJourneyAsync(
            new JourneyInput(_data.Coach, "Leeds", "York", departs, departs.AddHours(1), 5m), default));
    }

    [Fact]
    public async Task Editing_a_journey_does_not_clash_with_itself()
    {
        await using var db = _testDb.NewContext();
        var journey = await _testDb.Admin(db).GetJourneyAsync(_data.Upcoming, default);

        await _testDb.Admin(db).UpdateJourneyAsync(_data.Upcoming,
            new JourneyInput(journey.CoachId, journey.From, journey.To, journey.DepartureTime, journey.ArrivalTime, 12m), default);

        Assert.Equal(12m, (await _testDb.Admin(db).GetJourneyAsync(_data.Upcoming, default)).Price);
    }

    [Fact]
    public async Task A_coach_cannot_shrink_below_seats_that_are_booked()
    {
        await using var db = _testDb.NewContext();
        await _testDb.Bookings(db).CreateAsync(Seeded.Alice, _data.Upcoming, TicketType.Single, ["2D"], default);

        await Assert.ThrowsAsync<BookingRuleException>(() =>
            _testDb.Admin(db).UpdateCoachAsync(_data.Coach, new CoachInput("Test Coach", CoachType.SingleDecker, 4), default));
    }

    [Fact]
    public async Task Excel_export_produces_a_workbook()
    {
        await using var db = _testDb.NewContext();
        await _testDb.Bookings(db).CreateAsync(Seeded.Alice, _data.Upcoming, TicketType.Single, ["1A"], default);

        var file = await _testDb.Admin(db).ExportBookingsAsync(Today, Today.AddDays(7), default);

        // .xlsx files are zip archives, which start with "PK".
        Assert.True(file.Length > 100);
        Assert.Equal((byte)'P', file[0]);
        Assert.Equal((byte)'K', file[1]);
    }
}
