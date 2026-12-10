using CoachBooking.Web.Domain;

namespace CoachBooking.Tests.Unit;

public class SeatLayoutTests
{
    [Fact]
    public void Seats_run_front_to_back_in_rows_of_four()
    {
        string[] expected = ["1A", "1B", "1C", "1D", "2A", "2B", "2C", "2D", "3A", "3B"];

        Assert.Equal(expected, SeatLayout.AllSeats(10));
    }

    [Theory]
    [InlineData("1A", true)]
    [InlineData("3B", true)]
    [InlineData("3b", true)]    // case doesn't matter
    [InlineData(" 2D ", true)]  // nor does whitespace
    [InlineData("3C", false)]   // past the last seat of a 10-seat coach
    [InlineData("0A", false)]
    [InlineData("1E", false)]
    [InlineData("01A", false)]  // no leading zeros
    [InlineData("A1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Validates_seat_labels(string? label, bool expected)
    {
        Assert.Equal(expected, SeatLayout.IsValid(label, seatCount: 10));
    }

    [Fact]
    public void A_49_seat_coach_ends_at_13A()
    {
        Assert.Equal("13A", SeatLayout.AllSeats(49)[^1]);
    }
}

public class PriceCalculatorTests
{
    [Theory]
    [InlineData(TicketType.Single, 1, "10.00")]
    [InlineData(TicketType.Single, 3, "30.00")]
    [InlineData(TicketType.Return, 1, "11.00")]
    [InlineData(TicketType.Return, 2, "22.00")]
    public void Prices_singles_and_returns(TicketType type, int seats, string expected)
    {
        Assert.Equal(decimal.Parse(expected), PriceCalculator.Total(10m, type, seats, returnMultiplier: 1.1m));
    }

    [Fact]
    public void Rounds_to_pence()
    {
        // 8.50 × 1.1 = 9.35 exactly; 8.55 × 1.1 = 9.405, which rounds up to 9.41.
        Assert.Equal(9.41m, PriceCalculator.Total(8.55m, TicketType.Return, 1, 1.1m));
    }

    [Fact]
    public void Rejects_zero_seats()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PriceCalculator.Total(10m, TicketType.Single, 0, 1.1m));
    }
}
