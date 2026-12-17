# Vehicle Booking System — Booking Lifecycle and Concurrency

## Booking lifecycle

- `POST /api/booking` creates a booking; `GET` lists (owner-scoped unless Admin); `GET/{id}` reads; `PUT/{id}` replaces all fields; `DELETE/{id}` removes a booking with no payments.
- Status is caller-supplied through `BookingDto`. The validator permits `Pending`, `Confirmed`, `Cancelled`, `Completed`; the SQL CHECK permits only `Pending`, `Confirmed`, `Cancelled`.
- `CreatedAt` defaults to `GETDATE()`.

## Availability and overlap rules

`BookingDtoValidator` requires `UserId > 0`, `VehicleId > 0`, a future `FromDateTime`, `ToDateTime > FromDateTime` and an allowed status.

Active means `Status != "Cancelled"`; a null status is treated as active. Two bookings overlap when, for the same `VehicleId`:

```text
existing.FromDateTime < new.ToDateTime && existing.ToDateTime > new.FromDateTime
```

The system does **not** check `Vehicle.IsAvailable`, does not prevent overlap through a database constraint, and does not calculate a fare.

## The race condition

The earlier implementation performed `AnyAsync(overlap)` then `AddAsync` + `SaveChangesAsync`. That read-then-write sequence is not atomic: two concurrent requests can both observe no overlap and both insert. A normal application check cannot fix it.

## Transaction and lock strategy

`CreateBooking` now:

1. Checks ownership (self unless Admin).
2. Starts an EF Core transaction with `BeginTransactionAsync`.
3. Calls `sp_getapplock` with:
   - `@Resource = 'VehicleBooking:Vehicle:{vehicleId}'`
   - `@LockMode = 'Exclusive'`
   - `@LockOwner = 'Transaction'`
   - `@LockTimeout = 10000`
   - status read from the procedure **return value** (`ParameterDirection.ReturnValue`; `sp_getapplock` has no `@Result` output parameter).
4. Re-checks overlap inside the lock.
5. Inserts, calls `SaveChangesAsync`, commits.
6. Returns `409 Conflict` for overlap or lock timeout, a generic `500` for unexpected exceptions, and `200` on success.

Because the lock is transaction-owned, it is held until commit or rollback (`await using` disposes the transaction on every exit path). The resource is per vehicle, so unrelated vehicles do not block each other.

## Conflict handling

HTTP 409 is used for both an active overlap and a lock timeout, with messages that do not reveal SQL details. This preserves the conflict contract introduced earlier.

## Booking sequence diagram

```mermaid
sequenceDiagram
    participant C as Client (JWT)
    participant MW as Middleware
    participant BC as BookingController
    participant DB as SQL Server
    C->>BC: POST /api/booking (Bearer JWT, BookingDto)
    MW->>BC: authenticated principal
    BC->>BC: ownership check (NameIdentifier vs dto.UserId)
    BC->>DB: BeginTransactionAsync
    BC->>DB: sp_getapplock (vehicle resource, transaction-owned)
    DB-->>BC: lock result >= 0 (or timeout)
    alt lock unavailable
        BC-->>C: 409 Conflict (retry)
    else lock acquired
        BC->>DB: AnyAsync overlap query
        alt overlapping active booking
            BC-->>C: 409 Conflict
        else no overlap
            BC->>DB: INSERT Booking + SaveChangesAsync
            BC->>DB: CommitAsync (releases lock)
            BC-->>C: 200 OK + Booking
        end
    end
```

## Kestrel HTTP integration tests

`Backend.Tests/HttpConcurrencyTests.cs` starts the real API as a child process on `http://127.0.0.1:5099` against the isolated `vehicle_booking_security_test` database, supplies a locally generated test JWT, and releases two real HTTP requests simultaneously with a `TaskCompletionSource` gate. It verifies the full path: HTTP → middleware → JWT → authorization → controller → EF → transaction → application lock → database.

| Scenario | Requests | HTTP 200 | HTTP 409 | Unexpected | Active overlapping rows |
|---|---:|---:|---:|---:|---:|
| Same vehicle, overlapping | 2 | 1 | 1 | 0 | 1 |
| Same vehicle, non-overlapping | 2 | 2 | 0 | 0 | 2 |
| Different vehicles | 2 | 2 | 0 | 0 | 0 |

Tests create only their own user/vehicles and delete only rows they created. An earlier blocking `Barrier` deadlocked; it was replaced with the non-blocking gate.

## Known limitations

- The lock is cooperative: other writers that do not take it can bypass it.
- No database-level constraint enforces non-overlap. Recommended indexes are documented in `VEHICLE_BOOKING_RECOMMENDED_INDEXES.sql` and were not executed.
- Lock timeout is ten seconds; a client may receive 409 under contention.
- Vehicle availability is not checked or updated by booking.
- Only two concurrent requests were exercised; high-load behaviour is not measured.
- No schema change was applied to the existing database.
