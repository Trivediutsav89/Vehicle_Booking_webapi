# Vehicle Booking System — Technical Interview Overview

Public-safe guide for engineers exploring the codebase. All claims trace to source files and test suites in this repository. See [ARCHITECTURE.md](ARCHITECTURE.md) for diagrams and [ENGINEERING_HIGHLIGHTS.md](ENGINEERING_HIGHLIGHTS.md) for measured results.

---

## A. 2-minute explanation
"This is an ASP.NET Core 8 Web API backed by EF Core 8 and SQL Server, with a React 19/Vite admin UI. It manages users, vehicles, drivers, bookings and payments through 38 REST endpoints with JWT bearer authentication, role and ownership authorization, FluentValidation, and fail-fast JWT configuration. The core backend engineering is concurrency control: booking creation and updates both use transaction-owned SQL Server `sp_getapplock` per vehicle plus overlap checks, proven by 12 EF and live-HTTP concurrency tests. Passwords were migrated from unsalted SHA-256 to versioned PBKDF2-HMAC-SHA256 at 600,000 iterations with a race-safe conditional on-login upgrade. 54 NUnit tests pass, including 21 real SQL Server and Kestrel integration tests, and NuGet reports zero vulnerable packages."

## B. 5-minute explanation
- **Problem:** fleet administration needs one API over five related entities where two users cannot book the same vehicle for overlapping periods, even under simultaneous requests.
- **Architecture:** `Program.cs` composes CORS → rate limiter → JWT authentication → authorization → controllers; five resource controllers call EF Core directly, auth uses scoped `IAuthService`, `IJwtService`, `IPasswordHasher`. Frontend is a separate React admin panel (no customer booking portal).
- **Core engineering:** `sp_getapplock` with `@LockOwner=Transaction` and RETURN-value checking (not an OUTPUT parameter), overlap predicate `existing.From < new.To && existing.To > new.From` excluding `Status="Cancelled"`, `await using` rollback; restricted `SelfUpdateUserDto` + role-gated admin route; versioned PBKDF2 600k with conditional SQL upgrade.
- **Testing:** 54/54 NUnit tests (33 unit + 21 SQL Server/Kestrel integration), guarded by `vehicle_booking_security_test` DB-name check.

## C. 15-minute explanation
**Database:** five tables with `INT IDENTITY` keys, unique indexes on `Users.Email`, `Vehicles.VehicleNumber`, `Drivers.Phone`, `Drivers.AssignedVehicleID`, foreign keys with delete guards, provisioned by SQL scripts (no EF migrations). No DB-level overlap constraint exists; protection lives in API transactions.

**Auth & authorization:** JWT HS256 validates issuer, audience, signature and lifetime with `ClockSkew = TimeSpan.Zero`; startup fails fast without a ≥32-char key. `[Authorize]` on five resource controllers, `[Authorize(Roles="Admin")]` on admin writes, plus inline ownership checks comparing `UserId` to `NameIdentifier`. `PUT /api/User/me` binds only `SelfUpdateUserDto`; `PUT /api/User/{id}` requires Admin role.

**Concurrency:** Create and Update both run inside an EF transaction; Update locks both original and target vehicles in ascending order to avoid deadlocks, reloads the tracked row under lock, excludes its own `BookingId`, and returns 409 on overlap or lock timeout. Lock failure is read from the `sp_getapplock` RETURN value (an earlier `@Result` OUTPUT-parameter bug is documented in `docs/BOOKING_CONCURRENCY.md`).

**Password migration:** `$pbkdf2-sha256$<iterations>$<salt>$<key>` (600,000 iterations, 16-byte salt, 32-byte key, `FixedTimeEquals`). Legacy SHA-256 and older 100k PBKDF2 hashes still verify and upgrade on successful login via conditional `UPDATE ... WHERE UserID=@id AND PasswordHash=@old` so concurrent logins cannot clobber a newer hash.

