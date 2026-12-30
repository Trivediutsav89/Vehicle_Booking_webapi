# Vehicle Booking System — Local Development Guide

Prerequisites, configuration, database setup, test execution, and API examples for local development only. **Never point test scripts or `VEHICLE_BOOKING_TEST_CONNECTION` at a production database.**

## 1. Prerequisites
- .NET 8 SDK (verified with SDK 10.0.400 building `net8.0`)
- Node.js + npm (frontend)
- Local SQL Server (Express or compatible), authenticated via Windows integrated security (`Trusted_Connection=True`) or SQL authentication
- `sqlcmd` (SQL Server command-line tool) for the setup scripts

## 2. Configuration (no secrets committed)
`Backend/appsettings.json` holds **no JWT signing key**. Supply required values via environment variables or .NET user-secrets:

| Variable | Purpose | Required |
|---|---|---|
| `JwtSettings__SecretKey` | HS256 signing key, **≥32 characters**; startup fails fast if absent/short | Yes |
| `ConnectionStrings__DefaultConnection` | SQL Server connection string (`vehicle_booking` database) | Yes |
| `ASPNETCORE_ENVIRONMENT` | `Development` enables Swagger at `/swagger` | Optional |
| `VEHICLE_BOOKING_TEST_CONNECTION` | Isolated test DB (`vehicle_booking_security_test`); tests refuse to run otherwise | Only for integration tests |

PowerShell example (replace with your own local values; never commit them):
```powershell
$env:JwtSettings__SecretKey = '<your-local-random-32+-char-key>'
$env:ConnectionStrings__DefaultConnection = 'Server=localhost\SQLEXPRESS;Database=vehicle_booking;Trusted_Connection=True;TrustServerCertificate=True;'
```

## 3. Database setup
Schema is DB-first (SQL scripts in `Backend/database/`); there are no EF migrations.

```powershell
# Fresh local schema + sample data (destructive: drops/recreates vehicle_booking)
sqlcmd -S "localhost\SQLEXPRESS" -E -b -i Backend\database\fresh_database.sql
# Optional patches: add_image_url.sql, add_admin_user.sql (demo scripts only)

# Isolated test database (non-destructive to your application database)
sqlcmd -S ".\SQLEXPRESS" -E -b -i docs\VEHICLE_BOOKING_TEST_DB_SETUP.sql
```
`docs/VEHICLE_BOOKING_TEST_DB_SETUP.sql` creates `vehicle_booking_security_test` with Users, Vehicles, Drivers, Bookings, Payments; all integration fixtures call `Assert.Ignore` unless the test connection string contains that database name.

## 4. Run backend & frontend
```powershell
dotnet build Backend\Vehicle_Booking.csproj
dotnet run --project Backend\Vehicle_Booking.csproj --no-build
# Swagger (Development): http://localhost:5015/swagger
```
```powershell
cd vehicle-booking-frontend
npm ci
npm run dev      # http://localhost:5173
npm run lint
npm run build    # tsc -b && vite build
```
> The frontend has **no login flow and does not attach an Authorization header**; protected API calls from the UI return 401. Use Swagger (Bearer authorize) or an external API client to exercise protected endpoints. The API base URL is hardcoded to `http://localhost:5015/api` in `src/services/api.ts`.

## 5. Tests
```powershell
# Unit tests only (integration tests skipped by safety guard)
dotnet test Backend.Tests\Vehicle_Booking.Tests.csproj --filter "TestCategory!=Integration"

# Complete suite including SQL Server / Kestrel integration tests
$env:VEHICLE_BOOKING_TEST_CONNECTION = 'Server=.\SQLEXPRESS;Database=vehicle_booking_security_test;Trusted_Connection=True;TrustServerCertificate=True;'
dotnet test Backend.Tests\Vehicle_Booking.Tests.csproj

# NuGet vulnerability check
dotnet list Backend\Vehicle_Booking.csproj package --vulnerable --include-transitive
```
Expected: **54/54 passed** (33 unit + 21 integration) with the isolated test DB; 33 passed / 21 skipped without it. `docs/VEHICLE_BOOKING_TEST_DB_SETUP.sql` must be applied first.

## 6. API usage examples (Swagger / PowerShell)
```powershell
$base = "http://localhost:5015/api"

# Register (rate limited 5/min per connection IP)
$register = @{ name = "Local User"; email = "local@example.com"; password = "StrongPass123!" } | ConvertTo-Json
Invoke-RestMethod -Uri "$base/Auth/register" -Method Post -ContentType "application/json" -Body $register

# Login -> obtain JWT
$login = @{ email = "local@example.com"; password = "StrongPass123!" } | ConvertTo-Json
$auth = Invoke-RestMethod -Uri "$base/Auth/login" -Method Post -ContentType "application/json" -Body $login
$headers = @{ Authorization = "Bearer $($auth.token)" }

# Protected list endpoint
Invoke-RestMethod -Uri "$base/Vehicle" -Headers $headers

# Create booking (409 on overlapping reservation or lock timeout)
$booking = @{ userId = $auth.user.userId; vehicleId = 1; fromDateTime = "2099-01-01T09:00:00"; toDateTime = "2099-01-01T12:00:00"; status = "Pending" } | ConvertTo-Json
Invoke-RestMethod -Uri "$base/Booking" -Method Post -Headers $headers -ContentType "application/json" -Body $booking
```
`AuthController.RefreshToken` returns HTTP 400 ("not implemented"); refresh tokens are generated but not stored.

## 7. Troubleshooting
| Symptom | Cause / fix |
|---|---|
| Startup throws about `JwtSettings__SecretKey` | Fail-fast validation: set a ≥32-character signing key via env var/user-secrets. |
| Integration tests all skipped | `VEHICLE_BOOKING_TEST_CONNECTION` unset or does not contain `vehicle_booking_security_test` (deliberate guard). |
| Frontend pages show 401 | Frontend does not send Bearer tokens yet; use Swagger/API client. |
| `CS8602` nullable warnings | 4 pre-existing warnings in `PaymentController.cs`; build still succeeds. |
| `429 Too Many Requests` on login/register | Fixed-window limiter (5/min per connection IP); wait for window or use a distinct test IP. |
| `409` on booking create/update | Overlapping active reservation or `sp_getapplock` timeout; choose a non-overlapping period/retry. |

## 8. CI workflow equivalent
`.github/workflows/ci.yml` runs on pushes to `main` and pull requests (`contents: read`): backend restore/build + 33 unit tests; frontend `npm ci`, lint, build; and an **opt-in** integration job (`ENABLE_SQLSERVER_INTEGRATION=true` + synthetic CI-only `CI_SA_PASSWORD`) that provisions an ephemeral SQL Server 2022 container for the 21 integration tests. Without that opt-in secret, integration tests are **not run and not reported as passing**. Workflow authored and YAML-validated locally; **not yet executed on GitHub** (no badge). Run §5 locally for the exact equivalent.

## 9. Public documentation map
- [README.md](../README.md) — 60-second overview and setup summary.
- [ARCHITECTURE.md](ARCHITECTURE.md) — 6 Mermaid diagrams and request lifecycle.
- [ENGINEERING_HIGHLIGHTS.md](ENGINEERING_HIGHLIGHTS.md) — verified results and boundaries.
- [BOOKING_CONCURRENCY.md](BOOKING_CONCURRENCY.md), [AUTHENTICATION_AND_SECURITY.md](AUTHENTICATION_AND_SECURITY.md), [TESTING.md](TESTING.md) — prior deep dives.
