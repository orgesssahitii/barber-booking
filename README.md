# BarberBooking

A website and online booking system for hair salons, built for **Olluri Hair** in Prishtina, Kosovo — a salon with
separate men's and women's departments that, until now, took every booking by phone, Instagram DM and a paper book.

Customers find the salon, see services and prices, and book a free time in under a minute. Staff see every booking
in one live calendar and add phone, Instagram and walk-in bookings in seconds. The owner manages services, staff,
working hours and opening hours without touching code.

The system is multi-tenant from day one, so the same code can serve other salons later.

> **Status:** feature-complete MVP, preparing for a pilot at the salon. Shop data in the repository is placeholder
> data.

## Screenshots

| Public website | Online booking |
| --- | --- |
| ![Public website](docs/images/website.png) | ![Booking widget](docs/images/booking.png) |

| Staff calendar | Owner settings |
| --- | --- |
| ![Staff dashboard](docs/images/dashboard.png) | ![Settings](docs/images/settings.png) |

## Features

**For customers**
- Bilingual public website (Albanian and English): home, services and prices, gallery, contact with map.
- Online booking: department → service → stylist (or "anyone available") → day and time → details → confirmation.
- Confirmation email with an `.ics` calendar file and a private link to view, reschedule or cancel the booking.
- Reminder email before the appointment; change and cancellation emails.
- Mobile-first, keyboard accessible, SEO basics (hreflang, sitemap, Open Graph, schema.org).

**For staff**
- Day and week calendar with one column per staff member, shifts, breaks and time off.
- Quick add for phone, Instagram and walk-in bookings, with customer search by name or phone.
- Move, cancel, mark as completed or no-show.
- Live updates: online bookings appear on every open calendar instantly.

**For the owner**
- Services, prices and durations per department, in both languages.
- Staff, roles, departments, services and weekly working hours (including split shifts).
- Staff invitations by one-time link; forgot-password emails.
- Opening hours, booking interval, cancellation cutoff and reminder timing.
- Full audit trail of who changed what.

## Tech stack

| Area | Technology |
| --- | --- |
| Backend | ASP.NET Core (.NET 10): MVC for the public site, minimal APIs for the React parts |
| Data | EF Core 10, SQL Server, code-first migrations |
| Frontend | React 19, TypeScript, Vite, TanStack Query, React Router |
| Real-time | SignalR |
| Auth | ASP.NET Core Identity, cookie authentication, antiforgery |
| Email | Transactional outbox, background sender, MailKit (SMTP), Razor templates |
| Logging | Serilog |
| Tests | xUnit, integration tests against SQL Server; Vitest, React Testing Library, MSW |
| CI | GitHub Actions (backend and frontend jobs on every push) |

## Architecture

```mermaid
flowchart LR
    Browser["Browser"] -->|"server-rendered pages"| MVC["MVC public site"]
    Browser -->|"React islands: booking widget, staff dashboard"| API["Web API"]
    Browser <-->|"live calendar events"| Hub["SignalR hub"]
    MVC --> App["Application layer<br/>use cases, validation"]
    API --> App
    App --> Domain["Domain<br/>entities, SlotCalculator"]
    App --> Infra["Infrastructure<br/>EF Core, Identity, email"]
    Infra --> DB[("SQL Server")]
    Infra --> Outbox["Email outbox"] --> SMTP["SMTP"]
```

- **Clean Architecture** in four projects: `Domain` (no dependencies), `Application` (use cases per feature),
  `Infrastructure` (EF Core, Identity, email) and `Web` (MVC, APIs, SignalR).
- **Modular monolith:** one deployment and one database, with clear boundaries inside.
- **React islands:** pages that must rank on Google are server-rendered; interactive parts are React apps mounted
  into MVC pages, served by the Vite dev server in development and from a Vite manifest in production.

## Technical highlights

**Slot finding.** A pure, unit-tested `SlotCalculator` intersects staff working hours with opening hours, subtracts
time off and existing appointments (including cleanup buffers), and walks the free windows in fixed steps. All
instants are stored in UTC and slots are generated in the shop's local time, with tests for both daylight-saving
switch days.

