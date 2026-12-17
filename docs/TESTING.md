# Vehicle Booking System — Testing

## Test framework and project

`Backend.Tests/Vehicle_Booking.Tests.csproj` targets `net8.0` and references the backend project.

| Package | Version | Origin |
|---|---:|---|
| Microsoft.NET.Test.Sdk | 17.5.0 | local NuGet cache |
| NUnit | 3.13.3 | local NuGet cache |
| NUnit3TestAdapter | 4.4.2 | local NuGet cache |
| Moq | 4.18.4 | local NuGet cache |

No package was downloaded or upgraded for this work.

## Test categories

| Category | Tests | What is covered |
|---|---:|---|
| Password hashing and compatibility | 12 | 600k format, unique salts, correct/incorrect verification, legacy SHA-256, 100k PBKDF2, upgrade detection, malformed hashes |
| Password benchmark | 1 | Local hash/verify timing |
| JWT configuration | 4 | Missing/short secret, missing issuer/audience, invalid expiration |
| Sensitive-data regression | 4 | No password hash in DTOs, auth responses, lists or nested objects |
| Booking validation | 6 | Date ranges, statuses, ids |
| Endpoint security metadata | 5 | Rate-limit and authorization attributes |
| Controller SQL concurrency | 3 | Overlap, non-overlap, different vehicles |
| Database password migration | 3 | Real login/database hash upgrade |
| Kestrel HTTP concurrency | 3 | Full HTTP pipeline concurrency |
| **Total** | **41** | |

## Database-backed tests

An isolated SQL Server database `vehicle_booking_security_test` is created with `docs/VEHICLE_BOOKING_TEST_DB_SETUP.sql`. It does not touch the existing `vehicle_booking` database. Tests create their own users, vehicles and bookings, then delete only the rows they created.

`LegacyPasswordMigrationTests` logs in through the real `AuthService` after storing a legacy hash, then reads the database to confirm the hash is PBKDF2 at 600,000 iterations, that an invalid login leaves it unchanged, and that a second login does not rehash.

## Kestrel concurrency scenarios

`HttpConcurrencyTests` starts the API as a child process with a local test JWT secret, sends two authenticated HTTP requests released together by a `TaskCompletionSource` gate, and checks responses plus database rows.

| Scenario | Requests | 200 | 409 | Unexpected | Overlapping rows |
|---|---:|---:|---:|---:|---:|
| Same vehicle, overlapping | 2 | 1 | 1 | 0 | 1 |
| Same vehicle, non-overlapping | 2 | 2 | 0 | 0 | 2 |
| Different vehicles | 2 | 2 | 0 | 0 | 0 |

An earlier blocking `Barrier` deadlocked and was replaced by the non-blocking gate.

## Running tests locally

```powershell
dotnet build Backend.Tests/Vehicle_Booking.Tests.csproj
dotnet test  Backend.Tests/Vehicle_Booking.Tests.csproj --logger 'console;verbosity=normal'

# Include the 9 database-backed integration tests:
$env:VEHICLE_BOOKING_TEST_CONNECTION = '<local connection string to vehicle_booking_security_test>'
dotnet test Backend.Tests/Vehicle_Booking.Tests.csproj --logger 'console;verbosity=normal'
```

No real credential, connection string or token value is included in this document. Set the environment variable locally to your own isolated test database; integration tests stay skipped when it is absent. If the connection string does not name the isolated test database, the integration fixtures skip themselves as a safety guard.

## Verified results

| Configuration | Discovered | Executed | Passed | Failed | Skipped |
|---|---:|---:|---:|---:|---:|
| With isolated DB connection | 41 | 41 | 41 | 0 | 0 |
| Without connection | 41 | 32 | 32 | 0 | 9 |

Counts were read from `dotnet test` console logger output, not inferred from exit codes.

## Regression coverage

Previous security and performance work remains verified: `AsNoTracking()` read paths, removal of unnecessary `Include` chains, scalar owner projection, 409 conflict contract, role and ownership checks, and no password hashes in responses.

## Remaining gaps

- Coverage percentage: **NOT MEASURED** (no coverage tool configured).
- Frontend tests and production build/lint are tracked separately in `FRONTEND_REMEDIATION.md`.
- Multi-instance rate limiting and load above two concurrent requests are not measured.
- Refresh-token/logout behaviour has no tests because it is not implemented.
