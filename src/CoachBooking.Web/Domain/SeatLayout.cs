namespace CoachBooking.Web.Domain;

/// <summary>
/// Seat numbering for a coach: rows of four (A–B, aisle, C–D), numbered from the front,
/// so a 49-seat coach runs 1A, 1B, 1C, 1D, 2A … 13A.
/// </summary>
public static class SeatLayout
{
    public const int SeatsPerRow = 4;
    private static readonly char[] Letters = ['A', 'B', 'C', 'D'];

    public static IReadOnlyList<string> AllSeats(int seatCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seatCount);

        var seats = new List<string>(seatCount);
        for (var i = 0; i < seatCount; i++)
        {
            seats.Add($"{i / SeatsPerRow + 1}{Letters[i % SeatsPerRow]}");
        }

        return seats;
    }

    public static bool IsValid(string? label, int seatCount) =>
        TryGetIndex(label, out var index) && index < seatCount;

    /// <summary>Normalises user input such as " 3a " to "3A".</summary>
    public static string Normalise(string label) => label.Trim().ToUpperInvariant();

    private static bool TryGetIndex(string? label, out int index)
    {
        index = -1;

        if (string.IsNullOrWhiteSpace(label))
        {
            return false;
        }

        label = Normalise(label);
        var letter = Array.IndexOf(Letters, label[^1]);

        if (letter < 0 || !int.TryParse(label[..^1], out var row) || row < 1 || label[..^1] != row.ToString())
        {
            return false;
        }

        index = (row - 1) * SeatsPerRow + letter;
        return true;
    }
}

/// <summary>Ticket pricing, kept from the original app: a return costs the single fare × a multiplier.</summary>
public static class PriceCalculator
{
    public static decimal Total(decimal singleFare, TicketType ticketType, int seats, decimal returnMultiplier)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(singleFare);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seats);

        var perSeat = ticketType == TicketType.Return ? singleFare * returnMultiplier : singleFare;
        return Math.Round(perSeat * seats, 2, MidpointRounding.AwayFromZero);
    }
}
