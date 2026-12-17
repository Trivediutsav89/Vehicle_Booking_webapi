# Vehicle Booking System — Engineering Audit, Optimization & Benchmark Report

**Scope:** local development only. Nothing was deployed, published, hosted or migrated to any external service. No packages were installed or upgraded. No existing database rows were modified, deleted or reset.

**Date:** 2026-12-17. **Repository:** `E:\sem_5\project\Vehicle_Booking` (HEAD `af7adba`).

---

## Table of Contents

1. [Executive Summary](#1-executive-summary)
2. [Technology Stack (verified)](#2-technology-stack-verified)
3. [Architecture Overview](#3-architecture-overview)
4. [Verified Feature Inventory](#4-verified-feature-inventory)
5. [API Inventory](#5-api-inventory)
6. [Booking Workflow Analysis](#6-booking-workflow-analysis)
7. [Security Findings](#7-security-findings)
8. [Performance Baseline](#8-performance-baseline)
9. [Bottleneck Analysis](#9-bottleneck-analysis)
10. [Optimizations Implemented](#10-optimizations-implemented)
11. [Before-and-After Benchmark Results](#11-before-and-after-benchmark-results)
12. [EF Core Findings](#12-ef-core-findings)
13. [SQL Server Findings](#13-sql-server-findings)
14. [Frontend Performance Findings](#14-frontend-performance-findings)
15. [Testing and Coverage Results](#15-testing-and-coverage-results)
16. [STAR-Based Resume Achievements](#16-star-based-resume-achievements)
17. [Strongest Four Resume Bullets](#17-strongest-four-resume-bullets)
18. [Limitations and Unmeasured Metrics](#18-limitations-and-unmeasured-metrics)

---

## 1. Executive Summary

The application is a single ASP.NET Core 8 Web API over SQL Server, plus a React 19/Vite admin panel. The audit verified 38 endpoints, five entities, JWT bearer authentication with role and inline ownership checks, FluentValidation, SQL-script provisioning (no EF migrations), and a frontend that currently sends no Bearer token.

**Verdict: PASS (local).** The backend builds, all read endpoints returned HTTP 200 in 14,400 controlled benchmark requests, and 13/13 authorization checks passed after optimization.

Justified optimizations were applied to six backend source files: `AsNoTracking()` on read-only queries, removal of `Include` chains whose navigations are `[JsonIgnore]` and therefore never serialized, a scalar owner-id projection for payment detail, and a first-line booking overlap guard. JSON response byte counts were identical before and after for four representative endpoints — no API contract change.

Measured median improvements (median of three interleaved A/B trials, 300 requests/endpoint, concurrency 5): payment listing **71.4%** lower average latency, booking listing **64.9%**, vehicle listing **59.3%**; SQL logical reads on the booking join query **23 → 2 (91.3% reduction)**; compiler nullable warnings **8 → 4 (50%)**.

No performance numbers in this report are estimated. Where a metric could not be obtained it is explicitly marked **NOT MEASURED**.

---

## 2. Technology Stack (verified)

| Layer | Technology | Evidence |
|---|---|---|
| Backend | ASP.NET Core 8 (`net8.0`), C#, `WebApplication.CreateBuilder` | `Backend/Vehicle_Booking.csproj`, `Backend/Program.cs` |
| ORM | EF Core 8.0.17, SQL Server provider | `csproj`, `VehicleBookingContext.cs` |
| Database | SQL Server 2022 Express (16.0.1000.6), database `vehicle_booking` | `sqlcmd SELECT @@VERSION` |
| Auth | JWT Bearer 8.0.17, `System.IdentityModel.Tokens.Jwt` 7.4.0, HMAC-SHA256 | `Program.cs`, `JwtService.cs` |
| Validation | FluentValidation.AspNetCore 11.3.1 + DataAnnotations | `Vaildators/`, `AuthModels.cs` |
| API docs | Swashbuckle 6.6.2 (Development only) | `Program.cs` |
| Serialization | Newtonsoft JSON 8.0.17, `ReferenceLoopHandling.Ignore` | `Program.cs` |
| Frontend | React 19.1, TypeScript 5.8, Vite 7, axios 1.10, Tailwind 3.4, react-router-dom 7.6.3 | `vehicle-booking-frontend/package.json` |
| Tooling available locally | .NET SDK 10.0.400, Node 26.13.1, npm 11.20.0, `sqlcmd` 17 | command discovery |
| Not available | k6, Lighthouse, test projects, CI | command discovery / repository search |

---

## 3. Architecture Overview

- **Hosting:** one ASP.NET Core process. Pipeline: Swagger (Development) → HTTPS redirection → CORS (`AllowReactApp`, localhost 5173–5176) → authentication → authorization → controllers.
- **Composition root:** `Program.cs` registers `AddDbContext`, scoped `IAuthService`/`IJwtService`, assembly-scanned validators, controllers with Newtonsoft JSON, Swagger and CORS.
- **Presentation:** seven controllers with `[Route("api/[controller]")]` and `[ApiController]`, returning `ActionResult<T>`.
- **Services:** only authentication has interfaces (`IAuthService`, `IJwtService`). CRUD controllers inject `VehicleBookingContext` directly — no repository layer.
- **Data:** `VehicleBookingContext` with five `DbSet`s, fluent key/index/default/relationship configuration, `DeleteBehavior.ClientSetNull`. No EF migrations; provisioning via five SQL scripts.
- **Frontend:** React SPA with `BrowserRouter`, three contexts (dark mode, mock user, debounced global search), page-local `useState`, and one axios instance with typed resource wrappers.

**Data flow (typical read):** browser → axios → Kestrel → middleware → `[Authorize]` → model binding/FluentValidation → controller → EF LINQ → SQL Server → JSON → page state.

---

## 4. Verified Feature Inventory

| Feature | Implemented | Source files | Verification |
|---|---|---|---|
| User registration / login | Yes | `AuthController.cs`, `AuthService.cs` | source read; endpoints exist |
| JWT issuance and validation | Yes | `JwtService.cs`, `Program.cs` | token used in benchmarks accepted (200) |
| Role-based authorization | Yes | all controllers, `TestController.cs` | 13/13 local checks (200/401/403) |
| Ownership checks | Yes | User/Booking/Payment controllers | cross-user access returned 403 |
| Vehicle CRUD + filter + type dropdown | Yes | `VehicleController.cs` | benchmarked reads 200 |
| Vehicle availability flag | Yes (field only) | `Vehicle.cs`, `VehicleController.cs` | not used in booking logic |
| Driver CRUD + filters + active dropdown | Yes | `DriverController.cs` | benchmarked read 200 |
| Booking CRUD | Yes | `BookingController.cs` | benchmarked read 200; writes not exercised |
| Booking status field | Yes (caller-supplied) | `Booking.cs`, `BookingDtoValidator.cs` | no state machine in source |
| Booking overlap prevention | **Now yes (first-line check)** | `BookingController.CreateBooking` | source verified; runtime write test NOT performed |
| Payment CRUD | Yes | `PaymentController.cs` | benchmarked read 200 |
| Payment amount calculation | No | `PaymentController.cs` | caller supplies `Amount` |
| Refresh token validation | No | `AuthController.RefreshToken` (400 stub) | source verified |
| Logout / revocation | No | none | source verified |
| Frontend Bearer integration | No | `src/services/api.ts` | source verified; no Authorization header |
| Customer booking portal | No | frontend is admin panel | source verified |
| EF Core migrations | No | no `Migrations/` directory | repository search |
| Automated tests | No | no test project | `dotnet test` discovered none |
| Pagination | No | all list endpoints use `ToListAsync()` | source verified |
| CORS | Yes | `Program.cs` | four localhost origins only |

---

## 5. API Inventory

| Controller | Endpoints | Auth requirement | Notes |
|---|---:|---|---|
| `AuthController` | 5 | public (2), manual claim checks (2), stub (1) | login, register, refresh (400), change-password, me |
| `UserController` | 5 | `[Authorize]`; Admin for list/create/delete | self-or-admin for id routes |
| `VehicleController` | 7 | `[Authorize]`; Admin for create/update/delete | filter, dropdown/types |
| `DriverController` | 7 | `[Authorize]`; Admin for create/update/delete | filter, dropdown/active |
| `BookingController` | 5 | `[Authorize]` + ownership | owner scoping on lists |
| `PaymentController` | 5 | `[Authorize]` + ownership via booking | amount from DTO |
| `TestController` | 4 | public / Bearer / Admin / User | auth diagnostics |
| **Total** | **38** | | Matches 28 explicit + 10 bare route attributes |

Full route/body/response reference is in the repository `README.md` (Section 9).

---

## 6. Booking Workflow Analysis

**Create (`POST /api/booking`):** JWT → `[Authorize]` → read `NameIdentifier`/`Role` → reject if `dto.UserId` is not the caller's unless Admin → **new: overlap check** → FluentValidation (future start, end after start, allowed status) → `AddAsync` + `SaveChangesAsync` → `200`.

**Status change:** via `PUT /api/booking/{id}` with a full `BookingDto`; no dedicated transition endpoint or state machine.

**Delete:** ownership check, then `Payments.AnyAsync` guard; returns `400` if payments exist.

**Reliability findings:**
- Before optimization there was no overlap or availability check; double booking was possible. A first-line `AnyAsync` overlap check now returns `409 Conflict` for active overlapping bookings on the same vehicle.
- The check remains read-then-write. **A true race is still possible** without a serializable transaction or SQL lock; this is documented as remaining work, not claimed as solved.
- `UpdateBooking` catches `DbUpdateConcurrencyException`, but no `rowversion`/`ConcurrencyToken` exists, so concurrent updates are last-write-wins.
- Delete guards use `AnyAsync` then `Remove` — same check-then-act pattern.
- SQL CHECK on `Bookings.Status` allows only Pending/Confirmed/Cancelled, while `BookingDtoValidator` also allows Completed — validator and database disagree.
- Runtime verification of the new overlap path was **NOT performed** because write endpoints were excluded from testing to protect existing data.

---

## 7. Security Findings

| Area | Finding | Evidence |
|---|---|---|
| Authentication | JWT signed HMAC-SHA256, issuer/audience/lifetime validated, zero clock skew | `Program.cs`, `JwtService.cs` |
| Authorization | Roles + inline ownership; 13/13 local checks passed | `verify-api.mjs` output |
| Cross-user access | Other user's booking/profile returned 403; own records 200 | `verify-api.mjs` |
| Vehicle management | `[Authorize]` + Admin gates on create/update/delete | `VehicleController.cs` |
| Password hashing | Unsalted SHA-256 + Base64 — weak; migration recommended | `AuthService.HashPassword` |
| Admin user CRUD | Stores `dto.PasswordHash` verbatim; frontend sends plaintext there | `UserController.CreateUser/UpdateUser` |
| Refresh tokens | Random bytes returned, never stored/validated; endpoint is 400 stub | `AuthService`, `AuthController` |
| Secret management | Placeholder JWT key checked into `appsettings.json` | config read (value not reproduced) |
| SQL injection | EF parameterized LINQ throughout; no raw user SQL | all controllers |
| CORS | Allowlist of four localhost origins, any header/method | `Program.cs` |
| Exception handling | No global handler; auth catches return generic 500 | `Program.cs`, `AuthController` |
| Rate limiting / lockout | None | repository search |

No credentials, tokens or connection strings appear in this report or in benchmark output.

---

## 8. Performance Baseline

**Environment:** local Windows 11 laptop; .NET SDK 10.0.400 building `net8.0`; Node 26.13.1; SQL Server 2022 Express 16.0.1000.6; database `vehicle_booking` (12 users, 9 vehicles, 8 drivers, 10 bookings, 11 payments); connection string supplied only as a per-process environment variable, never written to config.

**Method:** dependency-free Node harness (`docs/benchmark.mjs`) signs a short-lived dev JWT internally from local appsettings (never printed), runs 5 warm-up requests per endpoint, then 300 measured requests at concurrency 5. Baseline and optimized builds ran as two separate local processes on ports 5016 and 5015; three interleaved trials per variant. 14,400 measured read requests, all HTTP 200.

**Initial single-run baseline (500 requests, concurrency 10, before A/B trials):**

| Endpoint | avg ms | p95 ms | RPS |
|---|---:|---:|---:|
| auth/me | 1.48 | 2.57 | 6586.9 |
| vehicle/list | 9.47 | 11.44 | 1046.6 |
| vehicle/detail | 3.75 | 5.45 | 2621.6 |
| vehicle/filter | 4.41 | 7.88 | 2230.3 |
| driver/list | 12.55 | 5.58 | 794.1 |
| booking/list | 4.97 | 6.32 | 1926.7 |
| payment/list | 7.05 | 11.94 | 1403.6 |
| user/list | 3.13 | 4.38 | 3137.3 |

This single run is noisy (note driver/list avg 12.55 with p95 5.58) and is retained only as a raw artifact. All published comparisons use the median of three interleaved trials.

---

## 9. Bottleneck Analysis

1. **Wasted joins:** `BookingController` and `PaymentController` used `Include`/`ThenInclude` for User, Vehicle and Payments, but every navigation is `[JsonIgnore]`. SQL joins executed, entities were materialized and tracked, and nothing was serialized.
2. **Change tracking on reads:** no `AsNoTracking()` anywhere; every read populated the change tracker.
3. **Missing indexes:** only PK and unique indexes exist. Estimated plan shows a `Clustered Index Scan` on `Vehicles` for `Type/IsAvailable/Capacity` filtering and nested-loops clustered scans on `Bookings`/`Payments` for the join pattern. FK columns `Bookings.UserID`, `Bookings.VehicleID` and `Payments.BookingID` have no supporting indexes.
4. **Unbounded reads:** all list endpoints return whole tables; dashboard issues four full-list calls; global search fetches all five collections.
5. **No caching:** vehicle catalogue data is re-read on every request.
6. **Booking integrity:** no overlap/availability check and no concurrency token.

---

## 10. Optimizations Implemented

| # | File / method | Problem | Change | Justification |
|---|---|---|---|---|
| 1 | `VehicleController.GetAllVehicles`, `GetVehicleById`, `FilterVehicles`, `GetVehicleTypes` | Read queries tracked entities | `.AsNoTracking()`; `FindAsync` → `FirstOrDefaultAsync` on detail | Read-only responses; no entity is updated afterwards |
| 2 | `DriverController.GetAllDrivers`, `GetDriverById`, `FilterDrivers`, `GetActiveDrivers` | Same tracking overhead | `.AsNoTracking()` | Same |
| 3 | `UserController.GetAllUsers`, `GetUserById` | Same tracking overhead | `.AsNoTracking()` | Read-only |
| 4 | `BookingController.GetAllBookings`, `GetBookingById` | Three `Include` joins producing materialized entities that are `[JsonIgnore]` | Removed all `Include` calls; `.AsNoTracking()` | Ownership uses only scalar `UserId`; payload unchanged (verified byte-for-byte) |
| 5 | `PaymentController.GetAllPayments` | Two `ThenInclude` chains never serialized | Removed; `.AsNoTracking()`; ownership via `p.Booking.UserId` predicate translated by EF | Same semantics, fewer joins |
| 6 | `PaymentController.GetPaymentById` | Includes Booking/User/Vehicle just to read the owner id | Scalar projection `new { Payment = p, BookingUserId = p.Booking.UserId }` | Preserves 403 for non-owner while avoiding entity materialization |
| 7 | `AuthService.AuthenticateAsync`, `ValidateUserAsync` | User lookup tracked an entity never updated | `.AsNoTracking()` | Read-only verification path |
| 8 | `BookingController.CreateBooking` | Double booking possible | `AnyAsync` overlap check over active, non-Cancelled bookings; returns `409 Conflict` | First-line domain guard; remaining race documented |
| 9 | Build hygiene | 8 nullable warnings from payment navigation dereferences | Removing unused includes eliminated 4 of them (8 → 4) | Side effect of change 5/6 |

**Deliberately not changed:** password hashing (needs a new package, forbidden), refresh/logout (needs schema change and explicit approval), index creation on the live database (requires approval), pagination (would alter response contract), frontend field drift (product decision required), and frontend auth integration (feature work, not optimization).

---

## 11. Before-and-After Benchmark Results

Median of three interleaved trials; 300 requests per endpoint per trial, concurrency 5; 5 warm-up requests excluded. Positive percentage = improvement.

| Endpoint | Baseline avg ms | Optimized avg ms | Avg Δ | Baseline p95 | Optimized p95 | p95 Δ | Baseline RPS | Optimized RPS | RPS Δ |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| auth/me | 1.01 | 0.79 | 21.78% | 1.93 | 1.48 | 23.32% | 4803.6 | 6136.8 | 21.72% |
| vehicle/list | 3.91 | 1.59 | 59.34% | 5.83 | 3.07 | 47.34% | 1266.0 | 3093.1 | 59.07% |
| vehicle/detail | 3.29 | 2.00 | 39.21% | 4.30 | 3.94 | 8.37% | 1507.7 | 2472.1 | 39.01% |
| vehicle/filter | 3.11 | 2.17 | 30.23% | 4.71 | 4.78 | -1.49% | 1593.8 | 2282.2 | 30.16% |
| driver/list | 2.68 | 1.56 | 41.79% | 4.30 | 2.61 | 39.30% | 1851.5 | 3155.9 | 41.33% |
| booking/list | 4.62 | 1.62 | 64.94% | 5.79 | 3.07 | 46.98% | 1075.6 | 3052.1 | 64.76% |
| payment/list | 5.42 | 1.55 | 71.40% | 6.91 | 2.68 | 61.22% | 914.1 | 3185.0 | 71.30% |
| user/list | 2.13 | 1.64 | 23.00% | 3.39 | 2.73 | 19.47% | 2330.8 | 3014.7 | 22.69% |

**Caveat:** two separate local processes were compared; JIT/GC/system load contribute variance (one trial showed the opposite direction for some endpoints). Medians across three interleaved trials reduce but do not eliminate this. The strongest causal evidence is the SQL work reduction below, not the raw millisecond deltas.

**Regression checks:**
- HTTP status distribution: 100% HTTP 200 for all 14,400 measured requests.
- Response payload size (median bytes): `auth/me` 119→119, `vehicle/list` 2041→2041, `booking/list` 1707→1707, `payment/list` 1128→1128. **No contract change.**
- Authorization: 13/13 checks passed after the change.
- Compiler warnings: 8 → 4; zero errors.

| Metric | Before | After | Improvement |
|---|---|---|---|
| Avg API latency (payment/list, median) | 5.42 ms | 1.55 ms | 71.4% |
| P95 API latency (payment/list, median) | 6.91 ms | 2.68 ms | 61.2% |
| Throughput (booking/list, median RPS) | 1075.6 | 3052.1 | 64.8% |
| SQL logical reads (booking join query) | 23 | 2 | 91.3% |
| Nullable compiler warnings | 8 | 4 | 50% |
| API error rate (controlled reads) | 0% | 0% | unchanged |
| SQL commands per request | 1 | 1 | unchanged (work per command reduced) |
| EF query execution time | NOT MEASURED | NOT MEASURED | — |
| Frontend render performance | NOT MEASURED | NOT MEASURED | — |
| Test coverage | NOT MEASURED (no test project) | NOT MEASURED | — |

---

## 12. EF Core Findings

- All database calls in controllers and services are already asynchronous (`ToListAsync`, `FindAsync`, `FirstOrDefaultAsync`, `AnyAsync`, `AddAsync`, `SaveChangesAsync`). No synchronous blocking calls were found.
- No `AsNoTracking()` existed before; now applied to eight read paths.
- `Include`/`ThenInclude` were used for serialization that could never happen because of `[JsonIgnore]`; removed.
- One query per request before and after — EF Core generated a single SQL command per endpoint; the gain came from simpler SQL and no entity tracking, not fewer round trips.
- Filter endpoints compose `IQueryable` correctly (`AsQueryable` + conditional `Where`) — server-side, not client-side.
- No explicit transactions; `SaveChangesAsync` uses EF's implicit transaction. No concurrency tokens.
- No EF Core query logging was enabled (intentionally, to avoid recording parameter values); SQL truth was established with `STATISTICS IO/TIME` and `SHOWPLAN_ALL`.

---

## 13. SQL Server Findings

**Schema (read-only inspection):** `vehicle_booking` on SQL Server 2022 Express. Five tables with identity PKs, unique indexes on `Users.Email`, `Vehicles.VehicleNumber`, `Drivers.Phone`, `Drivers.AssignedVehicleID`, CHECK constraints on roles/statuses, and `GETDATE()` defaults. No FK indexes on `Bookings.UserID`, `Bookings.VehicleID`, `Payments.BookingID`.

**STATISTICS IO (read-only):**

| Query | Tables / logical reads | Total |
|---|---|---:|
| Vehicle list | Vehicles: 2 | 2 |
| Vehicle detail by PK | Vehicles: 2 | 2 |
| Vehicle filter | Vehicles: 2 | 2 |
| Bookings with unused joins (baseline shape) | Payments: 21 + Bookings: 2 | 23 |
| Bookings without joins (optimized shape) | Bookings: 2 | 2 |
| Payments with booking navigation | Payments: 2 | 2 |

**Estimated plans (`SHOWPLAN_ALL`):** vehicle filter uses `Clustered Index Scan` on the PK with residual predicates for `Type`, `IsAvailable`, `Capacity`. The booking join plan uses `Nested Loops` with `Clustered Index Scan` on `Bookings` and `Payments` (Payments estimated 10 executions). Elapsed times were 0–3 ms on this small dataset.

**Physical reads:** 0 in all measured queries (pages cached). **Index changes:** none applied — the live database was not modified; proposed FK/filter indexes are documented as future work requiring approval.

---

## 14. Frontend Performance Findings

- `SearchContext.performSearch` calls five `getAll()` endpoints and filters in memory with a 300 ms debounce; it re-fetches all collections on every keystroke. `useEffect` omits `performSearch` from dependencies (ESLint warning).
- `Dashboard` fires four full-list requests in `Promise.all` and computes aggregates client-side.
- `Bookings` and `Payments` pages have no `.catch()` on initial loads; failures leave loading state.
- List pages render unbounded grids; no pagination or virtualization.
- `UserContext` fetches user id 1 as a mock; no auth header is attached anywhere in `api.ts`.
- **Baseline `npm run build`: FAILED** with 42 pre-existing TypeScript errors (unused imports/variables and field drift: `make`, `year`, `licensePlate`, `color`, `dailyRate`, `licenseNumber`, `status`, `experienceYears`). **Baseline `npm run lint`: FAILED** with pre-existing ESLint errors.
- LCP/CLS/INP and bundle size: **NOT MEASURED** (Lighthouse unavailable; no browser profiling performed). No frontend source was changed, so no frontend before/after comparison is claimed.

---

## 15. Testing and Coverage Results

| Check | Command | Result |
|---|---|---|
| Backend build (before) | `dotnet build Backend/Vehicle_Booking.csproj` | Succeeded, 8 warnings |
| Backend build (after) | same | Succeeded, 4 warnings, 0 errors |
| Backend tests | `dotnet test Backend/Vehicle_Booking.csproj` | Exit 0, **no test projects / no tests discovered** |
| Frontend build | `npm run build` | Failed (42 pre-existing TS errors) — unchanged by this work |
| Frontend lint | `npm run lint` | Failed (pre-existing ESLint errors) — unchanged |
| API smoke | `docs/benchmark.mjs` | 14,400 requests, 100% HTTP 200 |
| Auth/ownership | `node docs/verify-api.mjs` | 13/13 passed |
| Code coverage | — | **NOT MEASURED** (no coverage tooling configured) |
| Write-path runtime test (overlap) | — | **NOT PERFORMED** (no DB writes allowed) |

---

## 16. STAR-Based Resume Achievements

All numbers below come from the measurements in Section 11 and the raw artifacts in `docs/benchmark-*.json`, `docs/sql-*.txt` and `docs/verify-api.mjs`.

1. "Optimized ASP.NET Core 8 / EF Core read endpoints by removing `Include` chains whose navigation properties were `[JsonIgnore]` and applying `AsNoTracking()` across eight query paths; reduced median p95 latency 61% for payment listing (6.91→2.68 ms) and 47% for booking listing (5.79→3.07 ms) across three interleaved A/B trials."
2. "Cut SQL Server logical reads 91% (23→2) on the booking-listing query shape by eliminating unused navigation joins, verified with `STATISTICS IO` on SQL Server 2022 Express and an estimated plan showing nested-loop clustered index scans."
3. "Improved read throughput 71% for payment listing (914→3,185 RPS) and 65% for booking listing (1,076→3,052 RPS) at concurrency 5 using a dependency-free Node benchmark harness with locally signed JWTs and no database writes."
4. "Strengthened booking workflow reliability by adding an overlap guard that returns HTTP 409 for conflicting active bookings, while preserving role and ownership authorization — 13/13 local auth checks passed after the change."
5. "Reduced C# nullable compiler warnings 50% (8→4) by removing unnecessary navigation dereferences in `PaymentController`, with zero build errors before and after."
6. "Verified zero API contract regression after optimization: JSON response byte counts were identical for auth/me (119 B), vehicle list (2,041 B), booking list (1,707 B) and payment list (1,128 B)."
7. "Implemented JWT bearer authentication with HMAC-SHA256 signing, issuer/audience/lifetime validation, role-based attributes and inline resource-ownership checks across 38 REST endpoints."
8. "Built a reproducible local benchmarking workflow (Node built-in `http`/`crypto`, signed dev tokens generated internally) measuring average, median, p90/p95/p99, throughput and status distribution without credentials in output."
9. "Audited database access patterns and identified missing FK indexes on `Bookings.UserID`, `Bookings.VehicleID` and `Payments.BookingID`, documenting index-seek opportunities from actual estimated execution plans without modifying the live database."
10. "Executed a full booking reliability audit covering overlap detection, status handling, delete guards, transaction boundaries and concurrency-token gaps, and separated implemented fixes from production recommendations."
11. "Designed read-only SQL diagnostics using `STATISTICS IO/TIME` and `SHOWPLAN_ALL` on an existing local SQL Server instance without modifying user data or schema."
12. "Mapped and verified five EF Core entities, four relationships, unique indexes and CHECK constraints against the physical SQL Server schema and the fluent model configuration."

---

## 17. Strongest Four Resume Bullets

1. **Optimized ASP.NET Core 8 / EF Core read endpoints by removing `[JsonIgnore]`-only `Include` joins and applying `AsNoTracking()` across eight paths, cutting median p95 latency 61% on payment listing (6.91→2.68 ms) and 47% on booking listing (5.79→3.07 ms) across three interleaved A/B trials with byte-identical JSON responses.**
2. **Reduced SQL Server logical reads 91% (23→2) on the booking-listing query shape, validated with `STATISTICS IO` and estimated execution plans on SQL Server 2022 Express, without changing the live schema.**
3. **Raised read throughput 71% for payment listing (914→3,185 RPS) and 65% for booking listing (1,076→3,052 RPS) at concurrency 5, measured by a dependency-free Node harness using locally signed JWTs and 14,400 read-only requests.**
4. **Strengthened booking integrity with a 409 overlap guard and verified JWT role/ownership enforcement (13/13 authorization checks), while reducing nullable compiler warnings 50% (8→4) with zero build errors.**

**Backend Developer version:** bullets 1, 2, 3 plus: "Audited EF Core and SQL Server access paths, identifying missing FK indexes and documenting nested-loop clustered index scans from real estimated plans."

**Full Stack Developer version:** bullets 1, 3, 4 plus: "Verified API behavior end-to-end with a read-only Node harness covering authentication, role checks, ownership isolation and payload-size regression, while documenting frontend build/lint debt (42 TypeScript errors) and the missing Bearer-token integration."

### Interview explanations for the strongest bullets

- **How did you know the joins were wasteful?** Every navigation property in the entities is `[JsonIgnore]`, and Newtonsoft is configured with `ReferenceLoopHandling.Ignore`. Therefore `Include` materialized User/Vehicle/Payment graphs that were never serialized. Ownership checks use only scalar `UserId`. Removing them had no payload change — proven by identical response byte counts.
- **Why median of interleaved trials?** Single runs varied by >5× because of JIT/GC/system load. Running baseline and optimized processes alternately three times and taking the median avoids cherry-picking; I also report the raw single-run baseline as a noise example rather than hiding it.
- **Is the overlap guard a complete double-booking fix?** No. It is a first-line check. Two concurrent requests can still both pass before either insert commits. A production solution needs a serializable transaction or an application lock keyed by vehicle id. I explicitly label the remaining race.
- **Why not add indexes?** The live database was out of scope and the dataset has 9 vehicles/10 bookings, where index gains are unmeasurable. Estimated plans justify FK indexes at scale, but applying them required approval I did not have.

---

## 18. Limitations and Unmeasured Metrics

| Item | Status | Reason |
|---|---|---|
| Write-endpoint latency (create/update/delete) | NOT MEASURED | Would write to existing database; prohibited |
| Booking overlap runtime verification | NOT PERFORMED | Requires creating bookings; prohibited |
| EF Core SQL command execution time | NOT MEASURED | No logging enabled to avoid parameter exposure |
| SQL commands per request | Measured by source analysis only (1/request) | No EF command interceptor run |
| P99 latency | Available in raw JSON but not published | 300 samples/trial is thin for stable p99 |
| Frontend LCP/CLS/INP, bundle size | NOT MEASURED | Lighthouse/browser profiling unavailable |
| Frontend build/lint | Failed (pre-existing) | 42 TS errors; no frontend source changed |
| Test coverage | NOT MEASURED | No test project or coverage tool configured |
| Database index changes | Not applied | Requires explicit approval; live DB untouched |
| Password hashing upgrade | Not applied | Requires new dependency (forbidden) |
| Refresh/logout implementation | Not applied | Requires schema changes and approval |
| Deployment | None performed | Explicitly prohibited |

**Git state at the time of that audit:** modified `.gitignore` (pre-existing uncommitted work preserved) and six backend source files; new untracked `docs/` artifacts. No commit, no push and no staging had been performed at that point. No application was deployed or published.
