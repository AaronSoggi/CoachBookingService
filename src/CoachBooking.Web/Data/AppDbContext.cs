using CoachBooking.Web.Domain;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CoachBooking.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Coach> Coaches => Set<Coach>();
    public DbSet<Journey> Journeys => Set<Journey>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<BookingSeat> BookingSeats => Set<BookingSeat>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder); // Identity tables

        builder.Entity<ApplicationUser>(user =>
        {
            user.Property(u => u.FirstName).HasMaxLength(50);
            user.Property(u => u.LastName).HasMaxLength(50);
        });

        builder.Entity<Coach>(coach =>
        {
            coach.Property(c => c.Name).HasMaxLength(60);
            coach.Property(c => c.Type).HasConversion<string>().HasMaxLength(20);
        });

        builder.Entity<Journey>(journey =>
        {
            journey.Property(j => j.From).HasMaxLength(60);
            journey.Property(j => j.To).HasMaxLength(60);
            journey.Property(j => j.Price).HasPrecision(10, 2);
            journey.Property(j => j.Status).HasConversion<string>().HasMaxLength(20);

            // Search filters on route and departure time.
            journey.HasIndex(j => new { j.From, j.To, j.DepartureTime });

            journey.HasOne(j => j.Coach)
                .WithMany(c => c.Journeys)
                .HasForeignKey(j => j.CoachId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Booking>(booking =>
        {
            booking.Property(b => b.Reference).HasMaxLength(12);
            booking.HasIndex(b => b.Reference).IsUnique();
            booking.Property(b => b.TicketType).HasConversion<string>().HasMaxLength(10);
            booking.Property(b => b.Status).HasConversion<string>().HasMaxLength(20);
            booking.Property(b => b.TotalPrice).HasPrecision(10, 2);
            booking.Property(b => b.SeatSummary).HasMaxLength(200);

            booking.HasOne(b => b.Customer)
                .WithMany()
                .HasForeignKey(b => b.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            booking.HasOne(b => b.Journey)
                .WithMany()
                .HasForeignKey(b => b.JourneyId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<BookingSeat>(seat =>
        {
            seat.Property(s => s.SeatLabel).HasMaxLength(4);

            // The key rule: a seat on a journey can only be held once.
            seat.HasIndex(s => new { s.JourneyId, s.SeatLabel }).IsUnique();

            seat.HasOne(s => s.Booking)
                .WithMany(b => b.Seats)
                .HasForeignKey(s => s.BookingId)
                .OnDelete(DeleteBehavior.Cascade);

            seat.HasOne<Journey>()
                .WithMany(j => j.BookedSeats)
                .HasForeignKey(s => s.JourneyId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
