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
| `BookingController` | 5 | Booking CRUD, ownership scoping, conflict-safe creation and updates |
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

---

## Detailed system design diagrams

### 1. JWT authentication & fail-fast startup flow

```mermaid
sequenceDiagram
  actor Client
  participant Startup as Program.cs / JwtConfiguration.Validate
  participant Auth as AuthController / AuthService
  participant PH as PasswordHasher (PBKDF2 600k)
  participant DB as SQL Server
  participant JWT as JwtService (HS256)
  Startup->>Startup: Validate SecretKey >=32 chars, issuer, audience, expiry
  alt invalid config
    Startup-->>Startup: Fail fast at startup (no secret logged)
  end
  Client->>Auth: POST /api/Auth/login (rate limit 5/min/IP)
  Auth->>DB: load tracked User by email
  Auth->>PH: Verify(password, storedHash)
  alt legacy SHA-256 or 100k PBKDF2
    PH-->>Auth: valid + NeedsUpgrade=true
    Auth->>DB: conditional UPDATE ... WHERE UserID=@id AND PasswordHash=@old
  end
  Auth->>JWT: GenerateJwtToken(NameIdentifier, Email, Name, Role, IsActive)
  JWT-->>Client: JWT + refresh token stub (not stored)
  Note over Client,DB: JwtBearer validates signature, issuer, audience, lifetime with ClockSkew=0
```

### 2. Booking creation flow

```mermaid
flowchart TD
  A["POST /api/Booking [Authorize]"] --> B["Ownership check: dto.UserId == NameIdentifier or Admin"]
  B --> C["BeginTransactionAsync"]
  C --> D["AcquireVehicleLockAsync(dto.VehicleId)"]
  D -->|"return value < 0 (timeout)"| E["HTTP 409 'Vehicle is currently being booked'"]
  D -->|"granted"| F["Overlap query: same VehicleId, Status != Cancelled,<br/>existing.From < new.To && existing.To > new.From"]
  F -->|"overlap exists"| G["HTTP 409 'Vehicle is already booked'"]
  F -->|"no overlap"| H["Add booking + SaveChangesAsync + CommitAsync"]
  H --> I["HTTP 200 Ok(booking)"]
  E --> J["await using disposes transaction -> rollback"]
  G --> J
```

### 3. Concurrent booking protection (create and update)

```mermaid
sequenceDiagram
  participant A as Request A (PUT /api/Booking/1)
  participant B as Request B (PUT /api/Booking/2)
  participant SQL as SQL Server
  A->>SQL: BEGIN TRAN and sp_getapplock on vehicle X Exclusive
  B->>SQL: BEGIN TRAN and sp_getapplock on vehicle X waits
  SQL-->>A: return 0 granted
  A->>SQL: overlap check excluding BookingId 1 finds none
  A->>SQL: UPDATE and COMMIT releasing lock
  SQL-->>B: return 0 granted
  B->>SQL: reload booking and overlap check excluding BookingId 2
  SQL-->>B: detects conflict with booking A
  B->>SQL: ROLLBACK (await using)
  B-->>B: HTTP 409
  A-->>A: HTTP 200
  Note over A,B: 12 EF/live-HTTP concurrency tests verify one 200 + one 409, 1 active overlap
```

### 4. SQL Server transaction & locking flow (booking update)

```mermaid
flowchart TD
  U["PUT /api/Booking/{id} [Authorize]"] --> T["BeginTransactionAsync"]
  T --> O["Load booking + ownership checks"]
  O --> K["Compute sorted distinct lock vehicle IDs<br/>[original VehicleId, dto.VehicleId]"]
  K --> L["For each vehicleId: sp_getapplock<br/>@LockMode=Exclusive, @LockOwner=Transaction,<br/>@LockTimeout=10000, read RETURN value"]
  L -->|"< 0"| C1["409 lock timeout -> rollback"]
  L -->|"granted"| R["Reload tracked row under lock + recheck ownership"]
  R --> V["Overlap check excluding BookingId != id"]
  V -->|"conflict"| C2["409 already booked -> rollback"]
  V -->|"clear"| S["Assign fields + SaveChangesAsync + CommitAsync"]
  S --> OK["200 Ok(booking)"]
  S -.->|"DbUpdateException / FK error"| C3["500 generic (no SQL leak) -> rollback"]
```

### 5. Database relationships

```mermaid
erDiagram
  USERS ||--o{ BOOKINGS : makes
  VEHICLES ||--o{ BOOKINGS : reserved_for
  BOOKINGS ||--o{ PAYMENTS : has
  VEHICLES |o--o| DRIVERS : assigned_to
  USERS {
    int UserID PK
    nvarchar Email UK
    nvarchar PasswordHash
    nvarchar Role
    bit IsActive
  }
  VEHICLES {
    int VehicleID PK
    nvarchar VehicleNumber UK
    nvarchar Type
    int Capacity
    bit IsAvailable
  }
  DRIVERS {
    int DriverID PK
    nvarchar Phone UK
    int AssignedVehicleID FK
    bit IsActive
  }
  BOOKINGS {
    int BookingID PK
    int UserID FK
    int VehicleID FK
    datetime FromDateTime
    datetime ToDateTime
    nvarchar Status
    datetime CreatedAt
  }
  PAYMENTS {
    int PaymentID PK
    int BookingID FK
    decimal Amount
    datetime PaymentDate
    nvarchar Status
  }
```

### 6. Authorization boundary (self-service vs admin)

```mermaid
flowchart LR
  Req["HTTP request [Authorize]"] --> Claim["JwtBearer populates NameIdentifier + Role claims"]
  Claim --> Route{"Route"}
  Route -->|"PUT /api/User/me"| DTO["SelfUpdateUserDto<br/>Name, Email, optional Password"]
  Route -->|"PUT/GET/POST/DELETE /api/User/{id}"| Admin["[Authorize(Roles='Admin')]"]
  Route -->|"Bookings / Payments"| Own["Ownership check: UserId == NameIdentifier or Admin"]
  Route -->|"Vehicle / Driver writes"| Admin
  DTO --> Save["Server-derived user id; Role/IsActive not bindable"]
```

## Verified results and further reading
See [ENGINEERING_HIGHLIGHTS.md](ENGINEERING_HIGHLIGHTS.md) for the 54/54 test breakdown, concurrency proof, and verification boundaries; [LOCAL_DEVELOPMENT.md](LOCAL_DEVELOPMENT.md) for setup and test execution; [BOOKING_CONCURRENCY.md](BOOKING_CONCURRENCY.md) and [AUTHENTICATION_AND_SECURITY.md](AUTHENTICATION_AND_SECURITY.md) for prior deep dives.
