# Contributing — Vehicle Booking System

Thanks for your interest in this ASP.NET Core 8 + EF Core 8 + SQL Server Web API and React 19/Vite admin UI. Contributions should preserve transaction safety, authorization boundaries, and integration-test evidence.

## Prerequisites
- .NET 8 SDK
- Node.js + npm
- Local SQL Server (Express or compatible)
- `sqlcmd` for local schema and isolated test database setup

## Local setup
```powershell
dotnet build Backend\Vehicle_Booking.csproj
sqlcmd -S "localhost\SQLEXPRESS" -E -b -i Backend\database\fresh_database.sql
sqlcmd -S ".\SQLEXPRESS" -E -b -i docs\VEHICLE_BOOKING_TEST_DB_SETUP.sql

$env:JwtSettings__SecretKey = '<your-local-random-32+-char-key>'
$env:ConnectionStrings__DefaultConnection = '<your-local-SQL-Server-connection>'
dotnet run --project Backend\Vehicle_Booking.csproj

cd vehicle-booking-frontend
npm ci
npm run dev
```
See [docs/LOCAL_DEVELOPMENT.md](docs/LOCAL_DEVELOPMENT.md) for full environment variables, API examples, and troubleshooting. Never commit `JwtSettings__SecretKey` or real connection strings; `appsettings.json` intentionally contains no signing key and the app fails fast without one.

## Checks to run before proposing a change
```powershell
dotnet build Backend\Vehicle_Booking.csproj
dotnet test Backend.Tests\Vehicle_Booking.Tests.csproj --filter "TestCategory!=Integration"
$env:VEHICLE_BOOKING_TEST_CONNECTION = '<isolated vehicle_booking_security_test connection>'
dotnet test Backend.Tests\Vehicle_Booking.Tests.csproj
dotnet list Backend\Vehicle_Booking.csproj package --vulnerable --include-transitive
cd vehicle-booking-frontend
npm run lint
npm run build
```
Integration tests refuse to run unless `VEHICLE_BOOKING_TEST_CONNECTION` names the isolated `vehicle_booking_security_test` database — never bypass this guard or use a production SQL Server.

## Branch & commit conventions
- Branch names: `feat/<short-slug>`, `fix/<short-slug>`, `docs/<short-slug>`, `test/<short-slug>`, `chore/<short-slug>`.
- Commits: Conventional Commits (`feat:`, `fix:`, `docs:`, `test:`, `refactor:`, `chore:`) with a concise imperative subject.
- Keep diffs focused; include HTTP-level integration tests for changes to booking concurrency, ownership, or password handling.

## Reporting bugs
Open a **Bug report** issue with reproduction steps, expected vs. actual behavior, HTTP status codes (if any), and redacted logs. Remove emails, JWTs, passwords, connection strings, and personal data. Never attach `appsettings` secrets or `.env` files.

## Proposing changes
1. Open an issue for substantial changes before implementing.
2. Create a branch, run all checks above, and open a pull request describing behavior changes, tests added, and security implications.
3. Do not remove or weaken `sp_getapplock` locking, overlap checks, PBKDF2 work factor (600,000), or DTO authorization boundaries.

## Security vulnerability reporting
**Do not open a public issue for a security vulnerability.** Use GitHub private vulnerability reporting or contact the owner privately with minimal reproduction details and no live credentials.

## Prohibited
- Never commit JWT signing keys, passwords, connection strings with credentials, or personal data.
- Never point tests or CI at a production SQL Server.
- Never replace DTO-bound input with raw EF entities on user-facing endpoints.

## License
No `LICENSE` file is present yet; licensing is pending owner approval.
