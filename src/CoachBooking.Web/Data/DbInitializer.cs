using CoachBooking.Web.Domain;
using CoachBooking.Web.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CoachBooking.Web.Data;

/// <summary>Creates the database, roles, the admin account and (optionally) demo data on startup.</summary>
public class DbInitializer(
    AppDbContext db,
    IConfiguration configuration,
    RoleManager<IdentityRole> roleManager,
    UserManager<ApplicationUser> userManager,
    IOptions<SeedOptions> seedOptions,
    Clock clock,
    ILogger<DbInitializer> logger)
{
    private readonly SeedOptions _seed = seedOptions.Value;

    public async Task InitialiseAsync()
    {
        if (string.Equals(configuration["Database:Provider"], "Sqlite", StringComparison.OrdinalIgnoreCase) ||
            !db.Database.GetMigrations().Any())
        {
            await db.Database.EnsureCreatedAsync();
        }
        else
        {
            await db.Database.MigrateAsync();
        }

        foreach (var role in new[] { Roles.Admin, Roles.Customer })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        await EnsureUserAsync(_seed.AdminEmail, _seed.AdminPassword, Roles.Admin, "Site", "Admin");
        var demoCustomer = await EnsureUserAsync(_seed.DemoCustomerEmail, _seed.DemoCustomerPassword, Roles.Customer, "Demo", "Customer");

        if (_seed.SampleData && !await db.Coaches.AnyAsync())
        {
            await AddSampleDataAsync(demoCustomer);
        }
    }

    private async Task<ApplicationUser?> EnsureUserAsync(string? email, string? password, string role, string firstName, string lastName)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            if (role == Roles.Admin)
            {
                logger.LogWarning("No admin account configured. Set Seed:AdminEmail and Seed:AdminPassword (see README).");
            }

            return null;
        }

        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, FirstName = firstName, LastName = lastName };
            var result = await userManager.CreateAsync(user, password);

            if (!result.Succeeded)
            {
                logger.LogError("Couldn't create {Role} account: {Errors}", role, string.Join("; ", result.Errors.Select(e => e.Description)));
                return null;
            }
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            await userManager.AddToRoleAsync(user, role);
        }

        return user;
    }

    /// <summary>Two weeks of journeys on a few routes, starting tomorrow, so the site has something to search.</summary>
    private async Task AddSampleDataAsync(ApplicationUser? demoCustomer)
    {
        var coaches = new[]
        {
            new Coach { Name = "Northern Star", Type = CoachType.SingleDecker, SeatCount = 49 },
            new Coach { Name = "City Liner", Type = CoachType.DoubleDecker, SeatCount = 72 },
            new Coach { Name = "Premier Class", Type = CoachType.Executive, SeatCount = 32 }
        };
        db.Coaches.AddRange(coaches);

        // Each coach runs one route out in the morning and back in the afternoon, so it's never in two places at once.
        (string From, string To, TimeSpan Duration, decimal Price)[] routes =
        [
            ("Manchester", "London", TimeSpan.FromHours(4.5), 24.00m),
            ("Manchester", "Leeds", TimeSpan.FromHours(1.25), 8.50m),
            ("Nottingham", "Derby", TimeSpan.FromMinutes(40), 5.00m)
        ];

        var firstDay = clock.Today.AddDays(1);
        var journeys = new List<Journey>();

        for (var day = 0; day < 14; day++)
        {
            var date = firstDay.AddDays(day);

            for (var r = 0; r < routes.Length; r++)
            {
                var (from, to, duration, price) = routes[r];
                var outbound = date.ToDateTime(new TimeOnly(8, 0));
                var inbound = outbound + duration + TimeSpan.FromHours(2);

                journeys.Add(new Journey { Coach = coaches[r], From = from, To = to, DepartureTime = outbound, ArrivalTime = outbound + duration, Price = price });
                journeys.Add(new Journey { Coach = coaches[r], From = to, To = from, DepartureTime = inbound, ArrivalTime = inbound + duration, Price = price });
            }
        }

        db.Journeys.AddRange(journeys);
        await db.SaveChangesAsync();

        if (demoCustomer is not null)
        {
            var journey = journeys.First(j => j.From == "Manchester" && j.To == "London");
            db.Bookings.Add(new Booking
            {
                Reference = Booking.NewReference(),
                CustomerId = demoCustomer.Id,
                JourneyId = journey.Id,
                TicketType = TicketType.Single,
                TotalPrice = journey.Price * 2,
                SeatSummary = "3A, 3B",
                CreatedAtUtc = clock.UtcNow,
                Seats = [new BookingSeat { JourneyId = journey.Id, SeatLabel = "3A" }, new BookingSeat { JourneyId = journey.Id, SeatLabel = "3B" }]
            });
            await db.SaveChangesAsync();
        }

        logger.LogInformation("Added sample data: {Coaches} coaches, {Journeys} journeys", coaches.Length, journeys.Count);
    }
}