**Trade-offs & limitations:** rate limiting is in-memory per connection IP (5/min on login/register), not distributed; refresh tokens are generated but not stored (`/refresh` returns 400); frontend has no login flow or Bearer token wiring and has npm advisories; `TestController` diagnostic endpoints remain; 4 pre-existing nullable warnings; no pagination; no EF migrations; local verification only (no staging/production deployment).

---

## D. 20 technical questions (answer outlines)

### Architecture & design
1. **Why use `sp_getapplock` instead of a DB unique constraint or optimistic concurrency?** Overlapping intervals aren't expressible as a simple unique key; application lock serializes per vehicle without locking the whole table. (`BookingController.cs:66-140,145-225`)
2. **Why is the backend structured as controllers + three auth services?** Auth/JWT/hashing benefit from interfaces and reuse; resource CRUD is thin EF code — an honest N-tier trade-off, not full clean architecture. (`Program.cs`, `Services/`)
3. **What does `JwtConfiguration.Validate` do?** Fails fast at startup on missing/<32-byte secret or invalid expiry; never logs the secret. (`JwtConfiguration.cs`, `Program.cs:16`)
4. **Why is Swagger Development-only?** Avoids exposing the API catalogue in production; Swagger UI includes Bearer authorize support. (`Program.cs:90-120,141-145`)
5. **Why Newtonsoft `ReferenceLoopHandling.Ignore`?** Handles EF navigation cycles in serialized entities; response DTOs still exclude auth fields. (`Program.cs:84-88`, `Models/*Dto*`)

### Backend & database
6. **How does the overlap predicate work?** Same `VehicleId`, `Status != "Cancelled"`, `existing.From < new.To && existing.To > new.From`; touching endpoints are not conflicts. (`BookingController.cs:89-91`, `:201-206`)
7. **Why read the `sp_getapplock` RETURN value?** The procedure reports grant/timeout via RETURN value, not an `@Result` OUTPUT parameter — prior bug documented in `docs/BOOKING_CONCURRENCY.md` and code comment `BookingController.cs:127`.
8. **How do you avoid deadlocks when a booking changes vehicle?** Lock original and target vehicle IDs in ascending order; create locks only its single target. (`BookingController.cs:169-186`)
9. **What did EF Core performance work change?** Removed unused `Include`/`ThenInclude` joins, `AsNoTracking` reads, scalar owner-id lookups; prior local microbenchmark: list endpoints avg 3.91–5.42 ms → 1.55–1.64 ms. (`docs/EF_CORE_PERFORMANCE.md`, `VEHICLE_BOOKING_PERFORMANCE_BENCHMARKS.md`)
10. **Why no EF migrations?** DB-first scaffold from existing SQL Server schema; scripts in `Backend/database/` and `docs/VEHICLE_BOOKING_TEST_DB_SETUP.sql` — documented limitation.

### Security & testing
11. **How was privilege escalation closed?** Dedicated `SelfUpdateUserDto` on `PUT /api/User/me` (identity from claim, no Role/IsActive) and `[Authorize(Roles="Admin")]` on `PUT /api/User/{id}`; 6 HTTP tests prove it. (`Controllers/UserController.cs:88-138`, `Backend.Tests/UserUpdateAuthorizationTests.cs`)
12. **How is PBKDF2 work factor chosen and verified?** 600,000 iterations, 16-byte salt, 32-byte key, fixed-time compare; 12 hasher tests + measured 143 ms hash / 139.10 ms verify median in Phase 2. (`Services/PasswordHasher.cs`, `Backend.Tests/PasswordHasherTests.cs`)
13. **How does legacy hash upgrade avoid races?** Tracked user + conditional `UPDATE ... WHERE PasswordHash = @old`; `ConcurrentLogins_DoNotOverwriteNewerHash` proves only the first writer wins. (`Services/AuthService.cs:165-176`, `LegacyPasswordMigrationTests.cs`)
14. **How are 21 integration tests kept out of production DBs?** `Assert.Ignore` unless `VEHICLE_BOOKING_TEST_CONNECTION` contains `vehicle_booking_security_test` (guards in `BookingConcurrencyTests.cs`, `HttpConcurrencyTests.cs`, `LegacyPasswordMigrationTests.cs`, `UserUpdateAuthorizationTests.cs`, `BookingUpdateSecurityTests.cs`).
15. **How was concurrency tested at HTTP level?** Live Kestrel server + SQL Server: simultaneous overlapping create/update requests yield one 200 + one 409, `activeOverlaps=1`; FK update failure proves rollback. (`HttpConcurrencyTests.cs`, `BookingUpdateSecurityTests.cs`)

