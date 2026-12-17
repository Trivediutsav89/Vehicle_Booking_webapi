# Vehicle Booking System — Architecture

## System overview

A local-development vehicle fleet administration system with three parts:

1. **ASP.NET Core 8 Web API** (`Backend/`) — 38 REST endpoints across seven controllers.
2. **React 19 + TypeScript + Vite admin panel** (`vehicle-booking-frontend/`) — dashboard, CRUD pages, global search.
3. **SQL Server 2022 Express** database — five tables, provisioned by SQL scripts (no EF migrations).

Only the API is the system of record. The frontend is an admin UI; there is no customer-facing booking portal and no separate driver portal.

## Technology stack

| Layer | Technology |
|---|---|
| Backend | ASP.NET Core 8 (`net8.0`), C#, minimal hosting |
| Data access | EF Core 8.0.17 with SQL Server provider |
| Database | SQL Server 2022 Express, `vehicle_booking` |
| Authentication | JWT Bearer 8.0.17, HMAC-SHA256 |
| Password storage | PBKDF2-HMAC-SHA256, 600,000 iterations, versioned format |
| Validation | FluentValidation.AspNetCore 11.3.1 + DataAnnotations |
| API docs | Swashbuckle 6.6.2 (Development only) |
| Serialization | Newtonsoft JSON, `ReferenceLoopHandling.Ignore` |
| Frontend | React 19, TypeScript 5.8, Vite 7, axios 1.10, Tailwind 3.4 |
| Testing | NUnit 3.13.3, Microsoft.NET.Test.Sdk 17.5.0, real SQL Server integration tests |

## Frontend–backend architecture

`src/services/api.ts` creates one axios instance with base URL `http://localhost:5015/api`. Resource wrappers (`vehicleApi`, `bookingApi`, `userApi`, `driverApi`, `paymentApi`) expose typed CRUD methods. Pages call them in `useEffect` or submit handlers and store results in local state. Three contexts provide dark mode, a mock current user and debounced global search.

Backend CORS policy `AllowReactApp` permits origins `http://localhost:5173`–`5176` with any header and method.

## API responsibilities

| Controller | Endpoints | Responsibility |
|---|---:|---|
| `AuthController` | 5 | Registration, login, refresh stub, password change, current user |
| `UserController` | 5 | Admin user management, self-service profile |
| `VehicleController` | 7 | Vehicle CRUD, filtering, type dropdown |
| `DriverController` | 7 | Driver CRUD, filtering, active dropdown |
| `BookingController` | 5 | Booking CRUD, ownership scoping, conflict-safe creation |
| `PaymentController` | 5 | Payment CRUD, ownership via booking |
| `TestController` | 4 | Public/protected/admin/user authentication diagnostics |

All controllers use `[Route("api/[controller]")]` and `[ApiController]`.

## Entities and relationships

- `User` → many `Booking` (FK `Bookings.UserID`)
- `Vehicle` → many `Booking` (FK `Bookings.VehicleID`)
- `Booking` → many `Payment` (FK `Payments.BookingID`)
- `Vehicle` → zero-or-one `Driver` (unique FK `Drivers.AssignedVehicleID`)

Keys are `INT IDENTITY`. Unique indexes exist on `Users.Email`, `Vehicles.VehicleNumber`, `Drivers.Phone` and `Drivers.AssignedVehicleID`. EF configures `DeleteBehavior.ClientSetNull`; controllers add delete guards.

## Request lifecycle

1. Kestrel receives the request.
2. Swagger middleware in Development; HTTPS redirection.
3. CORS policy applied.
4. Rate limiter (auth endpoints only).
5. JWT authentication validates signature, issuer, audience, lifetime.
6. Authorization enforces `[Authorize]` and role attributes.
7. `[ApiController]` binds the DTO and auto-runs FluentValidation.
8. Controller reads claims, executes async EF LINQ.
9. EF generates parameterized SQL; SQL Server returns data.
10. Result is serialized with Newtonsoft, ignoring reference cycles.

## Authentication and authorization integration

Access is enforced server-side. `[Authorize]` is on five resource controllers; Admin role attributes guard user/vehicle/driver mutations. Ownership checks compare record `UserId` with the `NameIdentifier` claim, and non-admin list endpoints filter rows. See [AUTHENTICATION_AND_SECURITY.md](AUTHENTICATION_AND_SECURITY.md).

## Database interaction

`Program.cs` registers `VehicleBookingContext` with `UseSqlServer` and the connection string. Controllers and `AuthService` use `ToListAsync`, `FindAsync`, `FirstOrDefaultAsync`, `AnyAsync`, `AddAsync` and `SaveChangesAsync`. Read paths use `AsNoTracking()`, and user responses use projections. Booking creation uses an EF transaction and a SQL Server application lock. Schema is created by SQL scripts in `Backend/database/`; no migrations exist.

## Architecture diagram

```mermaid
flowchart TD
    Browser["React 19 admin panel<br/>Vite dev server :5173"] -->|"axios REST/JSON<br/>http://localhost:5015/api"| API["ASP.NET Core 8 Web API"]
    subgraph Server["Backend process"]
        Pipeline["Middleware: Swagger dev - HTTPS - CORS - RateLimit - AuthN - AuthZ"]
        Ctrls["7 controllers / 38 endpoints"]
        Services["Scoped services: IAuthService, IJwtService, IPasswordHasher"]
        Validators["FluentValidation validators"]
        EF["EF Core VehicleBookingContext<br/>AsNoTracking + projections"]
        Pipeline --> Ctrls
        Ctrls --> Services
        Ctrls --> Validators
        Ctrls --> EF
        Services --> EF
    end
    API --> Pipeline
    EF -->|"UseSqlServer"| DB[("SQL Server 2022<br/>vehicle_booking")]
    API -.->|"JWT Bearer"| Browser
```
