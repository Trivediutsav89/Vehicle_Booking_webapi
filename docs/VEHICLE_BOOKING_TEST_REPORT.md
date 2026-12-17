# Vehicle Booking System — Automated Backend Test Report

**Date:** 2026-12-17. **Environment:** .NET SDK 10.0.400, target `net8.0`, local Windows development machine, SQL Server 2022 Express, isolated database `vehicle_booking_security_test`.

---

## 1. Test project structure

`Backend.Tests/Vehicle_Booking.Tests.csproj` references `Backend/Vehicle_Booking.csproj`.

| Dependency | Version | Source |
|---|---:|---|
| Microsoft.NET.Test.Sdk | 17.5.0 | local NuGet cache |
| NUnit | 3.13.3 | local NuGet cache |
| NUnit3TestAdapter | 4.4.2 | local NuGet cache |
| Moq | 4.18.4 | local NuGet cache |

`FrameworkReference Microsoft.AspNetCore.App` supplies framework types. **No package was downloaded, installed or upgraded.**

| Test file | Tests | Focus |
|---|---:|---|
| `PasswordHasherTests.cs` | 12 | PBKDF2 600k format, unique salts, correct/incorrect verification, legacy SHA-256, old 100k PBKDF2 compatibility, work-factor upgrade detection, malformed hashes |
| `PasswordBenchmarkTests.cs` | 1 | Local hash/verify timing (category `Benchmark`) |
| `JwtConfigurationTests.cs` | 4 | Fail-fast configuration validation |
| `SensitiveDataTests.cs` | 4 | No password hash in DTOs, auth responses, lists or nested objects |
| `BookingValidatorTests.cs` | 6 | Date ranges, statuses, ids |
| `EndpointSecurityMetadataTests.cs` | 5 | Rate-limit and authorization attributes |
| `BookingConcurrencyTests.cs` | 3 | Controller-level SQL Server concurrency with isolated fixtures |
| `LegacyPasswordMigrationTests.cs` | 3 | Real login/database SHA-256 and 100k-to-600k migration |
| `HttpConcurrencyTests.cs` | 3 | Full Kestrel HTTP pipeline concurrency |
| **Total** | **41** | |

---

## 2. Results

**With `VEHICLE_BOOKING_TEST_CONNECTION` pointing to the isolated test database:**

```text
Test Run Successful.
Total tests: 41
     Passed: 41
     Failed: 0
    Skipped: 0
```

**Without the integration connection:**

```text
Total tests: 41
     Passed: 32
    Skipped: 9
     Failed: 0
```

The 9 skipped tests are the three concurrency fixtures and the three legacy-migration tests plus three Kestrel tests; they call `Assert.Ignore` when no isolated database is configured. `dotnet test` exit code 0 was not treated as sufficient — counts were read from the console logger outputs in `docs/dotnet-test-final.txt` and `docs/dotnet-test-no-db.txt`.

---

## 3. Password migration integration results (`LegacyPasswordMigrationTests`)

| Test | Result | Evidence |
|---|---|---|
| `LegacySha256Login_UpgradesStoredDatabaseHash` | Passed | `LEGACY_MIGRATION before_format=sha256 after_prefix=pbkdf2-sha256 after_iterations=600000`; stored hash changed, verifies with original password, invalid login left hash unchanged, second login did not rehash, response contained no `passwordHash` |
| `OldPbkdf2Login_UpgradesToTargetWorkFactor` | Passed | Database hash moved from 100,000 to 600,000 iterations, password unchanged |
| `ConcurrentLogins_DoNotOverwriteNewerHash` | Passed | Two simultaneous logins both succeeded; final stored hash PBKDF2 at 600,000 and verifiable |

These tests use real EF Core reads/writes against `vehicle_booking_security_test`; no real user account was touched. Created users were deleted in `TearDown`.

---

## 4. Kestrel HTTP concurrency results (`HttpConcurrencyTests`)

| Scenario | Requests | HTTP 200 | HTTP 409 | Unexpected | Active overlapping rows |
|---|---:|---:|---:|---:|---:|
| Same vehicle, overlapping | 2 | 1 | 1 | 0 | 1 |
| Same vehicle, non-overlapping | 2 | 2 | 0 | 0 | 2 |
| Different vehicles | 2 | 2 | 0 | 0 | 0 |

Raw output: `HTTP_CONCURRENCY same-overlap statusA=200 statusB=409 activeOverlaps=1`, `same-nonoverlap 200/200`, `different-vehicles 200/200`. All three tests passed. Test data was cleaned up: 0 test users, 0 `TEST-%` vehicles and 0 future-dated bookings remained.

---

## 5. Commands used

```powershell
dotnet restore Backend.Tests/Vehicle_Booking.Tests.csproj --ignore-failed-sources
dotnet build   Backend.Tests/Vehicle_Booking.Tests.csproj
$env:VEHICLE_BOOKING_TEST_CONNECTION = '<isolated local test connection string>'
dotnet test Backend.Tests/Vehicle_Booking.Tests.csproj --logger 'console;verbosity=normal'

# Filtered groups
dotnet test ... --filter 'FullyQualifiedName~PasswordBenchmarkTests'
dotnet test ... --filter 'FullyQualifiedName~LegacyPasswordMigrationTests'
dotnet test ... --filter 'FullyQualifiedName~HttpConcurrencyTests'
```

The isolated schema was created once with `sqlcmd -S localhost\SQLEXPRESS -E -i docs/VEHICLE_BOOKING_TEST_DB_SETUP.sql`. No command connected to production or to the existing `vehicle_booking` data for writes.

---

## 6. Not executed / not measured

| Item | Status | Reason |
|---|---|---|
| Coverage percentage | **NOT MEASURED** | No coverage tool configured |
| Frontend build/lint/tests | NOT EXECUTED | Out of scope; pre-existing TypeScript/ESLint failures remain |
| Registration/login via HTTP against real DB | NOT EXECUTED | Would create user records; migration verified via `AuthService` against isolated DB |
| Multi-instance rate limiting | NOT MEASURED | In-memory limiter is single-process |
| Higher concurrency than 2 requests | NOT MEASURED | Tests exercise pairwise races |

---

## 7. Regression notes

Previous optimizations remain intact: 14 `AsNoTracking()` usages, no unnecessary `Include` chains in booking/payment list paths (2 remaining `Include`s are required for payment ownership checks), scalar owner-id projection present, 409 conflict contract preserved, role/ownership checks preserved (13/13 runtime authorization checks from the previous phase). No new performance claim is made without a new benchmark.
