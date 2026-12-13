# Roamline Coaches

[![CI](https://github.com/AaronSoggi/CoachBookingService/actions/workflows/ci.yml/badge.svg)](https://github.com/AaronSoggi/CoachBookingService/actions/workflows/ci.yml)

A coach travel booking site: customers search journeys, pick seats on an interactive seat map and manage their bookings; staff manage coaches, timetables, bookings and customers.

This is a **modernisation** of a Windows Forms app I built in 2021, rebuilt as an **ASP.NET Core MVC** web app on **.NET 10**. The original is preserved under the [`v1-winforms`](../../tree/v1-winforms) tag. *Roamline Coaches is a fictional operator created for this demo.*

---

## Before and after

| | 2021 version | Today |
|---|---|---|
| **App type** | WinForms desktop app (Windows only) | ASP.NET Core MVC web app (runs anywhere) |
| **Framework** | .NET Framework | .NET 10 |
| **Data access** | Hand-written SQL in the UI code (ADO.NET) | EF Core with a service layer |
| **Passwords** | Unsalted SHA1 | ASP.NET Core Identity (salted, iterated hashing) |
| **Card payments** | Full card numbers stored in the database | No card data stored (demo payment step) |
| **Double bookings** | Possible if two people booked at once | Prevented by a unique database index on journey + seat |
| **Login** | Separate customer and staff logins | One login with Customer and Admin roles, lockout after failed attempts |
| **Config** | Hard-coded connection strings | Settings and user secrets |
| **Tests** | None | Unit tests and database-backed service tests, run in CI |

## Features

**Customers**
- Search journeys by route and date range
- Interactive seat map: see which seats are free and pick up to 6
- Single and return tickets (return = single × 1.1, configurable)
- Review, (demo) pay and get a booking reference
- View upcoming and past bookings; cancel up to 24 hours before departure
- Bookings close 30 minutes before departure

**Admin**
- **Dashboard:** upcoming journeys, bookings today, seats sold and revenue for the next 7 days
- **Coaches:** add, edit, retire (seat count can't drop below seats already booked)
- **Journeys:** add, edit, suspend, reinstate, cancel (cancelling a journey cancels its bookings and frees their seats); a coach can't be scheduled on two journeys at once
- **Bookings:** search by reference, email or surname, filter by date and status, cancel, **export to Excel**
- **Customers:** search and see how many bookings each has

## Tech stack

ASP.NET Core MVC (.NET 10) · EF Core 10 · ASP.NET Core Identity · SQL Server (SQLite locally) · ClosedXML · xUnit · GitHub Actions · vanilla JavaScript

## Project structure

```
src/CoachBooking.Web
├── Domain/          Entities, seat layout and pricing rules
├── Data/            EF Core context and first-run setup (roles, admin, sample data)
├── Services/        Journey search, booking and admin logic
├── Controllers/     Customer pages: home, journeys, bookings, account
├── Areas/Admin/     Staff pages
├── Models/          View models
├── Infrastructure/  Options, clock, error handling, DI setup
└── Views/, wwwroot/ Pages, styles and the seat-map JavaScript
tests/CoachBooking.Tests
├── Unit/            Seat layout and pricing
└── Services/        Booking, journey and admin rules against a real SQLite database
```

## Running it

```bash
cd src/CoachBooking.Web
dotnet user-secrets set "Seed:AdminPassword" "choose-a-password"
dotnet user-secrets set "Seed:DemoCustomerPassword" "choose-a-password"
dotnet run
```

In Development it uses a local SQLite file and adds two weeks of sample journeys. Log in with:
- **Admin:** `admin@coachbooking.local`
- **Customer:** `customer@coachbooking.local` (has a sample booking)

…using the passwords you set above, or register a new customer account.

To refresh the sample journeys, delete `coachbooking-dev.db` and run the app again.

### Tests

```bash
dotnet test
```

## Design decisions

- **The database guarantees a seat is sold once.** Each booked seat is a row with a unique index on (journey, seat). The service checks availability first for a friendly message, but if two customers click "pay" at the same moment the index makes sure only one succeeds, and the other is told which seats went.
- **Cancelling frees seats but keeps history.** Seat rows are removed so they can be resold, while the booking keeps a summary of the seats it had.
- **Checkout is a GET.** The seat selection is in the URL, so a signed-out customer can log in and land straight back on checkout with their seats still chosen.
- **No card data.** Storing card numbers needs PCI compliance; the payment step is a placeholder where a provider like Stripe would plug in.
- **Times are UK local**, which is how timetables are written. "Now" comes from an injected `TimeProvider`, so tests run against a frozen clock.

## Roadmap

- [x] Front end: booking flow, seat map and admin pages (first version)
- [ ] Polish the UI styling
- [ ] Email confirmations
- [ ] Stripe payments
- [ ] Deploy to Azure
