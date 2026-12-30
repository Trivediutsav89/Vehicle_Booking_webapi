# Vehicle Booking System

A vehicle fleet booking administration project: an ASP.NET Core 8 Web API backed by SQL Server 2022, with a React 19 + TypeScript admin panel. It manages users, vehicles, drivers, bookings and payments, and demonstrates JWT authentication, role/ownership authorization, adaptive password hashing, and **transaction-safe booking creation and updates** with SQL Server application locks.

> **Scope:** local development / portfolio project. It is not deployed and is not production-hardened. Performance figures below are local benchmark results, not production guarantees.

[![CI](https://github.com/Trivediutsav89/Vehicle_Booking_webapi/actions/workflows/ci.yml/badge.svg)](https://github.com/Trivediutsav89/Vehicle_Booking_webapi/actions/workflows/ci.yml)

**Public engineering docs:** [Architecture & Mermaid Diagrams](docs/ARCHITECTURE.md) · [Engineering Highlights](docs/ENGINEERING_HIGHLIGHTS.md) · [Local Development](docs/LOCAL_DEVELOPMENT.md)

### Verified engineering highlights (local verification)
| Area | Verified result |
|---|---|
| Backend tests | **54/54 NUnit tests passing** — 33 unit + **21 SQL Server / Kestrel HTTP integration tests** |
| Concurrency | `sp_getapplock` + overlap checks on **create and update**; 12 concurrency tests prove simultaneous conflicts return **one 200 + one 409 with 1 active overlap**; FK-failure rollback verified |
| Authorization | Closed self-service privilege escalation with restricted `SelfUpdateUserDto` (`PUT /api/User/me`) + `[Authorize(Roles="Admin")]` on `PUT /api/User/{id}`; 6 HTTP integration tests |
| Passwords | Versioned PBKDF2-HMAC-SHA256 (600,000 iterations, per-user salt, fixed-time compare) with race-safe conditional on-login upgrade of legacy SHA-256 / 100k hashes |
| Dependencies | **0 vulnerable NuGet packages** (direct + transitive) |

> **Verification boundary:** all results above are **local / isolated SQL Server verification**. The React admin UI has **no login flow or Bearer token wiring** yet, and staging/production verification was not performed.

---

## Table of contents

1. [Overview](#1-overview)
2. [Key features](#2-key-features)
3. [Technology stack](#3-technology-stack)
4. [Architecture overview](#4-architecture-overview)
5. [Architecture diagram](#5-architecture-diagram)
6. [Core backend functionality](#6-core-backend-functionality)
7. [Authentication and security](#7-authentication-and-security)
8. [Booking concurrency protection](#8-booking-concurrency-protection)
9. [EF Core performance optimization](#9-ef-core-performance-optimization)
10. [Testing](#10-testing)
11. [Performance results](#11-performance-results)
12. [Project structure](#12-project-structure)
13. [Prerequisites](#13-prerequisites)
14. [Local installation and setup](#14-local-installation-and-setup)
15. [Environment variable configuration](#15-environment-variable-configuration)
16. [Database setup](#16-database-setup)
17. [Running the backend](#17-running-the-backend)
18. [Running the frontend](#18-running-the-frontend)
19. [API endpoint overview](#19-api-endpoint-overview)
20. [Screenshots](#20-screenshots)
21. [Known limitations](#21-known-limitations)
22. [Future improvements](#22-future-improvements)
23. [License](#23-license)

---

## 1. Overview

The system replaces scattered fleet administration with one API and one SQL Server database. Administrators manage vehicles and drivers, users own bookings, and payments are recorded against bookings. The frontend is an **admin panel**; there is no customer-facing booking website.

Objectives: a clean REST surface over five related entities, JWT-based access control, a database that enforces referential integrity, and a browser UI for everyday administration.

## 2. Key features

- 38 REST endpoints across seven controllers.
- JWT bearer authentication with issuer, audience, signature and lifetime validation.
- Role-based authorization plus per-user ownership checks.
- PBKDF2-HMAC-SHA256 password hashing at 600,000 iterations with legacy migration.
- Explicit response DTOs that never expose password hashes.
- Login/register rate limiting with HTTP 429.
- Transaction-owned SQL Server `sp_getapplock` preventing overlapping bookings per vehicle on **create and update**.
- Restricted self-service profile DTO and role-gated admin user update preventing privilege escalation.
- Vehicle/driver filtering and distinct dropdown endpoints.
- FluentValidation plus DataAnnotations input validation.
- EF Core no-tracking reads and projection queries.
- 54 automated NUnit tests (33 unit + 21 real SQL Server / Kestrel HTTP integration tests).

## 3. Technology stack

| Area | Technology |
|---|---|
| Backend | ASP.NET Core 8 (`net8.0`), C# |
| ORM | Entity Framework Core 8.0.17, SQL Server provider |
| Database | Microsoft SQL Server 2022 Express |
| Authentication | JWT Bearer 8.0.17, HMAC-SHA256 |
| Password hashing | PBKDF2-HMAC-SHA256, 600,000 iterations |
| Validation | FluentValidation.AspNetCore 11.3.1, DataAnnotations |
| API documentation | Swashbuckle 6.6.2 (Development only) |
| Serialization | Newtonsoft JSON with `ReferenceLoopHandling.Ignore` |
| Frontend | React 19, TypeScript 5.8, Vite 7, axios 1.10, Tailwind CSS 3.4 |
| Testing | NUnit 3.13.3, NUnit3TestAdapter 4.4.2, Microsoft.NET.Test.Sdk 17.5.0 |

## 4. Architecture overview

One ASP.NET Core process owns all business endpoints. `Program.cs` registers the DbContext, scoped auth services, validators, controllers, CORS, rate limiting and Swagger. Five resource controllers call EF Core directly; only authentication has service interfaces. The frontend uses one axios instance and typed resource wrappers.

The database has five tables with identity primary keys, unique indexes and foreign keys. Schema is created by SQL scripts; there are no EF migrations.

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the full request lifecycle and layer responsibilities.

## 5. Architecture diagram

```mermaid
flowchart TD
    UI["React 19 admin panel<br/>Vite :5173"] -->|"axios /api"| API["ASP.NET Core 8 Web API"]
    subgraph Backend["Backend process"]
        MW["Middleware: CORS - RateLimit - JWT AuthN - AuthZ"]
        C["7 controllers / 38 endpoints"]
        S["Scoped services: Auth, JWT, PasswordHasher"]
        V["FluentValidation"]
        EF["EF Core DbContext<br/>AsNoTracking + projections"]
        MW --> C
        C --> S
        C --> V
        C --> EF
        S --> EF
    end
    API --> MW
    EF -->|"UseSqlServer"| DB[("SQL Server 2022<br/>vehicle_booking")]
```

## 6. Core backend functionality

- **Users:** admin list/create/delete, self-or-admin read/update, password change.
- **Vehicles:** CRUD, `type`/`isAvailable`/`minCapacity` filtering, distinct type dropdown.
- **Drivers:** CRUD, activity/assignment filtering, active-driver dropdown.
- **Bookings:** CRUD, owner-scoped lists, conflict-safe creation returning HTTP 409.
- **Payments:** CRUD with ownership derived through the booking.
- **Diagnostics:** four `TestController` endpoints for public, authenticated, admin and user roles.
- **Swagger UI:** available at `/swagger` in Development.

## 7. Authentication and security

Registration hashes the password with PBKDF2-HMAC-SHA256 (16-byte salt, 32-byte key, 600,000 iterations) and returns a JWT. The stored format is `$pbkdf2-sha256$<iterations>$<salt>$<hash>`. Legacy SHA-256 and older 100,000-iteration PBKDF2 hashes still authenticate and are upgraded on successful login with a conditional database update, so concurrent logins cannot overwrite a newer hash.

JWT validation checks signature, issuer, audience and lifetime with zero clock skew. Startup fails fast if the signing key or other required settings are missing. Role attributes and inline ownership checks protect endpoints; non-admin lists are filtered by user id. Login and register are limited to five requests per minute per connection IP. Responses use `UserResponseDto`, which has no authentication fields.

Full details and a Mermaid sequence diagram: [docs/AUTHENTICATION_AND_SECURITY.md](docs/AUTHENTICATION_AND_SECURITY.md).

## 8. Booking concurrency protection

A booking is active when its status is not `Cancelled`. Overlap means same vehicle and `existing.From < new.To && existing.To > new.From`. The original read-then-write check allowed double booking under concurrency.

`CreateBooking` and `UpdateBooking` both begin an EF transaction, acquire a transaction-owned `sp_getapplock` keyed by vehicle id (both original and target vehicle in ascending order on update), re-check overlap inside the lock (excluding `BookingId != id` on update), then insert/update and commit. Conflicts and lock timeouts return HTTP 409; `await using` guarantees rollback on early return or exception.

Full details, Mermaid diagrams and HTTP test results: [docs/BOOKING_CONCURRENCY.md](docs/BOOKING_CONCURRENCY.md), [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), and [docs/engineering-audit/13_SECURITY_REMEDIATION_REPORT.md](docs/engineering-audit/13_SECURITY_REMEDIATION_REPORT.md).

![Vehicle Booking Architecture](docs/assets/architecture.svg)

Exported SVG assets (rendered from Mermaid sources):
[Architecture](docs/assets/architecture.svg) · [Concurrent booking protection](docs/assets/concurrent-booking.svg) · [Database relationships](docs/assets/database-relationships.svg)

## 9. EF Core performance optimization

Read paths use `AsNoTracking()`; user endpoints project to response DTOs; booking/payment queries no longer load `[JsonIgnore]` navigations. Payment detail uses a scalar owner-id projection. No API payload shape changed as a result of these optimizations.

Details: [docs/EF_CORE_PERFORMANCE.md](docs/EF_CORE_PERFORMANCE.md).

## 10. Testing

54 NUnit tests cover password hashing, JWT configuration, sensitive-data protection, validation, endpoint security metadata, SQL Server concurrency, real database password migration, HTTP authorization (self-service vs admin), full Kestrel HTTP booking concurrency (create and update), and transactional rollback. With the isolated `vehicle_booking_security_test` database configured, **54/54 pass** (33 unit + 21 integration); without it, 33 pass and 21 are skipped by a hard DB-name guard.

See [docs/TESTING.md](docs/TESTING.md), [docs/VEHICLE_BOOKING_TEST_REPORT.md](docs/VEHICLE_BOOKING_TEST_REPORT.md), [docs/ENGINEERING_HIGHLIGHTS.md](docs/ENGINEERING_HIGHLIGHTS.md), and [docs/engineering-audit/13_SECURITY_REMEDIATION_REPORT.md](docs/engineering-audit/13_SECURITY_REMEDIATION_REPORT.md). Frontend fixes are documented in [docs/FRONTEND_REMEDIATION.md](docs/FRONTEND_REMEDIATION.md).

## 11. Performance results

**Local benchmark results only** — see [docs/VEHICLE_BOOKING_PERFORMANCE_BENCHMARKS.md](docs/VEHICLE_BOOKING_PERFORMANCE_BENCHMARKS.md) for methodology.

| Endpoint | Average latency reduction |
|---|---:|
| Vehicle listing | 59.3% |
| Booking listing | 64.9% |
| Payment listing | 71.4% |

Booking query logical reads: **23 → 2** (91.3% reduction), measured with `STATISTICS IO`. Methodology: three interleaved A/B trials, 300 requests per endpoint, concurrency 5, medians reported.

## 12. Project structure

```text
Backend/                     ASP.NET Core 8 API
  Controllers/               7 controllers
  Models/                    entities, DTOs, VehicleBookingContext
  Services/                  auth, JWT, password hashing, config validation
  Vaildators/                FluentValidation rules (directory name as in source)
  database/                  schema, seed and patch SQL scripts
  Properties/launchSettings.json
Backend.Tests/               NUnit test project (9 test files)
vehicle-booking-frontend/    React 19 + Vite admin panel
  src/pages/                 dashboard, users, vehicles, drivers, bookings, payments, profile
  src/context/               context definitions and providers
  src/services/api.ts        axios instance and typed wrappers
docs/
  ARCHITECTURE.md             Mermaid diagrams and system design
  ENGINEERING_HIGHLIGHTS.md   verified test/security/concurrency evidence
  LOCAL_DEVELOPMENT.md        setup, test DB, API examples, troubleshooting
  *_*.md                      prior architecture, security, concurrency, benchmark & test reports
  engineering-audit/          audit + remediation reports (01-13)
test_api.ps1                 five-endpoint smoke script
```

## 13. Prerequisites

- .NET 8 SDK (verified locally with SDK 10.0.400 building `net8.0`).
- Node.js and npm (frontend dependencies already installed locally for this work).
- SQL Server 2022 Express or compatible local instance.
- PowerShell for the provided scripts.

## 14. Local installation and setup

```powershell
git clone https://github.com/Trivediutsav89/Vehicle_Booking_webapi.git
cd Vehicle_Booking_webapi
cd vehicle-booking-frontend
npm install
npm run dev
```

The backend needs two values supplied through configuration before it will start — see the next section. There is no `.env` file; use environment variables or your own local user-secrets.

## 15. Environment variable configuration

| Variable | Purpose | Required | Example |
|---|---|---|---|
| `JwtSettings__SecretKey` | JWT signing key, at least 32 characters | Yes | your own local random value |
| `ConnectionStrings__DefaultConnection` | SQL Server connection string | Yes | local SQL Server, database `vehicle_booking` |
| `ASPNETCORE_ENVIRONMENT` | Enables Swagger when `Development` | No | `Development` |
| `VEHICLE_BOOKING_TEST_CONNECTION` | Isolated test database for integration tests | Only for integration tests | local test database connection |

Never commit real values. `appsettings.json` contains no signing secret.

## 16. Database setup

Run the SQL files in `Backend/database/` against your local SQL Server. `fresh_database.sql` drops and recreates `vehicle_booking` with sample data; `add_image_url.sql` and `add_admin_user.sql` are optional patches. `reset_database.sql` is destructive. Do not run these against data you need to keep.

Note: the application connection string and the scripts historically used different database names; make them consistent locally. There are no EF migrations.

For tests, create the isolated database with:

```powershell
sqlcmd -S "localhost\SQLEXPRESS" -E -i docs/VEHICLE_BOOKING_TEST_DB_SETUP.sql
```

## 17. Running the backend

```powershell
$env:JwtSettings__SecretKey = '<your-local-secret>'
$env:ConnectionStrings__DefaultConnection = '<your-local-connection-string>'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project Backend/Vehicle_Booking.csproj
```

Swagger: `http://localhost:5015/swagger`. Without a valid signing key the application intentionally fails at startup.

## 18. Running the frontend

```powershell
cd vehicle-booking-frontend
npm run dev      # dev server
npm run build    # tsc -b && vite build
npm run lint     # eslint .
```

The frontend does **not** currently send a Bearer token, so protected API calls from the UI will return 401 unless used with an external token client. See [docs/FRONTEND_REMEDIATION.md](docs/FRONTEND_REMEDIATION.md).

## 19. API endpoint overview

| Controller | Endpoints | Notes |
|---|---:|---|
| `AuthController` | 5 | login, register, refresh stub, change-password, me |
| `UserController` | 5 | Admin gates on list/create/delete |
| `VehicleController` | 7 | CRUD, filter, dropdown/types |
| `DriverController` | 7 | CRUD, filter, dropdown/active |
| `BookingController` | 5 | owner scoping, 409 conflict handling |
| `PaymentController` | 5 | ownership via booking |
| `TestController` | 4 | public/protected/admin/user diagnostics |

All routes are prefixed with `/api`. Full details are in the public architecture and security documents.

## 20. Screenshots

Genuine local captures of the React 19 admin UI shell (synthetic data, isolated SQL Server test database):

![Dashboard shell](docs/assets/screenshots/dashboard.png) · ![Vehicles navigation shell](docs/assets/screenshots/vehicles.png)

> **Honest limitation:** the frontend currently has **no login flow or Bearer token wiring** (`src/context/UserProvider.tsx:11`), so protected API calls from the UI display a `Network Error`/401. Booking workflow and admin data screenshots are therefore **PENDING** until frontend authentication is implemented. See [docs/screenshots/README.md](docs/screenshots/README.md) for the capture plan.

## 21. Known limitations

- Refresh-token storage/validation and logout are not implemented (`/api/Auth/refresh` returns 400).
- No database-level constraint independently prevents overlapping bookings; protection relies on `sp_getapplock` inside API transactions.
- Rate limiting is in-memory and per connection IP (5/min on login/register), not shared across instances or suitable behind an untrusted reverse proxy.
- The frontend has no login flow and does not attach a Bearer token; protected API calls from the UI return 401. Frontend production npm audit has 1 critical / 3 high / 1 moderate advisory (not modified).
- `AuthController.ChangePassword` and `GetCurrentUser` rely on claim checks without `[Authorize]`; password minimum length is 6; `TestController` diagnostic endpoints remain in the app; no security-headers middleware.
- No EF migrations; schema changes are manual SQL scripts.
- No pagination on list endpoints.
- Performance numbers are local benchmarks only; no production/staging verification or load test was performed.

## 22. Future improvements

Refresh-token rotation and revocation, database-level booking overlap protection, distributed rate limiting, HTTPS-only configuration, structured logging and health checks, CI with coverage, server-side pagination/search, and frontend authentication integration.

## 23. CI workflow (GitHub Actions)

`.github/workflows/ci.yml` runs on pushes to `main` and pull requests with `contents: read` only:
- **backend:** .NET 8 restore/build + **33 unit tests** (`TestCategory!=Integration`, integration tests explicitly excluded and **not** reported as passing) + informational NuGet advisory report.
- **backend-integration (opt-in):** requires repository variable `ENABLE_SQLSERVER_INTEGRATION=true` and synthetic CI-only secret `CI_SA_PASSWORD`; provisions an ephemeral `mcr.microsoft.com/mssql/server:2022-latest` container, applies `docs/VEHICLE_BOOKING_TEST_DB_SETUP.sql`, and runs the **21 SQL Server/Kestrel integration tests** guarded by `vehicle_booking_security_test`.
- **frontend:** Node 22, `npm ci`, `npm run lint`, `npm run build`.
- No production SQL Server or real credentials are used.
- **GitHub-hosted run:** all 3 jobs succeeded (`run 52697123883`, commit `89e8939`) with **32 unit + 9 integration tests** on the published snapshot. The extra Phase-3 authorization and booking-update tests (locally verified **54/54 = 33 unit + 21 integration**) remain uncommitted in the working tree and are not yet part of GitHub CI.

Run equivalent checks locally with [docs/LOCAL_DEVELOPMENT.md](docs/LOCAL_DEVELOPMENT.md) §5.

## 24. License

MIT — see [LICENSE](LICENSE). Applies to this repository's original source and documentation; third-party packages remain governed by their own licenses.
