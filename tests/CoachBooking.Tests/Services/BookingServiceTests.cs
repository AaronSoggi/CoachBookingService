using CoachBooking.Web.Domain;
using CoachBooking.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CoachBooking.Tests.Services;

public sealed class BookingServiceTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private readonly Seeded _data;

    public BookingServiceTests()
    {
        using var db = _testDb.NewContext();
        _data = Seeded.Into(db);
    }

    public void Dispose() => _testDb.Dispose();

    [Fact]
    public async Task Booking_seats_saves_them_and_prices_the_ticket()
    {
        await using var db = _testDb.NewContext();

        var booking = await _testDb.Bookings(db).CreateAsync(Seeded.Alice, _data.Upcoming, TicketType.Return, ["1A", "1B"], default);

        Assert.StartsWith("CB-", booking.Reference);
        Assert.Equal(22.00m, booking.TotalPrice); // £10 × 1.1 return × 2 seats
        Assert.Equal("1A, 1B", booking.Seats);
        Assert.Equal(2, await db.BookingSeats.CountAsync(s => s.JourneyId == _data.Upcoming));
    }

    [Fact]
    public async Task Seat_input_is_tidied_and_put_in_order()
    {
        await using var db = _testDb.NewContext();

        var booking = await _testDb.Bookings(db).CreateAsync(Seeded.Alice, _data.Upcoming, TicketType.Single, [" 2b", "1a", "1A"], default);

        Assert.Equal("1A, 2B", booking.Seats);
    }

    [Fact]
    public async Task A_seat_that_is_already_booked_cannot_be_booked_again()
    {
        await using (var db = _testDb.NewContext())
        {
            await _testDb.Bookings(db).CreateAsync(Seeded.Alice, _data.Upcoming, TicketType.Single, ["1A"], default);
        }

        await using var db2 = _testDb.NewContext();
        var ex = await Assert.ThrowsAsync<SeatsTakenException>(() =>
            _testDb.Bookings(db2).CreateAsync(Seeded.Bob, _data.Upcoming, TicketType.Single, ["1A", "1B"], default));

        Assert.Equal(new[] { "1A" }, ex.Seats);
    }

    [Fact]
    public async Task The_database_itself_refuses_a_duplicate_seat()
    {
        // The last line of defence if two requests pass the availability check at the same moment.
        await using var db = _testDb.NewContext();
        await _testDb.Bookings(db).CreateAsync(Seeded.Alice, _data.Upcoming, TicketType.Single, ["1A"], default);

        var bookingId = await db.Bookings.Select(b => b.Id).FirstAsync();
        db.BookingSeats.Add(new BookingSeat { BookingId = bookingId, JourneyId = _data.Upcoming, SeatLabel = "1A" });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Theory]
    [InlineData("3A")]  // the coach only has 8 seats (1A–2D)
    [InlineData("1E")]
    [InlineData("Z9")]
    public async Task Seats_that_do_not_exist_are_rejected(string seat)
    {
        await using var db = _testDb.NewContext();

        await Assert.ThrowsAsync<BookingRuleException>(() =>
            _testDb.Bookings(db).CreateAsync(Seeded.Alice, _data.Upcoming, TicketType.Single, [seat], default));
    }

    [Fact]
    public async Task Booking_more_than_the_maximum_seats_is_rejected()
    {
        await using var db = _testDb.NewContext();

        await Assert.ThrowsAsync<BookingRuleException>(() =>
            _testDb.Bookings(db).CreateAsync(Seeded.Alice, _data.Upcoming, TicketType.Single,
                ["1A", "1B", "1C", "1D", "2A", "2B", "2C"], default));
    }

    [Fact]
    public async Task At_least_one_seat_is_needed()
    {
        await using var db = _testDb.NewContext();

        await Assert.ThrowsAsync<BookingRuleException>(() =>
            _testDb.Bookings(db).CreateAsync(Seeded.Alice, _data.Upcoming, TicketType.Single, [], default));
    }

    [Fact]
    public async Task Suspended_journeys_cannot_be_booked()
    {
        await using var db = _testDb.NewContext();

        await Assert.ThrowsAsync<BookingRuleException>(() =>
            _testDb.Bookings(db).CreateAsync(Seeded.Alice, _data.Suspended, TicketType.Single, ["1A"], default));
    }

    [Fact]
    public async Task Booking_closes_shortly_before_departure()
    {
        await using var db = _testDb.NewContext();

        await Assert.ThrowsAsync<BookingRuleException>(() =>
            _testDb.Bookings(db).CreateAsync(Seeded.Alice, _data.DepartsSoon, TicketType.Single, ["1A"], default));
    }

    [Fact]
    public async Task Cancelled_journeys_are_not_found()
    {
        await using var db = _testDb.NewContext();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            _testDb.Bookings(db).CreateAsync(Seeded.Alice, _data.CancelledJourney, TicketType.Single, ["1A"], default));
    }

    [Fact]
    public async Task Cancelling_frees_the_seats_for_someone_else()
    {
        await using var db = _testDb.NewContext();
        var bookings = _testDb.Bookings(db);
        var booking = await bookings.CreateAsync(Seeded.Alice, _data.Upcoming, TicketType.Single, ["1A"], default);

        await bookings.CancelForCustomerAsync(Seeded.Alice, booking.Reference, default);
        var rebooked = await bookings.CreateAsync(Seeded.Bob, _data.Upcoming, TicketType.Single, ["1A"], default);

        Assert.Equal("1A", rebooked.Seats);
        var cancelled = await bookings.GetForCustomerAsync(Seeded.Alice, booking.Reference, default);
        Assert.Equal(BookingStatus.Cancelled, cancelled.Status);
        Assert.Equal("1A", cancelled.Seats); // history is kept
    }

    [Fact]
    public async Task Customers_cannot_see_or_cancel_each_others_bookings()
    {
        await using var db = _testDb.NewContext();
        var bookings = _testDb.Bookings(db);
        var booking = await bookings.CreateAsync(Seeded.Alice, _data.Upcoming, TicketType.Single, ["1A"], default);

        await Assert.ThrowsAsync<NotFoundException>(() => bookings.GetForCustomerAsync(Seeded.Bob, booking.Reference, default));
        await Assert.ThrowsAsync<NotFoundException>(() => bookings.CancelForCustomerAsync(Seeded.Bob, booking.Reference, default));
    }

    [Fact]
    public async Task Customers_cannot_cancel_inside_the_cancellation_window()
    {
        await using var db = _testDb.NewContext();
        var bookings = _testDb.Bookings(db);
        var booking = await bookings.CreateAsync(Seeded.Alice, _data.Tomorrow, TicketType.Single, ["1A"], default);

        await Assert.ThrowsAsync<BookingRuleException>(() => bookings.CancelForCustomerAsync(Seeded.Alice, booking.Reference, default));
    }

    [Fact]
    public async Task Admins_can_cancel_any_time()
    {
        await using var db = _testDb.NewContext();
        var bookings = _testDb.Bookings(db);
        var booking = await bookings.CreateAsync(Seeded.Alice, _data.Tomorrow, TicketType.Single, ["1A"], default);

        await bookings.CancelAsAdminAsync(booking.Reference, default);

        Assert.Equal(BookingStatus.Cancelled, (await bookings.GetForCustomerAsync(Seeded.Alice, booking.Reference, default)).Status);
    }

    [Fact]
    public async Task Admin_search_finds_bookings_by_customer_surname()
    {
        await using var db = _testDb.NewContext();
        var bookings = _testDb.Bookings(db);
        await bookings.CreateAsync(Seeded.Alice, _data.Upcoming, TicketType.Single, ["1A"], default);
        await bookings.CreateAsync(Seeded.Bob, _data.Upcoming, TicketType.Single, ["1B"], default);

        var results = await bookings.SearchAsync("Baker", null, null, page: 1, pageSize: 10, default);

        var only = Assert.Single(results.Items);
        Assert.Equal("bob@example.com", only.CustomerEmail);
    }
}