### Debugging & trade-offs
16. **How do you handle booking-update rollback?** `await using var transaction` disposes on early return or exception; `DbUpdateConcurrencyException` → 404 if row gone, 409 if modified; other exceptions → generic 500 without SQL details. (`BookingController.cs:145-225`)
17. **Why is in-memory rate limiting a limitation?** Per-process fixed window (5/min per connection IP), not shared across instances, and forwarded headers are untrusted (proxy caveat). (`Program.cs:51-72`)
18. **Why is JWT role demotion not immediate?** Role claim lives in the token until expiry/re-login; no revocation list. (`Services/JwtService.cs`, `Program.cs:26-46`)
19. **What remains on the frontend?** No login page or Bearer token wiring (`src/context/UserProvider.tsx:11` TODO), hardcoded `http://localhost:5015/api`, and npm advisories — documented rather than hidden. (`README.md` §18, §21)
20. **Is it production-ready?** No — local/portfolio scope; backend fixes verified locally, staging/production verification and frontend auth remain pending. (`README.md` scope note)

---

## E. Difficult follow-up questions

| Question | Short answer | Detailed explanation / source / follow-up |
|---|---|---|
| Why `sp_getapplock`? | Per-vehicle serialization inside the transaction. | Lock is held until commit/rollback, released automatically; `@LockTimeout=10000` prevents indefinite waits. `BookingController.cs:115-140`; *follow-up:* why not lock the whole table? (throughput on unrelated vehicles). |
| How does the overlap check work? | Half-open interval intersection on same vehicle. | `From < newTo && To > newFrom`, ignoring `Cancelled`; on update excludes `BookingId != id`. *follow-up:* what about adjacent bookings? (allowed, strict inequalities). |
| How do you avoid deadlocks? | Ascending order for both vehicle IDs. | Update locks `min(original,target)` then `max(...)`; creation holds only one lock, so no cycle. *follow-up:* what if two requests swap vehicles? (same ordered locks). |
| Why PBKDF2 600,000 iterations? | Resists offline guessing at ~140 ms/guess. | Versioned hash supports work-factor upgrades; rate limiting and login cost balanced. `PasswordHasher.cs:23-37`; *follow-up:* why not bcrypt/Argon2? (PBKDF2 is FIPS-compatible, built into .NET). |
| How does legacy upgrade avoid races? | Conditional UPDATE on old hash. | Two concurrent logins: second `WHERE PasswordHash = @old` affects 0 rows. `AuthService.cs:171-176`; *follow-up:* what if upgrade fails? (login still succeeds once; retries next login). |
| How were concurrent updates tested? | Live HTTP + SQL Server simultaneous PUTs. | `BookingUpdateSecurityTests.cs` verifies one 200 + one 409, 1 active overlap, plus unchanged-dates success and FK rollback. *follow-up:* how many requests? (two simultaneous conflicting requests, not sustained load). |
| Why is a DTO important for authorization? | Prevents mass assignment. | `SelfUpdateUserDto` exposes only Name/Email/Password; `Role`/`IsActive`/`PasswordHash` cannot be bound on self-service path. *follow-up:* what about admin updates? (separate `[Authorize(Roles="Admin")]` route with `UserDto`). |
| What are remaining frontend/security limits? | No frontend auth, in-memory limiter, no DB overlap constraint, npm advisories. | Documented in `README.md` §21 and `docs/ENGINEERING_HIGHLIGHTS.md` §3; no staging/production verification performed. |