**No double bookings.** SQL Server has no exclusion constraint for overlapping ranges, so every booking takes an
application lock (`sp_getapplock`) per staff member and day, re-checks availability inside the lock, then inserts.
An integration test fires ten parallel requests at the same slot and asserts that exactly one succeeds.

**Tenant isolation.** Every shop-owned table carries a `ShopId`, and EF Core global query filters scope every query to
the signed-in user's shop. Tests create a second shop and prove that its data can never be read or changed.

**Audit trail.** An EF Core `SaveChanges` interceptor records added, changed and deleted rows with old and new values
as JSON, in the same transaction as the change. Secrets such as manage-link tokens are never recorded.

**Reliable email.** Emails are written to an outbox table in the same transaction as the change that causes them,
then sent by a background service with retries and backoff. Idempotency keys guarantee one reminder per appointment.

**Security.** Cookie auth with antiforgery tokens, role-based policies plus resource-based checks, account lockout,
hashed single-use invitation and reset tokens, rate limiting and a honeypot on public endpoints.

## Getting started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) 22.12 or newer
- SQL Server (Developer, Express or LocalDB)

### 1. Database and backend

```bash
cd backend
dotnet tool restore
```

The development connection string in `src/BarberBooking.Web/appsettings.Development.json` points to `localhost` with
Windows authentication; change it if your SQL Server is elsewhere.

Create a development owner account (stored in user secrets, never in the repository):

```bash
dotnet user-secrets set "DevelopmentAccounts:OwnerEmail" "owner@example.com" --project src/BarberBooking.Web
dotnet user-secrets set "DevelopmentAccounts:OwnerPassword" "choose-a-strong-password" --project src/BarberBooking.Web
```

Create the database with placeholder data:

```bash
dotnet ef database update --project src/BarberBooking.Infrastructure --startup-project src/BarberBooking.Web
```

### 2. Frontend

```bash
cd frontend
npm ci
npm run dev
```

The Vite dev server provides the React parts with hot reload; it has no page of its own.

### 3. Run

```bash
cd backend
dotnet run --project src/BarberBooking.Web --launch-profile https
```

- Public website: https://localhost:7066/sq (English: `/en`)
- Online booking: https://localhost:7066/sq/rezervo
- Staff dashboard: https://localhost:7066/admin

In development, emails go to a local SMTP catcher instead of real inboxes:

```bash
dotnet tool install -g Rnwood.Smtp4dev
smtp4dev
```

Then open http://localhost:5000.

## Tests

```bash
# Backend: unit tests and integration tests (integration tests need a local SQL Server;
# they create the BarberBooking_Tests database automatically)
cd backend
dotnet test --solution BarberBooking.slnx

# Frontend: typecheck, lint and component tests
cd frontend
npm run typecheck
npm run lint
npm test
```

CI runs the unit tests, the frontend checks and a production build on every push. A manual release checklist lives in
[`docs/manual-test-script.md`](docs/manual-test-script.md).

## Project structure

```
backend/
  src/
    BarberBooking.Domain/          entities, enums, slot calculation
    BarberBooking.Application/     use cases per feature: Booking, Calendar, Settings, Emails, ...
    BarberBooking.Infrastructure/  EF Core, migrations, Identity, email sending
    BarberBooking.Web/             MVC site, APIs, SignalR hub, email templates
  tests/
    BarberBooking.UnitTests/
    BarberBooking.IntegrationTests/
frontend/
  src/
    booking/   customer booking widget
    manage/    manage-booking page
    admin/     staff dashboard and settings
    api/       typed API clients
docs/
  manual-test-script.md
```

## Roadmap

- [x] Public website, online booking, manage by link
- [x] Staff dashboard with live updates
- [x] Owner settings, invitations, roles
- [x] Confirmation, change, cancellation and reminder emails
- [ ] Real salon data and photos
- [ ] Deployment (staging and production) and pilot at the salon
- [ ] Installable app (PWA) for the salon's phone and tablet
- [ ] Processing gaps for colouring services (book a short service while colour sets)
- [ ] Statistics for the owner, SMS reminders

## Author

**Orges Sahiti** · [GitHub](https://github.com/orgesssahitii)
