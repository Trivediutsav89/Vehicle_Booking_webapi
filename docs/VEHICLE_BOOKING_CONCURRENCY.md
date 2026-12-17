# Vehicle Booking System — Concurrency Safety Report

**Date:** 2026-12-17. **Scope:** local development. No deployment and no schema changes applied.

---

## 1. Original race condition

`BookingController.CreateBooking` previously performed:

1. `AnyAsync(b => b.VehicleId == id && b.Status != "Cancelled" && b.FromDateTime < to && b.ToDateTime > from)`
2. `AddAsync` + `SaveChangesAsync`

Both steps used the ambient connection with no transaction or lock. Two concurrent requests could both observe no conflict before either insert committed, producing overlapping active bookings for the same vehicle. The earlier audit correctly classified this as a read-then-write race and explicitly did **not** claim it was fixed.

---

## 2. Booking overlap rules (verified in source)

- `FromDateTime < new.ToDateTime && ToDateTime > new.FromDateTime` — strict overlap.
- Only bookings with `Status != "Cancelled"` are treated as active (this is the pre-existing business rule; a null status is therefore treated as active).
- Scoped by `VehicleId`.
- `BookingDtoValidator` additionally requires a future start date, end after start, and status in `Pending/Confirmed/Cancelled/Completed`.
- Authorization and ownership checks run before the transaction and are unchanged.

---

## 3. Implemented transaction and lock strategy

`CreateBooking` now:

1. Authorizes the caller (self unless Admin) — unchanged.
2. Calls `context.Database.BeginTransactionAsync()`.
3. Executes `sp_getapplock` with:
   - `@Resource = "VehicleBooking:Vehicle:{vehicleId}"`
   - `@LockMode = 'Exclusive'`
   - `@LockOwner = 'Transaction'`
   - `@LockTimeout = 10000`
   - the status read from the procedure **return value** (`ParameterDirection.ReturnValue`) — verified against SQL Server, since `sp_getapplock` has **no** `@Result` output parameter.
4. Runs the overlap query *after* acquiring the lock.
5. Inserts and calls `SaveChangesAsync`, then `CommitAsync`.
6. Returns the same `409 Conflict` payload for an overlap as before.

**Lock scope:** one resource string per vehicle, so unrelated vehicles do not contend. The transaction-owned lock is held until `CommitAsync` or automatic rollback (`await using`) — there is no path that releases it early.

**Failure handling:**
- Procedure return value < 0 (timeout/cancel/deadlock/parameter error) → `409 Conflict` with a generic retry message.
- Any exception → transaction rolls back on dispose, API returns generic `500` without SQL details.
- EF enlists the normal queries in the same transaction automatically.

**Recommended index (NOT executed):** `docs/VEHICLE_BOOKING_RECOMMENDED_INDEXES.sql` contains `IX_Bookings_VehicleId_Period`, `IX_Bookings_UserId`, `IX_Payments_BookingId` and `IX_Vehicles_Type_Available`. It was never run against the existing database.

---

## 4. Concurrency test methodology and results

Tests live in `Backend.Tests/BookingConcurrencyTests.cs` and use real SQL Server connections (`UseSqlServer`) with separate `DbContext` instances and separate controllers. They are skipped unless `VEHICLE_BOOKING_TEST_CONNECTION` points to a local test database. All test bookings use far-future dates (2099) and are removed in `TearDown` by the ids the test created. No existing row is changed.

| Test | Requests | Success (200) | Conflict (409) | Unexpected | Leftover rows |
|---|---:|---:|---:|---:|---:|
| `ConcurrentOverlappingBookings_AtMostOneSucceeds` | 2 | 1 | 1 | 0 | 0 |
| `ConcurrentNonOverlappingBookings_OnSameVehicle_BothSucceed` | 2 | 2 | 0 | 0 | 0 |
| `ConcurrentBookings_ForDifferentVehicles_BothSucceed` | 2 | 2 | 0 | 0 | 0 |

**Total:** 6 concurrent requests, 5 successes, 1 conflict, 0 unexpected errors, 0 leftover test bookings.

An earlier run of these tests failed with two HTTP 500s; the root cause was the incorrect assumption that `sp_getapplock` exposes an `@Result` output parameter. SQL Server rejected the call. After switching to `ParameterDirection.ReturnValue`, all three tests passed. This is recorded rather than hidden.

**Commands:**
```powershell
$env:VEHICLE_BOOKING_TEST_CONNECTION = '<local test connection string>'
dotnet test Backend.Tests/Vehicle_Booking.Tests.csproj --filter 'FullyQualifiedName~BookingConcurrencyTests'
```

---

## 5. Kestrel HTTP-level integration tests

`Backend.Tests/HttpConcurrencyTests.cs` now verifies the **complete** path: real HTTP request → Kestrel → JWT middleware → authorization → controller → EF Core → SQL Server transaction → `sp_getapplock` → database result.

**Architecture:** the NUnit fixture starts the real API as a local `dotnet run --no-build --no-launch-profile` child process on `http://127.0.0.1:5099`, pointed at the isolated `vehicle_booking_security_test` database with a test-only JWT secret supplied through the process environment. Requests are sent with two real HTTP clients' tasks released together by a `TaskCompletionSource` gate (no arbitrary sleeps). Each test creates its own user and vehicle(s) and deletes only the rows it created. `Microsoft.AspNetCore.Mvc.Testing` was **not** cached, so no new package was added.

| Scenario | Requests | HTTP 200 | HTTP 409 | Unexpected | Active overlapping rows after |
|---|---:|---:|---:|---:|---:|
| Same vehicle, overlapping | 2 | 1 | 1 | 0 | 1 |
| Same vehicle, non-overlapping | 2 | 2 | 0 | 0 | 2 |
| Different vehicles | 2 | 2 | 0 | 0 | 0 |

Raw output (`docs/dotnet-test-http-concurrency.txt`):
```text
HTTP_CONCURRENCY same-overlap statusA=200 statusB=409 activeOverlaps=1
HTTP_CONCURRENCY same-nonoverlap statusA=200 statusB=200 activeOverlaps=2
HTTP_CONCURRENCY different-vehicles statusA=200 statusB=200 activeOverlaps=0
Total tests: 3   Passed: 3
```

An earlier attempt using a blocking `Barrier` inside async methods deadlocked; it was replaced with a non-blocking `TaskCompletionSource` gate. The failed run was stopped and its test-created rows removed before re-running.

**Cleanup verified:** after the HTTP run, isolated DB contained 0 test users, 0 `TEST-%` vehicles and 0 bookings with dates from 2099 onward. The existing `vehicle_booking` database row counts stayed at 12 users / 10 bookings.

---

## 6. Limitations

- The controller-level tests call `BookingController` directly; the newer Kestrel tests cover the full HTTP path. Rate limiting applies only to auth endpoints and is not exercised by booking concurrency tests.
- `sp_getapplock` is cooperative: any other writer that does not take the same lock can still bypass it.
- There is still no database constraint enforcing non-overlap; the recommended index does not enforce integrity.
- Lock timeout is 10 seconds; under extreme contention a client may receive 409 and retry.
- Application locks are database-scoped; multiple databases or instances need a consistent resource convention.
- Only two concurrent requests were exercised; higher load was not measured.
- No schema/index change was applied to the existing database.
