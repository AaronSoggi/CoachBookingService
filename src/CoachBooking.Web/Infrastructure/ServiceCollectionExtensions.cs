using CoachBooking.Web.Data;
using CoachBooking.Web.Domain;
using CoachBooking.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoachBooking.Web.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddCoachBooking(this IServiceCollection services)
    {
        services.AddOptions<BookingOptions>()
            .BindConfiguration(BookingOptions.SectionName)
            .ValidateDataAnnotations()
            .Validate(o => TimeZoneInfo.TryFindSystemTimeZoneById(o.TimeZone, out _), "Booking:TimeZone isn't a recognised time zone.")
            .ValidateOnStart();

        services.AddOptions<SeedOptions>().BindConfiguration(SeedOptions.SectionName);

        // Provider chosen when the context is created, so tests can switch to SQLite through configuration.
        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            var connectionString = config.GetConnectionString("CoachBooking")
                ?? throw new InvalidOperationException("Connection string 'CoachBooking' is missing.");

            if (string.Equals(config["Database:Provider"], "Sqlite", StringComparison.OrdinalIgnoreCase))
            {
                options.UseSqlite(connectionString);
            }
            else
            {
                options.UseSqlServer(connectionString);
            }
        });

        services.AddIdentity<ApplicationUser, IdentityRole>(identity =>
            {
                identity.User.RequireUniqueEmail = true;
                identity.Password.RequiredLength = 8;
                identity.Lockout.MaxFailedAccessAttempts = 5;
                identity.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.ConfigureApplicationCookie(cookie =>
        {
            cookie.LoginPath = "/account/login";
            cookie.LogoutPath = "/account/logout";
            cookie.AccessDeniedPath = "/account/access-denied";
            cookie.Cookie.HttpOnly = true;
            cookie.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            cookie.SlidingExpiration = true;
        });

        services.AddControllersWithViews(mvc =>
        {
            // Every form POST must carry the anti-forgery token (protects against CSRF).
            mvc.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
            mvc.Filters.Add<NotFoundExceptionFilter>();
        });

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<Clock>();
        services.AddScoped<IJourneyService, JourneyService>();
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<DbInitializer>();
        services.AddHealthChecks();

        return services;
    }
}
