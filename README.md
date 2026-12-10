# Vehicle Booking Web API — Developer, AI & Interview Knowledge Base

> **Repository:** <https://github.com/Trivediutsav89/Vehicle_Booking_webapi>
>
> **Scope of this document:** This README describes the **actual implementation** found in the repository, not an idealized design. It was produced by reading the source files directly: `Backend/Program.cs`, all controllers, services, interfaces, models/entities, DTOs, validators, EF Core configuration, SQL scripts, both `package.json` files, the configuration files, both PowerShell scripts, and every frontend page/context/component.
>
> **Verification note:** Findings below are **source-level**. No application code was modified, no dependencies were installed, no build/test was executed, and no runtime request was issued. Where a statement cannot be confirmed from source alone, it is explicitly labelled **Not verified in source code**.
>
> **Audience:** developers joining the project, AI coding assistants that need an accurate project model, and candidates/interviewers preparing project-specific technical questions.

---

## Table of Contents

1. [Project Overview](#1-project-overview)
2. [Key Features](#2-key-features)
3. [Technology Stack](#3-technology-stack)
4. [System Architecture](#4-system-architecture)
5. [Repository Structure](#5-repository-structure)
6. [Backend Deep Dive](#6-backend-deep-dive)
7. [Frontend Deep Dive](#7-frontend-deep-dive)
8. [Database Design](#8-database-design)
9. [API Documentation](#9-api-documentation)
10. [Authentication and Authorization](#10-authentication-and-authorization)
11. [Important Business Workflows](#11-important-business-workflows)
12. [Installation and Local Setup](#12-installation-and-local-setup)
13. [Environment Variables and Configuration](#13-environment-variables-and-configuration)
14. [Testing](#14-testing)
15. [Error Handling and Validation](#15-error-handling-and-validation)
16. [Security Considerations](#16-security-considerations)
17. [Design Decisions and Technical Trade-offs](#17-design-decisions-and-technical-trade-offs)
18. [Known Limitations and Future Improvements](#18-known-limitations-and-future-improvements)
19. [Interview Preparation Guide](#19-interview-preparation-guide)
20. [Glossary](#20-glossary)
21. [Author and Repository](#21-author-and-repository)

---

## 1. Project Overview

### Project name

**Vehicle Booking Web API** (`Vehicle_Booking_webapi`) — a vehicle-booking management system composed of a single .NET 8 REST API and a React/TypeScript admin frontend.

### What the application does

The system stores and manages the core records of a vehicle-rental/booking operation:

- **Users** who can register and authenticate.
- **Vehicles** available for booking, with type, model, capacity, per-kilometre rate, availability flag, and an optional image URL.
- **Drivers** with phone numbers and an optional one-to-one assignment to a vehicle.
- **Bookings** that link a user to a vehicle over a date/time range with a status.
- **Payments** linked to bookings with an amount, date, and status.

The backend exposes CRUD REST endpoints for these five resources plus JWT authentication endpoints and four demonstration/test endpoints. The frontend is an **admin panel** that lists and manages these resources and computes dashboard aggregates from the API.

### Problem it solves

It replaces scattered/manual booking administration with a single backing database and a consistent HTTP API, giving:

- one authoritative record set for users, vehicles, drivers, bookings, and payments;
- a single authentication mechanism (JWT) across the API;
- role-based and ownership-based access control over sensitive records;
- a browser UI for fleet/booking administration.

### Target users

| User | How they interact in this codebase |
|---|---|
| Administrator / fleet manager | Admin panel at `http://localhost:5173` (CORS allowlist); can create/update/delete users, vehicles, drivers, and view all bookings/payments. |
| Regular customer / end user | Represented as a `User` record; can own bookings/payments. **No customer-facing booking UI is implemented** — the frontend is the admin panel. |
| Driver | Represented as a `Driver` record with an optional vehicle assignment; no separate driver portal exists. |
| API client / integration developer | Consumes `http://localhost:5015/api`, Swagger UI in Development. |

### Main features (verified)

- JWT registration, login, current-user lookup, and password change.
- Role-based authorization (`Admin`, `User`) plus inline ownership checks.
- Full CRUD for Users, Vehicles, Drivers, Bookings, and Payments.
- Vehicle filtering by `type`, `isAvailable`, and `minCapacity`; distinct vehicle-type dropdown.
- Driver filtering by `isActive` and `hasVehicle`; active-driver dropdown.
- Referential guards that block deleting records with dependent bookings/payments/driver assignments.
- FluentValidation input validation on all five DTOs.
- Dashboard aggregates and global client-side search in the frontend.

### Project objectives

1. Provide a clean REST surface over a normalized SQL Server schema.
2. Demonstrate JWT authentication and role/ownership authorization in ASP.NET Core.
3. Demonstrate EF Core ORM usage with an explicitly configured model.
4. Provide an admin UI that consumes the API through a typed axios service layer.
5. Supply runnable SQL scripts for database creation and sample data.

---

## 2. Key Features

Every feature below is tied to the source file where it is implemented.

| Feature | What is implemented | Source of truth |
|---|---|---|
| User registration | `POST /api/auth/register`; duplicate-email check; SHA-256 hash; returns JWT + refresh token + user DTO | `Backend/Controllers/AuthController.cs`, `Backend/Services/AuthService.cs` |
| User login | `POST /api/auth/login`; looks up active user by email, verifies password, returns `AuthResponse` | `AuthController.cs`, `AuthService.cs` |
| Password change | `POST /api/auth/change-password`; verifies current password, rewrites hash | `AuthController.cs`, `AuthService.cs` |
| Current user | `GET /api/auth/me`; reconstructs `UserDto` from JWT claims | `AuthController.cs` |
| JWT issuance | HMAC-SHA256 signed token with `NameIdentifier`, `Email`, `Name`, `Role`, `IsActive` claims; token expiry configurable via `JwtSettings:ExpirationMinutes` (default 60), while `AuthResponse.ExpiresAt` is hard-coded to 60 | `Backend/Services/JwtService.cs`, `Backend/Services/AuthService.cs`, `Program.cs` |
| Role-based authorization | `[Authorize]` and `[Authorize(Roles = "Admin")]` / `"User"` attributes | `Program.cs`, all controllers, `TestController.cs` |
| Ownership isolation | Inline claim checks so non-admins see only their own bookings/payments/profile | `UserController.cs`, `BookingController.cs`, `PaymentController.cs` |
| Vehicle management | CRUD, filter, distinct-type dropdown; delete guarded by bookings/driver assignment | `VehicleController.cs` |
| Booking management | CRUD; list filtered by owner unless admin; `Include` of User/Vehicle/Payments; concurrency-exception handling on update | `BookingController.cs` |
| Booking lifecycle values | `Status` validated as `Pending`, `Confirmed`, `Cancelled`, `Completed` (validator); DB check constraint currently allows only `Pending`, `Confirmed`, `Cancelled` | `Vaildators/BookingDtoValidator.cs`, `database/fresh_database.sql` |
| Driver management | CRUD, filter by active/assigned, active-driver dropdown; delete guarded by vehicle assignment | `DriverController.cs` |
| Payment management | CRUD; ownership derived from `Booking.UserId`; delete does not require a guard | `PaymentController.cs` |
| Payment status values | `Pending`, `Paid`, `Failed`, `Refunded` (validator); DB check constraint currently allows `Completed`, `Pending`, `Failed` | `Vaildators/PaymentDtoValidator.cs`, `fresh_database.sql` |
| User management | CRUD; admin-only list/create/delete; self-or-admin read/update; delete guarded by bookings | `UserController.cs` |
| Search/filtering | Server-side vehicle/driver filter endpoints; client-side global search across all five resources and per-page search/filter controls | `VehicleController.cs`, `DriverController.cs`, `frontend/src/context/SearchContext.tsx`, page files |
| Dashboard reporting | Computes total vehicles, available vehicles, total bookings, active users, completed-payment revenue, and five most recent bookings | `frontend/src/pages/Dashboard.tsx` |
| Dark mode | Class-based dark theme persisted in `localStorage` | `frontend/src/context/DarkModeContext.tsx`, `tailwind.config.js` |
| Swagger UI | Generated at `/swagger` in Development with a Bearer security definition | `Backend/Program.cs` |
| CORS | Named policy `AllowReactApp` for four localhost React ports | `Backend/Program.cs` |
| Database bootstrap scripts | Fresh create+seed, idempotent seed, reset, admin user insertion, image URL migration | `Backend/database/*.sql` |
| API smoke scripts | Two PowerShell scripts: five resource GETs and an eight-step auth flow | `test_api.ps1`, `Backend/test_auth.ps1` |

---

## 3. Technology Stack

| Area | Technology | Verified version / detail | Evidence |
|---|---|---|---|
| Backend framework | ASP.NET Core Web API (`Microsoft.NET.Sdk.Web`) | `net8.0` | `Backend/Vehicle_Booking.csproj` |
| Programming language (backend) | C# with nullable reference types and implicit usings enabled | `Nullable=enable`, `ImplicitUsings=enable` | `Backend/Vehicle_Booking.csproj` |
| ORM | Entity Framework Core (`UseSqlServer`) | `8.0.17` (SqlServer, Design, Tools) | `csproj`, `Program.cs`, `VehicleBookingContext.cs` |
| Database | Microsoft SQL Server (local default instance via Windows auth) | `Server=localhost;Database=VehicleBooking;Trusted_Connection=true;TrustServerCertificate=true` | `appsettings.json` |
| Authentication | JWT Bearer (`Microsoft.AspNetCore.Authentication.JwtBearer`) | `8.0.17` | `Program.cs`, `csproj` |
| Token library | `System.IdentityModel.Tokens.Jwt` | `7.4.0` | `csproj`, `JwtService.cs` |
| Validation | FluentValidation.AspNetCore + DataAnnotations | `11.3.1`; `[Required]`, `[EmailAddress]`, `[MaxLength]`, `[MinLength]` | `csproj`, `Vaildators/`, `Models/AuthModels.cs` |
| Serialization | `Microsoft.AspNetCore.Mvc.NewtonsoftJson` | `8.0.17`; `ReferenceLoopHandling.Ignore` | `Program.cs`, `csproj` |
| API documentation | Swashbuckle (Swagger / OpenAPI) | `6.6.2`; enabled only in Development | `Program.cs`, `csproj` |
| Frontend framework | React + React DOM | `^19.1.0` | `vehicle-booking-frontend/package.json` |
| Frontend language | TypeScript | `~5.8.3` (strict, `noUnusedLocals`, `noUnusedParameters`) | `package.json`, `tsconfig.app.json` |
| Build tool / dev server | Vite + `@vitejs/plugin-react` | Vite `^7.0.4`, plugin `^4.6.0` | `package.json`, `vite.config.ts` |
| Routing | `react-router-dom` (BrowserRouter) | `^7.6.3` (plus legacy `@types/react-router-dom ^5.3.3`) | `package.json`, `App.tsx` |
| HTTP client | axios | `^1.10.0` | `package.json`, `src/services/api.ts` |
| Styling | Tailwind CSS + PostCSS + autoprefixer | Tailwind `^3.4.3`, PostCSS `^8.4.35`, autoprefixer `^10.4.19` | `package.json`, `tailwind.config.js`, `postcss.config.js` |
| UI helpers | `lucide-react`, `@headlessui/react` | `^0.525.0`, `^2.2.4` | `package.json`, page files |
| Linting | ESLint 9 flat config + TypeScript ESLint + react-hooks/react-refresh plugins | ESLint `^9.30.1`, `typescript-eslint ^8.35.1` | `package.json`, `eslint.config.js` |
| Development tools | Visual Studio solution, `dotnet run`, `dotnet build` | `Vehicle_Booking.sln`, `Properties/launchSettings.json`, `run_backend.bat` | repository files |
| Testing tools | PowerShell `Invoke-WebRequest` / `Invoke-RestMethod` smoke scripts | No unit/integration test framework present | `test_api.ps1`, `Backend/test_auth.ps1` |
| Root package metadata | `package.json` / `package-lock.json` at repo root | Only `@headlessui/react ^2.2.4` declared; project name `Vehicle_Booking` | root `package.json`, `package-lock.json` |

> No test runner (`dotnet test`, Jest, Vitest), no CI configuration, and no container files were found in this repository — **Not verified in source code** for those capabilities because they are absent.

---

## 4. System Architecture

### 4.1 Overall application architecture

This is a conventional **two-tier client/server application**: a browser admin panel and one ASP.NET Core API backed by one SQL Server database. There is no API gateway, message bus, cache, or second service.

- The frontend is a **separate Vite app** served on a dev port (5173–5176 are allowlisted by CORS).
- The backend is a **single Web API process** listening on `http://localhost:5015` (or `https://localhost:7010` in the `https` launch profile).
- The backend talks to SQL Server through a single `VehicleBookingContext` (EF Core).
- The frontend talks to the backend through a single axios instance with a hard-coded base URL.

### 4.2 Architecture diagram

```mermaid
flowchart TD
    User["Administrator / browser user"] -->|"loads admin UI :5173"| FE["React 19 + TypeScript + Vite<br/>vehicle-booking-frontend"]
    FE -->|"REST/JSON via axios<br/>baseURL http://localhost:5015/api"| API["ASP.NET Core 8 Web API<br/>Backend, single process"]

    subgraph Backend["Backend internal structure"]
        Pipeline["Middleware pipeline in Program.cs<br/>Swagger dev only - HTTPS redirect - CORS - Authentication - Authorization"]
        Controllers["Controllers<br/>Auth, User, Vehicle, Driver, Booking, Payment, Test"]
        Services["DI services<br/>IAuthService to AuthService<br/>IJwtService to JwtService"]
        Validators["FluentValidation validators<br/>UserDto, VehicleDto, DriverDto, BookingDto, PaymentDto, User"]
        DbContext["EF Core VehicleBookingContext<br/>DbSet Users, Vehicles, Drivers, Bookings, Payments"]
        Pipeline --> Controllers
        Controllers --> Services
        Controllers --> Validators
        Controllers --> DbContext
        Services --> DbContext
    end

    API --> Pipeline
    DbContext -->|"UseSqlServer / ConnectionStrings:DefaultConnection"| DB[("SQL Server<br/>VehicleBooking / vehicle_booking")]
    API -.->|"JWT Bearer token returned to client"| FE
```

### 4.3 Frontend–backend communication

- **Transport:** JSON over HTTP, axios `GET/POST/PUT/DELETE`.
- **Base URL:** `http://localhost:5015/api` hard-coded in `src/services/api.ts` (not an environment variable).
- **Content type:** `Content-Type: application/json` set on the shared axios instance.
- **Interceptors:** request and response interceptors only `console.log` / `console.error`; they do **not** attach an `Authorization` header (see [Section 7](#7-frontend-deep-dive) and [Section 18](#18-known-limitations-and-future-improvements)).
- **CORS:** backend policy `AllowReactApp` allows origins `http://localhost:5173`, `5174`, `5175`, `5176`, any header, any method. It is applied before authentication/authorization in the pipeline.

### 4.4 Backend internal architecture and layer responsibilities

| Layer | Files | Responsibility |
|---|---|---|
| Hosting / composition root | `Backend/Program.cs` | Registers DbContext, JWT authentication, authorization, scoped services, validators, controllers, Newtonsoft JSON, Swagger, CORS; builds middleware pipeline; maps controllers. |
| Presentation / HTTP | `Backend/Controllers/*.cs` | Route attributes, model binding, status codes, ownership checks, EF queries. **Controllers call `VehicleBookingContext` directly** — there is no repository layer for CRUD. |
| Application / domain services | `Backend/Services/AuthService.cs`, `JwtService.cs` | Authentication business logic, password hashing/verification, JWT creation/validation helpers. |
| Contracts | Interfaces in the same service files: `IAuthService`, `IJwtService` | Abstractions enabling constructor injection and replacing implementations. |
| Data model | `Backend/Models/*.cs` | EF entities, navigation properties, DTOs, auth request/response models. |
| Validation | `Backend/Vaildators/*.cs` (directory name misspelled in repository) | FluentValidation rules applied automatically to action DTOs. |
| Persistence | `Backend/Models/VehicleBookingContext.cs` | `DbSet`s, keys, column names, unique indexes, relationships, defaults, delete behaviors. |
| Database provisioning | `Backend/database/*.sql` | Creates/resets database and seeds data; adds `ImageUrl` column. |

### 4.5 Database interaction

- `AddDbContext<VehicleBookingContext>` is registered with `UseSqlServer(ConnectionString)` in `Program.cs`.
- Controllers and `AuthService` inject `VehicleBookingContext` and use async EF APIs: `ToListAsync`, `FindAsync`, `FirstOrDefaultAsync`, `AnyAsync`, `AddAsync`, `SaveChangesAsync`.
- `Vehicle.GetAll` and `Driver.GetAll` use `ToListAsync` without `Include`; navigation properties are `[JsonIgnore]`.
- Booking and payment reads use `Include`/`ThenInclude` to load related User, Vehicle, and Payments.
- `OnConfiguring` has a fallback that reads `appsettings.json` from the application base directory when no options were supplied (useful for design-time tooling).
- **No EF Core migrations exist** in the repository (verified by search). Schema is managed by the SQL scripts.

### 4.6 Authentication flow (summary)

1. Client calls `POST /api/auth/register` or `/api/auth/login` (public).
2. `AuthService` finds an active user, verifies the SHA-256 hash, and `JwtService` signs a token with the configured secret.
3. `AuthResponse` carries `token`, `refreshToken`, `expiresAt`, and `user`.
4. Client sends `Authorization: Bearer <token>` on protected endpoints.
5. `UseAuthentication` validates signature, issuer, audience, and lifetime; `UseAuthorization` enforces `[Authorize]` / role attributes.
6. Controllers additionally read `ClaimTypes.NameIdentifier` and `ClaimTypes.Role` for row-level ownership checks.

### 4.7 Main business workflows

- [Registration and login](#11-important-business-workflows)
- [Vehicle listing and filtering](#113-workflow-vehicle-listing-and-filtering)
- [Vehicle creation and guarded deletion](#114-workflow-vehicle-creation-and-guarded-deletion)
- [Booking creation](#115-workflow-booking-creation)
- [Payment creation](#117-workflow-payment-creation)

---

## 5. Repository Structure

```text
Vehicle_Booking_webapi/
├── Backend/                              # ASP.NET Core 8 Web API
│   ├── Controllers/
│   │   ├── AuthController.cs             # register, login, refresh, change-password, me
│   │   ├── BookingController.cs          # booking CRUD + owner/admin scoping
│   │   ├── DriverController.cs           # driver CRUD + filters + active dropdown
│   │   ├── PaymentController.cs          # payment CRUD + ownership via booking
│   │   ├── TestController.cs             # public/protected/admin/user auth probes
│   │   ├── UserController.cs             # user CRUD + admin gates + self-service
│   │   └── VehicleController.cs          # vehicle CRUD + filters + type dropdown
│   ├── Models/
│   │   ├── AuthModels.cs                 # LoginRequest, RegisterRequest, AuthResponse,
│   │   │                                 # RefreshTokenRequest, ChangePasswordRequest
│   │   ├── Booking.cs                    # Booking entity + BookingDto/Create/Update DTOs
│   │   ├── Driver.cs                     # Driver entity + DriverDto
│   │   ├── Payment.cs                    # Payment entity + PaymentDto/Create/Update DTOs
│   │   ├── User.cs                       # User entity + UserDto
│   │   ├── Vehicle.cs                    # Vehicle entity + VehicleDto/Create/Update DTOs
│   │   └── VehicleBookingContext.cs      # EF Core DbContext and model configuration
│   ├── Services/
│   │   ├── AuthService.cs                # IAuthService + AuthService
│   │   └── JwtService.cs                 # IJwtService + JwtService
│   ├── Vaildators/                       # note: directory name is misspelled in source
│   │   ├── BookingDtoValidator.cs
│   │   ├── DriverDtoValidator.cs
│   │   ├── PaymentDtoValidator.cs
│   │   ├── UserDtoValidator.cs
│   │   ├── UserValidator.cs
│   │   └── VehicleDtoValidator.cs
│   ├── database/
│   │   ├── fresh_database.sql            # drop/create database + all tables + seed
│   │   ├── sample_data.sql               # idempotent seed inserts
│   │   ├── reset_database.sql            # delete rows, reseed identities, reinsert seed
│   │   ├── add_admin_user.sql            # adds admin@vehiclebooking.com + regular user
│   │   └── add_image_url.sql             # adds Vehicles.ImageUrl and sample URLs
│   ├── Properties/launchSettings.json    # ports 5015 / 7010 / IIS Express, Swagger launch
│   ├── appsettings.json                  # connection string + JWT settings + logging
│   ├── appsettings.Development.json      # dev overrides
│   ├── Program.cs                        # DI registrations and middleware pipeline
│   ├── README_AUTH.md                    # project-authored auth notes
│   ├── Vehicle_Booking.csproj            # net8.0 + NuGet package references
│   ├── Vehicle_Booking.sln               # Visual Studio solution
│   ├── run_backend.bat                   # build-then-run helper
│   └── test_auth.ps1                     # PowerShell auth smoke test
├── vehicle-booking-frontend/             # React 19 + TS + Vite admin panel
│   ├── public/vite.svg                   # static asset
│   ├── src/
│   │   ├── components/
│   │   │   ├── ApiDebug.tsx              # standalone API diagnostic component
│   │   │   └── layout/
│   │   │       ├── Layout.tsx            # sidebar + topbar + content shell
│   │   │       ├── Sidebar.tsx           # navigation links and branding
│   │   │       └── Topbar.tsx            # global search, dark mode, user menu
│   │   ├── context/
│   │   │   ├── DarkModeContext.tsx       # theme state + localStorage persistence
│   │   │   ├── SearchContext.tsx         # debounced cross-resource client search
│   │   │   └── UserContext.tsx           # mock current user via userApi.getById(1)
│   │   ├── pages/
│   │   │   ├── Bookings.tsx              # read-only booking list + filters
│   │   │   ├── Dashboard.tsx             # aggregate stat cards + recent bookings
│   │   │   ├── Drivers.tsx               # driver CRUD UI
│   │   │   ├── Payments.tsx              # read-only payment list + filters
│   │   │   ├── Profile.tsx               # edit current user name/email
│   │   │   ├── Users.tsx                 # user CRUD UI
│   │   │   └── Vehicles.tsx              # vehicle CRUD + bulk delete/update
│   │   ├── services/api.ts               # axios instance + typed resource wrappers
│   │   ├── types/index.ts                # shared TypeScript interfaces
│   │   ├── App.tsx                       # providers, router, routes
│   │   ├── main.tsx                      # React root entry point
│   │   ├── App.css / index.css           # global styles and Tailwind directives
│   │   └── vite-env.d.ts
│   ├── eslint.config.js / postcss.config.js / tailwind.config.js
│   ├── tsconfig.json / tsconfig.app.json / tsconfig.node.json / vite.config.ts
│   ├── package.json / package-lock.json
│   └── README.md                         # default Vite template README
├── test_api.ps1                          # root-level five-endpoint smoke test
├── package.json / package-lock.json      # root metadata: @headlessui/react only
└── README.md                             # this document
```

Generated directories (`bin/`, `obj/`, `node_modules/`, `.vs/`) and lockfile internals are intentionally omitted.

---

## 6. Backend Deep Dive

### 6.1 Framework and architecture

`Backend/Vehicle_Booking.csproj` targets **.NET 8** with nullable references and implicit usings. `Program.cs` uses the minimal hosting model (`WebApplication.CreateBuilder`). The architectural style is a **thin controller layer over EF Core** with two extracted services for authentication concerns. There is no repository pattern, no mediator, no unit-of-work abstraction beyond the EF `DbContext`, and no global exception handler.

### 6.2 Controllers and responsibilities

All controllers use `[Route("api/[controller]")]` and `[ApiController]`, so route names are lowercase controller names (`api/user`, `api/vehicle`, …) by ASP.NET Core convention.

| Controller | Class-level auth | Actions | Notes |
|---|---|---|---|
| `AuthController` | None (public controller) | `POST login`, `POST register`, `POST refresh`, `POST change-password`, `GET me` | `change-password` and `me` manually require a `NameIdentifier` claim; `refresh` is an explicit stub returning 400. |
| `UserController` | `[Authorize]` | `GET` (Admin), `GET {id}`, `POST` (Admin), `PUT {id}`, `DELETE` (Admin) | Self-or-admin checks on `{id}` routes; delete blocked when bookings exist. |
| `VehicleController` | `[Authorize]` | `GET`, `GET {id}`, `POST` (Admin), `PUT {id}` (Admin), `DELETE {id}` (Admin), `GET filter`, `GET dropdown/types` | Delete blocked when bookings or a driver assignment exist. Filter params: `type`, `isAvailable`, `minCapacity`. |
| `DriverController` | `[Authorize]` | `GET`, `GET {id}`, `POST` (Admin), `PUT {id}` (Admin), `DELETE {id}` (Admin), `GET filter`, `GET dropdown/active` | Delete blocked while `AssignedVehicleId` has a value. Filter params: `isActive`, `hasVehicle`. |
| `BookingController` | `[Authorize]` | `GET`, `GET {id}`, `POST`, `PUT {id}`, `DELETE {id}` | Non-admins are scoped by `UserId` claim; update catches `DbUpdateConcurrencyException`; delete blocked while payments exist. |
| `PaymentController` | `[Authorize]` | `GET`, `GET {id}`, `POST`, `PUT {id}`, `DELETE {id}` | Ownership derived from `Booking.UserId`; update catches `DbUpdateConcurrencyException`. |
| `TestController` | None (per-action attributes) | `GET public`, `GET protected` `[Authorize]`, `GET admin` `[Authorize(Roles="Admin")]`, `GET user` `[Authorize(Roles="User")]` | Diagnostic endpoints returning strings/claim summaries. |

### 6.3 Services, interfaces, and dependency injection

| Interface | Implementation | Registered as | Used by |
|---|---|---|---|
| `IJwtService` | `JwtService` | `AddScoped` | `AuthController`, `AuthService` |
| `IAuthService` | `AuthService` | `AddScoped` | `AuthController` |
| `VehicleBookingContext` | EF Core context | `AddDbContext` (scoped by default) | Five resource controllers, `AuthService` |
| `ILogger<T>` | ASP.NET Core logging | framework-provided | `AuthController`, `AuthService`, `JwtService` |

`AuthService` exposes `AuthenticateAsync`, `RegisterAsync`, `ChangePasswordAsync`, `ValidateUserAsync`, `HashPassword`, and `VerifyPassword`. `JwtService` exposes `GenerateJwtToken`, `GenerateRefreshToken`, `GetPrincipalFromExpiredToken`, and `ValidateToken`.

Notable: `GetPrincipalFromExpiredToken` and `ValidateToken` exist but are **not called anywhere in the repository** (verified by source search). Also `ValidateUserAsync` is not called by any controller.

### 6.4 Models, entities, and DTOs

| Entity | Key scalar properties (exact names) | Navigation properties |
|---|---|---|
| `User` | `UserId`, `Name`, `Email`, `PasswordHash`, `Role`, `IsActive` | `Bookings` (`ICollection<Booking>`, `[JsonIgnore]`) |
| `Vehicle` | `VehicleId`, `VehicleNumber`, `Type`, `Model`, `Capacity`, `RatePerKM`, `IsAvailable`, `ImageUrl` | `Bookings`, `Driver` (both `[JsonIgnore]`) |
| `Driver` | `DriverId`, `Name`, `Phone`, `AssignedVehicleId?`, `IsActive` | `AssignedVehicle` (`[JsonIgnore]`) |
| `Booking` | `BookingId`, `UserId`, `VehicleId`, `FromDateTime`, `ToDateTime`, `Status?`, `CreatedAt?` | `User`, `Vehicle`, `Payments` (all `[JsonIgnore]`) |
| `Payment` | `PaymentId`, `BookingId`, `Amount`, `PaymentDate`, `Status` | `Booking` (`[JsonIgnore]`) |

**DTOs** are declared in the same files as their entities:

- `UserDto` — `Name`, `Email`, `PasswordHash`, `Role`, `IsActive`.
- `VehicleDto`, `VehicleCreateDto`, `VehicleUpdateDto`; **`VehicleCreateDto` / `VehicleUpdateDto` are unused** — controllers accept `VehicleDto`.
- `DriverDto`; nested `DriverCreateDto` / `DriverUpdateDto` inside `DriverController` are unused.
- `BookingDto`, `BookingCreateDto`, `BookingUpdateDto`; only `BookingDto` is used.
- `PaymentDto`, `PaymentCreateDto`, `PaymentUpdateDto`; only `PaymentDto` is used.
- Auth DTOs: `LoginRequest`, `RegisterRequest`, `AuthResponse` (`Token`, `RefreshToken`, `ExpiresAt`, `User`), `RefreshTokenRequest`, `ChangePasswordRequest`.

Navigation properties are marked `[JsonIgnore]` (Newtonsoft) and cyclic serialization is further neutralized by `ReferenceLoopHandling.Ignore` in `Program.cs`.

### 6.5 Validation

`Program.cs` calls `AddFluentValidationAutoValidation()` and `AddValidatorsFromAssemblyContaining<Program>()`, so all `AbstractValidator<T>` classes in the assembly are discovered automatically. DataAnnotations also apply on `LoginRequest`, `RegisterRequest`, `RefreshTokenRequest`, `ChangePasswordRequest`, and `User`.

| Validator | Target | Key rules |
|---|---|---|
| `UserDtoValidator` | `UserDto` | Name required ≤100; valid email; password ≥6; role ∈ {Admin, User, Driver}; `IsActive` not null |
| `UserValidator` | `User` entity | Same core rules (namespace `Vehicle_Booking.Vaildators`) |
| `VehicleDtoValidator` | `VehicleDto` | VehicleNumber ≤50; Type ≤50; Model ≤100; Capacity 1–100; RatePerKM > 0; ImageUrl ≤255 when present |
| `DriverDtoValidator` | `DriverDto` | Name ≤100; phone regex `^[0-9]{10,15}$`; AssignedVehicleId > 0 when provided; IsActive not null |
| `BookingDtoValidator` | `BookingDto` | UserId > 0; VehicleId > 0; FromDateTime required and **in the future**; ToDateTime after FromDateTime; status ∈ {Pending, Confirmed, Cancelled, Completed} |
| `PaymentDtoValidator` | `PaymentDto` | BookingId > 0; Amount > 0; PaymentDate required and **not in the future**; status ∈ {Pending, Paid, Failed, Refunded} |

> The five DTO validators are declared in the **global namespace**, while `UserValidator` is in `Vehicle_Booking.Vaildators`. Assembly scanning still discovers both. The directory is named `Vaildators` (source spelling).

### 6.6 Middleware and request pipeline

Configured in `Program.cs` in this order:

1. Swagger + Swagger UI — **only when `ASPNETCORE_ENVIRONMENT=Development`**.
2. `UseHttpsRedirection()`.
3. `UseCors("AllowReactApp")` — deliberately before auth (per source comment).
4. `UseAuthentication()`.
5. `UseAuthorization()`.
6. `MapControllers()`.

JWT options: `RequireHttpsMetadata = false`, `SaveToken = true`, `ValidateIssuerSigningKey = true`, `ValidateIssuer = true` (`Issuer` from config), `ValidateAudience = true` (`Audience` from config), `ValidateLifetime = true`, `ClockSkew = TimeSpan.Zero`.

There is **no custom middleware** and **no `UseExceptionHandler`** in the repository.

### 6.7 Exception handling

- `AuthController` wraps every action in `try/catch`, logs the exception, and returns `500` with a generic `{ message }` payload.
- `AuthService` catches exceptions and returns `null`/`false`; `AuthController` translates `null` into `400` (register) or `401` (login) and `false` into `400` (change-password). The `500` responses come from `AuthController`'s own catch blocks.
- `BookingController.UpdateBooking` and `PaymentController.UpdatePayment` catch `DbUpdateConcurrencyException` and return 404 if the row disappeared, otherwise rethrow.
- Other controller actions have **no try/catch**; unexpected exceptions would be handled by the ASP.NET Core default pipeline (exact response shape — **Not verified in source code** at runtime).
- No custom `ProblemDetails` configuration, no error-code catalogue, no centralized logging correlation.

### 6.8 Configuration management

`Program.cs` reads connection string and JWT values from `IConfiguration` (JSON providers by default) and `JwtService` indexes configuration keys directly. `VehicleBookingContext.OnConfiguring` contains a design-time fallback reading `appsettings.json` from `AppDomain.CurrentDomain.BaseDirectory`. There are no `.env` files and no user-secrets references in this repository.

### 6.9 How a typical HTTP request travels through the backend

```mermaid
flowchart TD
    R["HTTP request e.g. PUT /api/booking/12"] --> K["Kestrel / ASP.NET Core 8"]
    K --> SW{"Development environment?"}
    SW -->|yes| SWUI["Swagger middleware available"]
    SW -->|no| HTTPS["UseHttpsRedirection"]
    SWUI --> HTTPS
    HTTPS --> CORS["UseCors AllowReactApp"]
    CORS --> AUTHN{"Authorization: Bearer token?"}
    AUTHN -->|missing or invalid| U401["401 Unauthorized from auth middleware"]
    AUTHN -->|valid| AUTHZ{"[Authorize] / role check passes?"}
    AUTHZ -->|no| F403["403 Forbidden"]
    AUTHZ -->|yes| BIND["Model binding + automatic FluentValidation"]
    BIND -->|invalid| B400["400 Bad Request with validation errors"]
    BIND -->|valid| ACT["Controller action reads claims,<br/>queries or saves via VehicleBookingContext"]
    ACT --> EF["EF Core generates SQL"]
    EF --> DB[("SQL Server")]
    DB --> RES["ActionResult: 200 / 201 / 204<br/>or 404 / 403 / 400"]
```

---

## 7. Frontend Deep Dive

### 7.1 Architecture

The frontend is a **single-page React application** bootstrapped in `src/main.tsx` with `StrictMode`. `src/App.tsx` nests three context providers (`DarkModeProvider` → `UserProvider` → `SearchProvider`), then `BrowserRouter`, then a shared `Layout` that renders `Sidebar`, `Topbar`, and the routed page.

### 7.2 Pages and routing

| Route | Component | Implemented UI behaviour |
|---|---|---|
| `/`, `/dashboard` | `Dashboard.tsx` | Four parallel list requests; five stat cards; system overview; static "Recent Activity" placeholders; five most recent bookings sorted by `CreatedAt`. |
| `/users` | `Users.tsx` | List with search + role filter, select-all, create/edit modal, delete with confirm, error banner with retry. |
| `/vehicles` | `Vehicles.tsx` | List with search + type filter, select-all, create/edit modal, delete with confirm, bulk delete, bulk availability update, stat cards. |
| `/drivers` | `Drivers.tsx` | List with search + status filter, select-all, create/edit modal, delete with confirm. |
| `/bookings` | `Bookings.tsx` | Read-only list with search + status filter, stat cards, payment sub-list. `New Booking`, `Edit`, `View Details` buttons have **no click handlers**. |
| `/payments` | `Payments.tsx` | Read-only list with search + status filter, stat cards. `New Payment`, `View Receipt`, `Edit` buttons have **no click handlers**. |
| `/profile` | `Profile.tsx` | Displays current context user; toggles edit mode; saves `name`/`email` via `userApi.update`. |

No route guards, no login page, no 404 route. `ApiDebug.tsx` exists but is **not imported by `App.tsx`** (not reachable through routing).

### 7.3 Components and shared layout

- `Layout.tsx` — responsive shell; mobile sidebar overlay; fixed topbar; content area.
- `Sidebar.tsx` — seven `NavLink`s matching the routes; hard-coded "Admin User / admin@example.com" footer.
- `Topbar.tsx` — global search input with dropdown results, click-outside handling, dark-mode toggle, notifications button, user menu with Profile/Settings/Logout items. Only Profile navigates; Settings and Logout have no handlers.

### 7.4 State management

| Context | State | Notes |
|---|---|---|
| `DarkModeContext` | `darkMode: boolean`, `toggleDarkMode` | Reads `localStorage.darkMode`, falls back to `prefers-color-scheme: dark`, toggles `dark` class on `<html>`, persists on change. |
| `UserContext` | `user: User | null`, `setUser` | **Mock:** on mount calls `userApi.getById(1)` and ignores errors. Source comment: "TODO: Replace with real auth logic." |
| `SearchContext` | `searchTerm`, `searchResults`, `isSearching`, `showSearchResults` | 300 ms debounce; fetches **all five** collections via `getAll()`, filters client-side by name/email/model/number/phone/id/status/amount, then navigates to the matching page on result click. |

Page-level state uses `useState`/`useEffect` only; no Redux, Zustand, or React Query.

### 7.5 API service layer

`src/services/api.ts` defines one axios instance:

```ts
const API_BASE_URL = 'http://localhost:5015/api';
const api = axios.create({ baseURL: API_BASE_URL, headers: { 'Content-Type': 'application/json' } });
```

Exported resource wrappers:

- `vehicleApi`: `getAll`, `getById`, `create`, `update`, `delete`, `filter`, `getTypes`.
- `bookingApi`: `getAll`, `getById`, `create`, `update`, `delete`.
- `userApi`: `getAll`, `getById`, `create`, `update`, `delete`.
- `driverApi`: `getAll`, `getById`, `create`, `update`, `delete`.
- `paymentApi`: `getAll`, `getById`, `create`, `update`, `delete`.

Request/response interceptors log method, URL, status, and error bodies but do not transform or authorize requests.

### 7.6 Authentication handling in the frontend

**Not implemented.** Verified by searching all frontend source: no login/register call, no token storage, no `Authorization` header, no 401 redirect. `UserContext` uses a mock user fetch. Consequently, calls to the `[Authorize]`-protected API would be rejected with 401 unless the API is accessed by some external client that supplies a token. This is a confirmed integration gap, not a hidden feature.

### 7.7 Form validation and error handling

- Validation is **HTML5/browser-level** (`required`, input `type="email"`, `type="number"`) plus manual `window.confirm` for deletes. No client-side schema library.
- `Users`, `Vehicles`, `Drivers` capture `err.response.data.message` into a form error banner.
- `Dashboard` and `Users` render an explicit connection-error panel with a reload button.
- `Bookings` and `Payments` do not attach `.catch()` to their list requests.
- `api.ts` interceptors log failures to the console.

### 7.8 Frontend–backend integration caveats (source-level drift)

| Observation | Frontend source | Backend / shared type |
|---|---|---|
| `Vehicles.tsx` renders and binds `make`, `year`, `licensePlate`, `color`, `dailyRate` (and uses `form.make`, `form.year`, etc.) | `src/pages/Vehicles.tsx` | `Vehicle` entity/interface has `VehicleNumber`, `Type`, `Model`, `Capacity`, `RatePerKM`, `IsAvailable`, `ImageUrl` only. |
| `Drivers.tsx` renders and binds `licenseNumber`, `status`, `experienceYears` | `src/pages/Drivers.tsx` | `Driver` entity/interface has `Name`, `Phone`, `AssignedVehicleId`, `IsActive` only. |
| Users form offers role `Manager` | `src/pages/Users.tsx` | `UserDtoValidator` allows Admin/User/Driver; SQL CHECK allows Admin/User. |
| `Profile.tsx` sends only `{ name, email }` to `PUT /api/user/{id}` | `src/pages/Profile.tsx` | Backend copies `PasswordHash`, `Role`, `IsActive` from the DTO as well; missing values may be written as null/default. |
| `ApiDebug.tsx` calls `/api/test/health` | `src/components/ApiDebug.tsx` | `TestController` has no `health` action; component is not routed. |

`tsconfig.app.json` sets `strict: true` with `noUnusedLocals`/`noUnusedParameters`; the field mismatches above would normally surface as TypeScript compile errors. **Not verified in source code:** whether `npm run build` currently succeeds (no build was executed).

---

## 8. Database Design

### 8.1 Technology and configuration

- **SQL Server**, accessed with EF Core 8.0.17 `UseSqlServer`.
- Connection string in `appsettings.json` / `appsettings.Development.json`:
  `Server=localhost;Database=VehicleBooking;Trusted_Connection=true;TrustServerCertificate=true;`
- The SQL provisioning scripts target a database named `vehicle_booking`. The EF connection string targets `VehicleBooking`. These names differ; the application will use whatever database the connection string points at. This is a **confirmed configuration inconsistency** (see [Section 18](#18-known-limitations-and-future-improvements)).
- No EF Core migrations and no `Database.Migrate()` / `EnsureCreated()` call were found (verified by search).

### 8.2 Tables, keys, and constraints

**Users**

| Column | Type | Constraints |
|---|---|---|
| `UserID` | `INT IDENTITY(1,1)` | Primary key (`PK__Users__1788CCACD090E882`) |
| `Name` | `NVARCHAR(100)` | NOT NULL |
| `Email` | `NVARCHAR(100)` | UNIQUE, NOT NULL; unique index `UQ__Users__A9D105348116AC6C` |
| `PasswordHash` | `NVARCHAR(255)` | NOT NULL; entity has `[MinLength(6)]` |
| `Role` | `NVARCHAR(20)` | NOT NULL; SQL CHECK `IN ('Admin','User')` |
| `IsActive` | `BIT` | DEFAULT 1 |

**Vehicles**

| Column | Type | Constraints |
|---|---|---|
| `VehicleID` | `INT IDENTITY(1,1)` | Primary key (`PK__Vehicles__476B54B2DFA5D291`) |
| `VehicleNumber` | `NVARCHAR(50)` | UNIQUE, NOT NULL; unique index `UQ__Vehicles__ABAD8859E4AEA20C` |
| `Type` | `NVARCHAR(50)` | NOT NULL |
| `Model` | `NVARCHAR(100)` | NOT NULL |
| `Capacity` | `INT` | NOT NULL; validator restricts 1–100 |
| `RatePerKM` | `DECIMAL(10,2)` | NOT NULL |
| `IsAvailable` | `BIT` | DEFAULT 1 |
| `ImageUrl` | `NVARCHAR(500)` | NULL — added by `add_image_url.sql`, not present in `fresh_database.sql`; EF validator caps at 255 |

**Drivers**

| Column | Type | Constraints |
|---|---|---|
| `DriverID` | `INT IDENTITY(1,1)` | Primary key (`PK__Drivers__F1B1CD241419D1B4`) |
| `Name` | `NVARCHAR(100)` | NOT NULL |
| `Phone` | `NVARCHAR(15)` | UNIQUE, NOT NULL; unique index `UQ__Drivers__5C7E359EDF261CBD` |
| `AssignedVehicleID` | `INT` | UNIQUE (index `UQ__Drivers__28F28224D69A6886`), NULL; FK → `Vehicles(VehicleID)` (`FK__Drivers__Assigne__7B5B524B`) |
| `IsActive` | `BIT` | DEFAULT 1 |

**Bookings**

| Column | Type | Constraints |
|---|---|---|
| `BookingID` | `INT IDENTITY(1,1)` | Primary key (`PK__Bookings__73951ACDCD549234`) |
| `UserID` | `INT` | NOT NULL; FK → `Users(UserID)` (`FK__Bookings__UserID__02084FDA`); EF delete behavior `ClientSetNull` |
| `VehicleID` | `INT` | NOT NULL; FK → `Vehicles(VehicleID)` (`FK__Bookings__Vehicl__02FC7413`); EF delete behavior `ClientSetNull` |
| `FromDateTime` | `DATETIME` | NOT NULL |
| `ToDateTime` | `DATETIME` | NOT NULL |
| `Status` | `NVARCHAR(20)` | SQL CHECK `IN ('Pending','Confirmed','Cancelled')`, DEFAULT `'Pending'`; EF max length 20 |
| `CreatedAt` | `DATETIME` | DEFAULT `GETDATE()` |

**Payments**

| Column | Type | Constraints |
|---|---|---|
| `PaymentID` | `INT IDENTITY(1,1)` | Primary key (`PK__Payments__9B556A5803D7AF64`) |
| `BookingID` | `INT` | NOT NULL; FK → `Bookings(BookingID)` (`FK__Payments__Bookin__08B54D69`); EF delete behavior `ClientSetNull` |
| `Amount` | `DECIMAL(10,2)` | NOT NULL |
| `PaymentDate` | `DATETIME` | DEFAULT `GETDATE()` |
| `Status` | `NVARCHAR(20)` | SQL CHECK `IN ('Completed','Pending','Failed')`, DEFAULT `'Pending'`; EF max length 20 |

### 8.3 Relationships

- `Users 1 ──< Bookings` — a user has many bookings; FK `Bookings.UserID`.
- `Vehicles 1 ──< Bookings` — a vehicle has many bookings; FK `Bookings.VehicleID`.
- `Bookings 1 ──< Payments` — a booking has many payments; FK `Payments.BookingID`.
- `Vehicles 1 ──0..1 Drivers` — a driver optionally assigns one vehicle; the unique FK `Drivers.AssignedVehicleID` enforces at most one driver per vehicle.

EF uses `DeleteBehavior.ClientSetNull` on the three FKs, meaning EF performs client-side nulling where possible rather than relying on SQL `ON DELETE CASCADE`. The controllers add explicit guards instead of cascading deletes.

### 8.4 ER diagram

```mermaid
erDiagram
    USERS ||--o{ BOOKINGS : places
    VEHICLES ||--o{ BOOKINGS : has_bookings
    BOOKINGS ||--o{ PAYMENTS : has
    VEHICLES ||--o| DRIVERS : has_driver

    USERS {
        int UserID PK
        nvarchar Name
        nvarchar Email UK
        nvarchar PasswordHash
        nvarchar Role
        bit IsActive
    }
    VEHICLES {
        int VehicleID PK
        nvarchar VehicleNumber UK
        nvarchar Type
        nvarchar Model
        int Capacity
        decimal RatePerKM
        bit IsAvailable
        nvarchar ImageUrl
    }
    DRIVERS {
        int DriverID PK
        nvarchar Name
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

### 8.5 EF Core configuration

`VehicleBookingContext.OnModelCreating` explicitly maps table keys/column names (`UserID`, `VehicleID`, …), unique indexes, max lengths, SQL default values (`getdate()`, `'Pending'`, `1`), decimal precision, and the four relationships with their constraint names. `OnConfiguring` supplies a fallback connection string from `appsettings.json` when no options were passed.

### 8.6 Migrations and seeding

**Migrations:** none (verified). Schema changes are delivered as SQL scripts.

**Seeding:** `fresh_database.sql`, `sample_data.sql`, and `reset_database.sql` insert 8 users, 10 vehicles, 8 drivers, 10 bookings, and 10 payments. `add_admin_user.sql` adds `admin@vehiclebooking.com` (Admin) and `user@vehiclebooking.com` (User) with demo passwords defined in that script (not reproduced here). `add_image_url.sql` adds `ImageUrl` values pointing at external Unsplash images.

Seeded booking dates are in **January 2024**, so they are in the past relative to the current date; `BookingDtoValidator` requires future `FromDateTime`, which affects edits to seeded bookings.

---

## 9. API Documentation

### 9.1 Endpoint reference (38 endpoints)

All routes are prefixed with `/api`. `Bearer` means a valid JWT is required; `Admin` means `[Authorize(Roles = "Admin")]`; `owner` means an inline claim-based ownership check.

| Method | Endpoint | Description | Authentication | Request Body | Response |
|---|---|---|---|---|---|
| POST | `/api/auth/register` | Register a new user and return tokens | Public | `RegisterRequest` `{name,email,password,role}` | `201` + `AuthResponse` |
| POST | `/api/auth/login` | Authenticate and return tokens | Public | `LoginRequest` `{email,password}` | `200` + `AuthResponse`; `401` if invalid |
| POST | `/api/auth/refresh` | Explicitly unimplemented stub | Public | `RefreshTokenRequest` `{refreshToken}` | `400` `{message: "Refresh token functionality not implemented yet"}` |
| POST | `/api/auth/change-password` | Change password for the token's user | Bearer + `NameIdentifier` claim | `ChangePasswordRequest` `{currentPassword,newPassword}` | `200` `{message}`; `400` wrong current password; `401` no claim |
| GET | `/api/auth/me` | Return `UserDto` reconstructed from JWT claims | Bearer + claims | — | `200` + `UserDto`; `401` if claims missing |
| GET | `/api/user` | List all users | Bearer, Admin | — | `200` + `User[]` |
| GET | `/api/user/{id}` | Get a user; self or admin | Bearer + owner/Admin | — | `200` + `User`; `403`; `404` |
| POST | `/api/user` | Create a user (pre-hashed password supplied) | Bearer, Admin | `UserDto` | `200` + `User` |
| PUT | `/api/user/{id}` | Update a user; self or admin | Bearer + owner/Admin | `UserDto` | `200` + `User`; `403`; `404` |
| DELETE | `/api/user/{id}` | Delete a user if no bookings | Bearer, Admin | — | `204`; `400` if bookings; `404` |
| GET | `/api/vehicle` | List all vehicles | Bearer | — | `200` + `Vehicle[]` |
| GET | `/api/vehicle/{id}` | Get a vehicle | Bearer | — | `200` + `Vehicle`; `404` |
| POST | `/api/vehicle` | Create a vehicle | Bearer, Admin | `VehicleDto` | `200` + `Vehicle` |
| PUT | `/api/vehicle/{id}` | Update a vehicle | Bearer, Admin | `VehicleDto` | `200` + `Vehicle`; `404` |
| DELETE | `/api/vehicle/{id}` | Delete a vehicle if no bookings/driver | Bearer, Admin | — | `204`; `400` if dependent; `404` |
| GET | `/api/vehicle/filter?type=&isAvailable=&minCapacity=` | Filter vehicles | Bearer | — (query) | `200` + `Vehicle[]` |
| GET | `/api/vehicle/dropdown/types` | Distinct vehicle types | Bearer | — | `200` + `string[]` |
| GET | `/api/driver` | List all drivers | Bearer | — | `200` + `Driver[]` |
| GET | `/api/driver/{id}` | Get a driver | Bearer | — | `200` + `Driver`; `404` |
| POST | `/api/driver` | Create a driver | Bearer, Admin | `DriverDto` | `200` + `Driver` |
| PUT | `/api/driver/{id}` | Update a driver | Bearer, Admin | `DriverDto` | `200` + `Driver`; `404` |
| DELETE | `/api/driver/{id}` | Delete a driver if unassigned | Bearer, Admin | — | `204`; `400` if assigned; `404` |
| GET | `/api/driver/filter?isActive=&hasVehicle=` | Filter drivers | Bearer | — (query) | `200` + `Driver[]` |
| GET | `/api/driver/dropdown/active` | List active drivers | Bearer | — | `200` + `Driver[]` |
| GET | `/api/booking` | List bookings (own only unless admin) | Bearer + owner/Admin | — | `200` + `Booking[]` (with User/Vehicle/Payments) |
| GET | `/api/booking/{id}` | Get a booking; self or admin | Bearer + owner/Admin | — | `200` + `Booking`; `403`; `404` |
| POST | `/api/booking` | Create a booking for self (or any user if admin) | Bearer + owner/Admin | `BookingDto` | `200` + `Booking`; `403` |
| PUT | `/api/booking/{id}` | Update own booking (or any if admin) | Bearer + owner/Admin | `BookingDto` | `200` + `Booking`; `403`; `404` |
| DELETE | `/api/booking/{id}` | Delete booking if no payments | Bearer + owner/Admin | — | `204`; `400` if payments; `404` |
| GET | `/api/payment` | List payments (own bookings only unless admin) | Bearer + owner/Admin | — | `200` + `Payment[]` (with Booking→Vehicle/User) |
| GET | `/api/payment/{id}` | Get a payment; self or admin | Bearer + owner/Admin | — | `200` + `Payment`; `403`; `404` |
| POST | `/api/payment` | Create a payment for an owned booking | Bearer + owner/Admin | `PaymentDto` | `200` + `Payment`; `400` invalid booking; `403` |
| PUT | `/api/payment/{id}` | Update a payment (both old and new booking must be owned) | Bearer + owner/Admin | `PaymentDto` | `200` + `Payment`; `400`; `403`; `404` |
| DELETE | `/api/payment/{id}` | Delete an owned payment | Bearer + owner/Admin | — | `204`; `403`; `404` |
| GET | `/api/test/public` | Auth diagnostic: always accessible | Public | — | `200` + plain string |
| GET | `/api/test/protected` | Auth diagnostic: echoes claims | Bearer | — | `200` + `{message,userId,userEmail,userRole}` |
| GET | `/api/test/admin` | Auth diagnostic: admin only | Bearer, Admin | — | `200` + plain string |
| GET | `/api/test/user` | Auth diagnostic: user role only | Bearer, User | — | `200` + plain string |

> Route precedence note: in `VehicleController` and `DriverController`, `[HttpGet("{id}")]` is declared before `[HttpGet("filter")]` and `[HttpGet("dropdown/...")]`. ASP.NET Core gives literal path segments higher precedence than parameter segments, so `/filter` and `/dropdown/...` still match their literal actions. The `{id}` parameter has **no** `:int` route constraint in source (its C# type is `int`).

### 9.2 Request and response examples

**Register**

```http
POST /api/auth/register
Content-Type: application/json

{
  "name": "Ada Lovelace",
  "email": "ada@example.com",
  "password": "<example-password>",
  "role": "User"
}
```

```json
{
  "token": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "refreshToken": "<base64 of 64 random bytes>",
  "expiresAt": "2026-12-10T12:00:00Z",
  "user": {
    "name": "Ada Lovelace",
    "email": "ada@example.com",
    "role": "User",
    "isActive": true
  }
}
```

**Create a booking**

```http
POST /api/booking
Authorization: Bearer <token>
Content-Type: application/json

{
  "userId": 2,
  "vehicleId": 1,
  "fromDateTime": "2026-12-15T09:00:00",
  "toDateTime": "2026-12-15T18:00:00",
  "status": "Pending"
}
```

```json
{
  "bookingId": 11,
  "userId": 2,
  "vehicleId": 1,
  "fromDateTime": "2026-12-15T09:00:00",
  "toDateTime": "2026-12-15T18:00:00",
  "status": "Pending",
  "createdAt": "2026-12-10T10:32:11"
}
```

**Filter vehicles**

```http
GET /api/vehicle/filter?type=SUV&isAvailable=true&minCapacity=5
Authorization: Bearer <token>
```

**Validation error (FluentValidation, automatic)**

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": {
    "FromDateTime": ["Start date/time must be in the future."],
    "Status": ["Status must be Pending, Confirmed, Cancelled, or Completed."]
  }
}
```

> The exact `ProblemDetails` envelope above is the standard ASP.NET Core 8 automatic-validation shape implied by `[ApiController]`; **Not verified in source code** as a captured runtime response. The message strings are verified in `Vaildators/*.cs`.

### 9.3 Status codes used

| Code | When |
|---|---|
| `200 OK` | Successful read/update/create in most controllers; login; password change. |
| `201 Created` | `POST /api/auth/register` via `CreatedAtAction(nameof(Login), response)`. |
| `204 No Content` | Successful deletes in User/Vehicle/Driver/Booking/Payment controllers. |
| `400 Bad Request` | Invalid `ModelState`; FluentValidation failure; duplicate email; invalid booking ID; delete guards (bookings/payments/driver assignment); refresh stub. |
| `401 Unauthorized` | Missing/invalid JWT on protected routes; missing claims in `me`/`change-password`; failed login. |
| `403 Forbidden` | Role mismatch (`[Authorize(Roles=...)]`) or inline ownership check failure via `Forbid()`. |
| `404 Not Found` | Entity not found by id; concurrency case where the row disappeared. |
| `500 Internal Server Error` | Exceptions caught in `AuthController`/`AuthService`. |

### 9.4 Authentication and authorization requirements

- Public: `/api/auth/login`, `/api/auth/register`, `/api/auth/refresh`, `/api/test/public`.
- Any authenticated user: all Vehicle and Driver endpoints (reads and dropdowns/filters), own User/Booking/Payment records, `/api/auth/me`, `/api/auth/change-password`, `/api/test/protected`, `/api/test/user`.
- Admin only: user list/create/delete, vehicle create/update/delete, driver create/update/delete, `/api/test/admin`; plus the ability to read/update/delete any user/booking/payment.

---

## 10. Authentication and Authorization

### 10.1 Registration (step by step)

1. `AuthController.Register` checks `ModelState` (DataAnnotations on `RegisterRequest`).
2. `AuthService.RegisterAsync` queries `Users` for an existing identical email; returns `null` if found → controller returns `400 "Email already exists"`.
3. A `User` is built with `Name`, `Email`, `PasswordHash = HashPassword(request.Password)`, `Role = request.Role`, `IsActive = true`.
4. `SaveChangesAsync` inserts the row.
5. `JwtService.GenerateJwtToken` and `GenerateRefreshToken` produce the tokens.
6. Controller returns `CreatedAtAction` with `AuthResponse`.

**Password hashing:** `SHA256.Create().ComputeHash(UTF8(password))` → `Convert.ToBase64String`. This is **unsalted, single-pass SHA-256**, not a password-hardening algorithm.

### 10.2 Login (step by step)

1. `AuthController.Login` validates `LoginRequest`.
2. `AuthService.AuthenticateAsync` calls `FirstOrDefaultAsync(u => u.Email == request.Email && u.IsActive)`.
3. `VerifyPassword` hashes the supplied password and compares strings.
4. On failure (user missing, inactive, or hash mismatch), service returns `null` → controller returns `401` with `{ message: "Invalid email or password" }`.
5. On success, the same token pair is returned.

### 10.3 Token generation and contents

`JwtService.GenerateJwtToken` builds these claims:

| Claim type | Value |
|---|---|
| `ClaimTypes.NameIdentifier` | `user.UserId.ToString()` |
| `ClaimTypes.Email` | `user.Email` |
| `ClaimTypes.Name` | `user.Name` |
| `ClaimTypes.Role` | `user.Role` |
| `IsActive` (custom) | `user.IsActive.ToString()` |

Signing: `SymmetricSecurityKey(ASCII(secret))` with `HmacSha256Signature`. Issuer/audience come from `JwtSettings`; the token's expiry is `DateTime.UtcNow.AddMinutes(ExpirationMinutes)` (default 60). `JwtService.GenerateRefreshToken` creates 64 cryptographically random bytes encoded as Base64 — it is returned to the client but **not persisted**.

**Inconsistency:** `AuthService` sets `AuthResponse.ExpiresAt = DateTime.UtcNow.AddMinutes(60)` with a hard-coded value in both `AuthenticateAsync` and `RegisterAsync`; it does not read `JwtSettings:ExpirationMinutes`. If that setting is changed, the reported `expiresAt` will disagree with the JWT's actual `exp` claim.

### 10.4 Authentication middleware and validation

`Program.cs` configures JWT bearer as both default authenticate and challenge scheme. Validation parameters require signature, issuer, audience, and lifetime, with `ClockSkew = TimeSpan.Zero`. `RequireHttpsMetadata = false` and `SaveToken = true` are explicitly set.

`JwtService.ValidateToken` and `GetPrincipalFromExpiredToken` exist as helpers but are never invoked by controllers or middleware.

### 10.5 Role-based and ownership authorization

- Class-level `[Authorize]` on five resource controllers; action-level `[Authorize(Roles = "Admin")]` on mutating user/vehicle/driver actions.
- Ownership logic is **inline, not policy-based**. Example from `BookingController`:
  ```csharp
  var currentUserId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "0");
  var currentUserRole = User.FindFirst(ClaimTypes.Role)?.Value;
  if (booking.UserId != currentUserId && currentUserRole != "Admin") return Forbid();
  ```
- `PaymentController` derives ownership through `Booking.UserId`.
- `GET /api/booking` and `GET /api/payment` add `Where(...)` filters for non-admins instead of returning 403.

### 10.6 Protected endpoints

See the [endpoint table](#91-endpoint-reference-38-endpoints). The diagnostic `TestController` endpoints are the simplest way to verify the pipeline (`public` → 200 without token, `protected` → 401 without token, `admin`/`user` → role-specific 200/403).

### 10.7 Logout

**Not implemented.** There is no logout action, no token revocation list, and no refresh-token store. `GenerateRefreshToken` produces an opaque string that nothing validates; `/api/auth/refresh` always returns 400.

### 10.8 Authentication sequence diagram

```mermaid
sequenceDiagram
    participant C as Client
    participant AC as AuthController
    participant AS as AuthService
    participant JS as JwtService
    participant DB as SQL Server via EF Core

    C->>AC: POST /api/auth/register {name, email, password, role}
    AC->>AS: RegisterAsync(request)
    AS->>DB: SELECT Users WHERE Email = request.Email
    alt email already exists
        DB-->>AS: existing row
        AS-->>AC: null
        AC-->>C: 400 "Email already exists"
    else new email
        DB-->>AS: null
        AS->>AS: HashPassword = Base64(SHA256(password))
        AS->>DB: INSERT User(IsActive = 1)
        AS->>JS: GenerateJwtToken(user) + GenerateRefreshToken()
        JS-->>AS: JWT + refresh token
        AS-->>AC: AuthResponse
        AC-->>C: 201 Created + AuthResponse
    end

    C->>AC: POST /api/auth/login {email, password}
    AC->>AS: AuthenticateAsync(request)
    AS->>DB: SELECT active User WHERE Email = email
    DB-->>AS: user or null
    AS->>AS: VerifyPassword(candidate, stored hash)
    alt verified
        AS->>JS: GenerateJwtToken(user)
        JS-->>AS: JWT
        AS-->>AC: AuthResponse
        AC-->>C: 200 OK + AuthResponse
    else not verified
        AS-->>AC: null
        AC-->>C: 401 Unauthorized
    end

    C->>AC: Protected request + Authorization: Bearer token
    AC->>AC: UseAuthentication validates signature, issuer, audience, lifetime
    AC->>AC: UseAuthorization enforces [Authorize] and roles
    AC-->>C: 200 OK or 401 / 403
```

---

## 11. Important Business Workflows

### 11.1 Workflow: user registration and login

Covered step by step in [Section 10.1](#101-registration-step-by-step) and [Section 10.2](#102-login-step-by-step), with a sequence diagram in [Section 10.8](#108-authentication-sequence-diagram). After login, the client is expected to send the JWT on each protected call; the frontend currently does not (confirmed gap).

### 11.2 Workflow: password change

1. Client sends `POST /api/auth/change-password` with `currentPassword` and `newPassword` and a Bearer token.
2. Controller reads `ClaimTypes.NameIdentifier`; missing/invalid → `401`.
3. `AuthService.ChangePasswordAsync` loads the user, verifies the current password with `VerifyPassword`, hashes the new one, and saves.
4. `false` result → `400 "Current password is incorrect"`; success → `200 "Password changed successfully"`.

### 11.3 Workflow: vehicle listing and filtering

1. Client calls `GET /api/vehicle` with a Bearer token.
2. `[Authorize]` passes; controller calls `context.Vehicles.ToListAsync()` and returns all vehicles (no pagination).
3. For filtered listing, `GET /api/vehicle/filter` builds an `IQueryable`, conditionally applies `Type == type`, `IsAvailable == isAvailable`, and `Capacity >= minCapacity`, then executes `ToListAsync()`.
4. `GET /api/vehicle/dropdown/types` selects distinct `Type` values.
5. The frontend additionally performs its own client-side filtering on the already-fetched list (`Vehicles.tsx`).

### 11.4 Workflow: vehicle creation and guarded deletion

```mermaid
sequenceDiagram
    participant Admin as Admin client
    participant VC as VehicleController
    participant EF as VehicleBookingContext
    participant DB as SQL Server

    Admin->>VC: POST /api/vehicle + Bearer(Admin) + VehicleDto
    VC->>VC: [Authorize(Roles="Admin")] passes
    VC->>VC: FluentValidation validates VehicleDto
    VC->>EF: Vehicles.Add(new Vehicle) then SaveChangesAsync
    EF->>DB: INSERT Vehicles
    DB-->>VC: generated VehicleID
    VC-->>Admin: 200 OK + Vehicle

    Admin->>VC: DELETE /api/vehicle/{id} + Bearer(Admin)
    VC->>EF: FindAsync(id)
    alt vehicle not found
        VC-->>Admin: 404
    else bookings reference it
        VC->>EF: Bookings.AnyAsync(VehicleId == id)
        EF-->>VC: true
        VC-->>Admin: 400 "Cannot delete vehicle with existing bookings..."
    else a driver is assigned
        VC->>EF: Drivers.AnyAsync(AssignedVehicleId == id)
        EF-->>VC: true
        VC-->>Admin: 400 "Cannot delete vehicle assigned to a driver..."
    else no dependents
        VC->>EF: Vehicles.Remove then SaveChangesAsync
        EF->>DB: DELETE
        VC-->>Admin: 204 No Content
    end
```

### 11.5 Workflow: booking creation

1. Client sends `POST /api/booking` with `BookingDto` and a Bearer token.
2. Middleware validates the token; `[Authorize]` on `BookingController` passes.
3. Controller reads `NameIdentifier` and `Role` claims.
4. If `dto.UserId != currentUserId` and role is not `Admin`, it returns `403 Forbid()`.
5. FluentValidation requires `UserId > 0`, `VehicleId > 0`, a future `FromDateTime`, `ToDateTime > FromDateTime`, and an allowed status.
6. A `Booking` is inserted via `context.Bookings.AddAsync` + `SaveChangesAsync`; the response is `200 OK` with the saved entity including its generated `BookingId`.
7. **Not implemented:** checking vehicle availability, checking for overlapping bookings, computing the fare from `RatePerKM`, or changing `Vehicle.IsAvailable`.

```mermaid
sequenceDiagram
    participant C as Client (Bearer JWT)
    participant MW as Auth pipeline
    participant BC as BookingController
    participant V as BookingDtoValidator
    participant EF as EF Core / SQL Server

    C->>MW: POST /api/booking + BookingDto
    MW->>MW: Validate JWT signature, issuer, audience, lifetime
    MW->>BC: Principal with NameIdentifier and Role claims
    BC->>BC: Compare dto.UserId with claim; require Admin otherwise
    alt not owner and not admin
        BC-->>C: 403 Forbidden
    else owner or admin
        BC->>V: Automatic validation
        alt invalid dates/status/ids
            V-->>BC: validation failures
            BC-->>C: 400 Bad Request
        else valid
            BC->>EF: INSERT Booking(Status from dto, CreatedAt default)
            EF-->>BC: Booking with BookingID
            BC-->>C: 200 OK + Booking
        end
    end
    Note over BC,EF: No overlap check, availability check, or fare calculation in source
```

### 11.6 Workflow: booking status change and deletion

- **Status change:** there is no dedicated status endpoint. A status change is performed by `PUT /api/booking/{id}` with a complete `BookingDto`; the controller reassigns `UserId`, `VehicleId`, both dates, and `Status`, then saves. Ownership is checked both on the existing row and on `dto.UserId`.
- **Deletion:** `DELETE /api/booking/{id}` checks ownership, then `Payments.AnyAsync(p => p.BookingId == id)`; if payments exist it returns `400 "Cannot delete booking with existing payments..."`, otherwise removes the booking and returns `204`.

### 11.7 Workflow: payment creation

1. `POST /api/payment` with `PaymentDto` and Bearer token.
2. Controller loads `Bookings.FindAsync(dto.BookingId)`; missing → `400 "Invalid booking ID"`.
3. If `booking.UserId != currentUserId` and role is not Admin → `403`.
4. Validator requires `BookingId > 0`, `Amount > 0`, `PaymentDate` not in the future, and status in `{Pending, Paid, Failed, Refunded}`.
5. Insert payment, return `200 OK`.
6. The amount is **supplied by the caller** — no fare calculation from the vehicle's `RatePerKM` or booking duration exists.

### 11.8 Workflow: deletion guards summary

| Delete target | Guard in controller |
|---|---|
| User | Blocked if any `Booking.UserId == id` |
| Vehicle | Blocked if any `Booking.VehicleId == id` **or** any `Driver.AssignedVehicleId == id` |
| Driver | Blocked if `Driver.AssignedVehicleId` has a value |
| Booking | Blocked if any `Payment.BookingId == id` |
| Payment | No guard; ownership check only |

---

## 12. Installation and Local Setup

### 12.1 Prerequisites

| Requirement | Why |
|---|---|
| .NET 8 SDK | Backend target framework `net8.0`; needed for `dotnet build` / `dotnet run`. |
| SQL Server (local instance) | Default connection string uses `Server=localhost` with `Trusted_Connection=true`. |
| SQL Server client tool | To run the `.sql` scripts (SQL Server Management Studio, `sqlcmd`, or VS SQL tools). |
| Node.js + npm | Frontend uses Vite 7 / React 19; install dependencies with `npm install`. |
| Windows / PowerShell | The provided smoke tests are `.ps1` scripts; `run_backend.bat` is Windows-specific. |

> Exact Node.js version — **Not verified in source code**; no `engines` field or `.nvmrc` exists. Vite 7 normally requires a recent Node LTS.

### 12.2 Clone the repository

```bash
git clone https://github.com/Trivediutsav89/Vehicle_Booking_webapi.git
cd Vehicle_Booking_webapi
```

### 12.3 Backend setup

```powershell
cd Backend
dotnet restore
dotnet build
```

Configuration is already present in `appsettings.json` and `appsettings.Development.json`. Before using non-local SQL or any deployment, replace the placeholder connection string and JWT secret (see [Section 13](#13-environment-variables-and-configuration)).

### 12.4 Database configuration and provisioning

1. Ensure SQL Server is running and Windows authentication can create a database.
2. Run `Backend/database/fresh_database.sql`. It drops any existing `vehicle_booking` database, recreates it, creates the five tables, and inserts sample data.
   - Alternative: create the database yourself, then run `sample_data.sql` (idempotent inserts).
   - `reset_database.sql` deletes all rows, reseeds identities, and reinserts sample data.
3. Run `add_image_url.sql` if you want `Vehicles.ImageUrl` and the sample external image URLs. **Required** for the EF model's `ImageUrl` property to match the physical schema.
4. Run `add_admin_user.sql` to add the documented test accounts.
5. Align the connection string database name with the database you created. The application reads `Database=VehicleBooking` while the scripts create `vehicle_booking`; change one to match the other.

> The scripts are destructive: `fresh_database.sql` drops the database; `reset_database.sql` deletes all rows. Do not run them against data you need to keep.

### 12.5 Run the backend

```powershell
cd Backend
dotnet run
```

- `http` launch profile: `applicationUrl = http://localhost:5015`, sets `ASPNETCORE_ENVIRONMENT=Development`, opens `/swagger`.
- `https` launch profile: `https://localhost:7010;http://localhost:5015`.
- Helper script: `run_backend.bat` pauses, runs `dotnet build`, then `dotnet run`.

Swagger UI: <http://localhost:5015/swagger> (Development only). Use the **Authorize** button and `Bearer <token>`.

### 12.6 Frontend setup

```powershell
cd vehicle-booking-frontend
npm install
npm run dev
```

Vite will print the dev URL (typically `http://localhost:5173`), which is one of the CORS-allowlisted origins.

Other scripts:

```powershell
npm run build     # tsc -b && vite build
npm run lint      # eslint .
npm run preview   # vite preview
```

> **Known setup caveat:** because the frontend sends no `Authorization` header, the admin UI will receive 401 from the protected API while the backend `[Authorize]` attributes are active. The UI's API calls are therefore not end-to-end functional as committed — see [Section 18](#18-known-limitations-and-future-improvements). The PowerShell scripts and Swagger UI are the working ways to exercise the API.

### 12.7 Port reference

| Component | Port | Source |
|---|---|---|
| Backend HTTP (dev) | 5015 | `Properties/launchSettings.json` |
| Backend HTTPS (dev) | 7010 | `Properties/launchSettings.json` |
| IIS Express | 45950 / SSL 44368 | `Properties/launchSettings.json` |
| Frontend dev server | 5173 (5174–5176 also CORS-allowed) | `Program.cs` CORS policy |
| SQL Server | 1433 (default, not explicitly set) | `appsettings.json` |

---

## 13. Environment Variables and Configuration

No `.env` file exists in this repository, and no OS environment variable is read directly by application code. Configuration comes from `appsettings.json`, `appsettings.Development.json`, and `launchSettings.json`. ASP.NET Core's standard configuration providers can override JSON keys with environment variables (for example `ConnectionStrings__DefaultConnection`), but **no such override is defined in the repository** — that is a framework capability, not project configuration.

| Variable / configuration key | Purpose | Required | Example (placeholder, no real secret) |
|---|---|---|---|
| `ConnectionStrings:DefaultConnection` (env form: `ConnectionStrings__DefaultConnection`) | SQL Server connection string used by EF Core | Yes | `Server=localhost;Database=VehicleBooking;Trusted_Connection=true;TrustServerCertificate=true` |
| `JwtSettings:SecretKey` (env form: `JwtSettings__SecretKey`) | HMAC-SHA256 signing key for JWTs | Yes | `<replace-with-a-random-32+-character-secret>` |
| `JwtSettings:Issuer` | Expected/issued token issuer | Yes | `VehicleBookingAPI` |
| `JwtSettings:Audience` | Expected/issued token audience | Yes | `VehicleBookingClient` |
| `JwtSettings:ExpirationMinutes` | Token lifetime in minutes; `JwtService` defaults to `60` if absent | No | `60` |
| `Logging:LogLevel:Default` | Minimum logging level | No | `Information` |
| `Logging:LogLevel:Microsoft.AspNetCore` | Framework log level | No | `Warning` |
| `AllowedHosts` | Host filtering setting | No | `*` |
| `ASPNETCORE_ENVIRONMENT` (launch profile) | Selects `Development` behaviour: Swagger enabled, dev settings loaded | Yes for dev Swagger | `Development` |
| Frontend `API_BASE_URL` | Hard-coded in `src/services/api.ts`, **not** an environment variable | Yes | `http://localhost:5015/api` |

> The checked-in `SecretKey` value `your-super-secret-key-with-at-least-32-characters` is a **placeholder**, not a secret. Replace it in any real deployment. No production credential appears in this document.

---

## 14. Testing

### 14.1 Available testing frameworks

**None configured.** Verified absence of:

- backend test projects (`*.Tests.csproj`), xUnit/NUnit/MSTest packages, `dotnet test` scripts;
- frontend test script in `package.json` (only `dev`, `build`, `lint`, `preview`) and no Jest/Vitest dependency;
- CI workflow files.

### 14.2 Existing automated tests

There are **no automated unit or integration tests**. The two PowerShell files are **manual smoke scripts** that print pass/fail messages but contain no assertions and do not fail the process on HTTP errors (except the explicit `exit 1` in `test_auth.ps1` when login is impossible).

### 14.3 `test_api.ps1` (root)

Runs five `Invoke-WebRequest` GETs against `http://localhost:5015/api/`:

| Checked endpoint | Expected when backend runs without a token |
|---|---|
| `/api/user` | 401 — the script never reads `StatusCode`; its label only reflects whether `Invoke-WebRequest` threw |
| `/api/vehicle` | 401 — same limitation |
| `/api/driver` | 401 — same limitation |
| `/api/booking` | 401 — same limitation |
| `/api/payment` | 401 — same limitation |

Usage:

```powershell
# with backend running on port 5015
.\test_api.ps1
```

Important: because these controllers are `[Authorize]`, unauthenticated calls are rejected with 401. The script only distinguishes "an exception was thrown" from "no exception"; there is no `StatusCode` check and no `-SkipHttpErrorCheck`. Its Success/Failed labels therefore **do not assert that a 200 was returned** — they only indicate whether the request completed without throwing. Treat this as a shallow reachability check, not a status-code test.

### 14.4 `Backend/test_auth.ps1`

Eight sequential checks:

1. `GET /api/test/public` without token — expect success.
2. `GET /api/test/protected` without token — expect rejection.
3. `POST /api/auth/register` with `testuser@example.com`, the demo password from the script, and role `User`, falling back to `POST /api/auth/login` if registration fails.
4. `GET /api/test/protected` with the token — expect success and echo of claims.
5. `GET /api/auth/me` with the token.
6. `GET /api/test/user` with the token.
7. `GET /api/test/admin` with a regular-user token — expect rejection.
8. `GET /api/user/1` with the token.

Usage:

```powershell
cd Backend
.\test_auth.ps1
```

### 14.5 Swagger as a manual test tool

With the backend running in Development, <http://localhost:5015/swagger> lists every endpoint. The Bearer security scheme is configured in `Program.cs`, so an access token obtained from `/api/auth/login` can be pasted into **Authorize** to exercise protected routes directly.

### 14.6 Important test scenarios (manual)

| Scenario | How to exercise | Expected outcome |
|---|---|---|
| Register duplicate email | Call `/api/auth/register` twice with same email | Second call → 400 "Email already exists" |
| Invalid login | Wrong password / inactive user | 401 |
| Missing token on protected route | `GET /api/vehicle` with no header | 401 |
| Non-admin mutating vehicle | Use a `User` token on `POST /api/vehicle` | 403 |
| Cross-user booking read | Use user A's token on user B's booking id | 403 |
| Delete vehicle with bookings | Delete vehicle id referenced by a booking | 400 with guidance message |
| Delete booking with payments | Delete a booked/paid booking | 400 with guidance message |
| Past booking date | POST a booking with `FromDateTime` in the past | 400 from `BookingDtoValidator` |
| Invalid vehicle capacity | POST vehicle with `capacity > 100` | 400 from `VehicleDtoValidator` |
| Refresh token | `POST /api/auth/refresh` with any token | 400 "not implemented yet" |

### 14.7 Recommended future tests (not implemented)

- xUnit unit tests for `AuthService.HashPassword`/`VerifyPassword`, `JwtService.GenerateJwtToken`, and each validator.
- EF Core in-memory or SQL integration tests for relationship/guard behaviour.
- WebApplicationFactory integration tests asserting exact status codes for auth/roles/ownership.
- Frontend component tests (Vitest/React Testing Library) and an end-to-end flow with a valid JWT.
- A real assertion-based API test suite replacing the two smoke scripts.

---

## 15. Error Handling and Validation

### 15.1 Input validation

- **DataAnnotations** on auth request models: `[Required]`, `[EmailAddress]`, `[MaxLength(100)]`, `[MinLength(6)]`; and on `User` entity properties.
- **FluentValidation auto-validation** for DTOs, registered via `AddFluentValidationAutoValidation()` and assembly scanning. Rules are listed in [Section 6.5](#65-validation).
- Controllers additionally check `ModelState.IsValid` in all five `AuthController` actions (redundant with auto-validation but explicit).
- Frontend uses HTML5 `required` and input types; there is no shared validation schema between frontend and backend.

### 15.2 Business-rule validation

Implemented as controller guards, not as a domain layer:

- duplicate email on registration;
- delete guards for users, vehicles, drivers, bookings;
- ownership/role checks before reads and writes;
- invalid booking ID on payment create/update.

**Not implemented:** vehicle availability check, booking overlap check, date-range consistency against vehicle status, fare computation, payment amount vs. booking total, booking state-transition rules (e.g. preventing Cancelled → Completed beyond the validator's enum check).

### 15.3 HTTP errors

| Source | Mechanism |
|---|---|
| Authentication failure | JWT middleware returns 401; login failure returns 401 JSON message. |
| Authorization failure | `[Authorize]` returns 401/403; `Forbid()` returns 403. |
| Not found | `NotFound()` after `FindAsync`/`FirstOrDefaultAsync`. |
| Bad input | `BadRequest(ModelState)` or automatic `ValidationProblemDetails`. |
| Business guard | `BadRequest(new { message = ... })`. |
| Exceptions in auth flow | `try/catch` with `ILogger.LogError` and generic 500 message. |
| Concurrency | `DbUpdateConcurrencyException` → 404 if row gone, otherwise rethrow. |

No `UseExceptionHandler`, no `ProblemDetails` customization, no error-code enumeration, no global correlation ID.

### 15.4 Database errors

`SaveChangesAsync` is awaited without try/catch in resource controllers, so SQL errors (constraint violations, connection failures) propagate to the default ASP.NET Core pipeline. The only database-specific catch is `DbUpdateConcurrencyException` in booking/payment updates. **Not verified in source code:** the exact response body for unhandled exceptions at runtime.

### 15.5 Frontend error handling

- axios interceptors log errors with status and response body.
- Resource pages surface `err.response.data.message` in form error state.
- Dashboard/Users show a connection-error card with a reload button.
- Bookings/Payments lack `.catch()` on initial fetches; API failures leave the page in its loading state (or produce an unhandled rejection).
- Delete failures are shown via `window.alert`.

---

## 16. Security Considerations

Only measures actually present in source are claimed here.

| Measure | Implementation | Assessment |
|---|---|---|
| Password hashing | `SHA256` + Base64 in `AuthService.HashPassword`, used by `RegisterAsync` and `ChangePasswordAsync` | Those two flows hash the value, **but** `UserController.CreateUser`/`UpdateUser` write `dto.PasswordHash` verbatim and the frontend sends a plaintext password in that field, so those paths can store plaintext. Even where hashing is used, SHA-256 is fast, unsalted, and unsuitable for passwords. Identity/PBKDF2/BCrypt/Argon2 are not used. |
| Authentication | JWT Bearer, HMAC-SHA256, issuer/audience/lifetime validation, zero clock skew | Implemented in `Program.cs` and `JwtService.cs`. |
| Secret handling | Secret key in `appsettings.json`; value is a placeholder | **No secret store, user-secrets, or environment-based secret is configured.** `appsettings.*.json` is checked into the repository. |
| Authorization | `[Authorize]` + roles + inline ownership checks | Implemented; role checks are attributes, ownership checks are per-action code. |
| Input validation | DataAnnotations + FluentValidation | Implemented for DTOs/auth models; no validation on query filter inputs beyond types. |
| CORS | `AllowReactApp` allowlist of four localhost origins, any header/method | Restricts origins, but the allowed set is development-only and includes no production origin. |
| SQL injection protection | EF Core parameterized queries via LINQ; no raw SQL from user input in application code | EF Core parameterization is used throughout controllers/services. The `.sql` scripts are static provisioning files, not user-driven queries. |
| HTTPS | `UseHttpsRedirection()`; `RequireHttpsMetadata = false` | Redirection is enabled; the JWT handler does not require HTTPS metadata. The `http` launch profile is the default dev profile. |
| Token revocation / logout | None | No blacklist, no refresh-token storage, no logout action. |
| Refresh tokens | Random 64-byte Base64 value returned but never stored or validated | `/api/auth/refresh` is a stub. |
| Rate limiting / lockout | None | No ASP.NET Core rate limiter or account lockout configured. |
| CSRF | Not applicable in the same way as cookie auth (Bearer header); no anti-forgery implementation | No cookie-based authentication is used. |
| Secret redaction in logs | Auth failures log email addresses, not passwords or tokens | Exception logging in `AuthController` logs `request.Email`; `JwtService` logs validation warnings without token text. |

> **No claims are made** about audit logging, encryption at rest, 2FA, password complexity enforcement beyond `MinLength(6)`, or dependency scanning — none of these were found in source.

---

## 17. Design Decisions and Technical Trade-offs

> **Legend:** *[Documented]* = an explicit comment or construct in source. *[Inferred]* = a plausible rationale derived from the code; not stated by the authors.

### 17.1 Controllers call `VehicleBookingContext` directly — no repository layer

- **Implemented:** all five resource controllers inject the EF `DbContext`.
- *[Inferred] why:* fastest path for a small CRUD API; EF already implements unit-of-work and repository patterns.
- **Advantages:** less boilerplate, straightforward async LINQ, easy to read.
- **Disadvantages:** HTTP layer coupled to EF; business rules live in controllers; harder to unit-test without a database.
- **Alternatives:** repository + service layer, or CQRS/MediatR handlers.
- **Potential improvement:** extract query/command services for booking and payment rules; keep controllers thin.

### 17.2 Two extracted services for auth only

- **Implemented:** `IAuthService`/`AuthService` and `IJwtService`/`JwtService`, registered as scoped; other domains have no services.
- *[Inferred] why:* authentication was perceived as the only logic worth abstracting/testable early.
- **Advantages:** demonstrates DI and interface-based design; controllers stay small for auth.
- **Disadvantages:** inconsistent architecture; unused interface methods (`ValidateUserAsync`, `ValidateToken`, `GetPrincipalFromExpiredToken`).
- **Potential improvement:** apply the same abstraction consistently or remove unused contracts.

### 17.3 Unsalted SHA-256 password hashing

- **Implemented:** `HashPassword` in `AuthService`; `add_admin_user.sql` stores SHA-256 hex digests.
- *[Documented]* `README_AUTH.md` says "Passwords are hashed using SHA256 before storage".
- *[Inferred] why:* simplicity and no external identity dependency.
- **Advantages:** trivial to implement, deterministic (matches seeded hashes in principle).
- **Disadvantages:** vulnerable to rainbow-table and GPU attacks; identical passwords produce identical hashes. Additionally, seeded hashes are **hex** while the app emits **Base64**, so the seeded admin credentials may not authenticate — **Not verified in source code** at runtime, but the encodings demonstrably differ.
- **Alternatives/improvement:** ASP.NET Core Identity, PBKDF2 with per-user salt and high iteration count, BCrypt, or Argon2id, plus a migration path for existing hashes.

### 17.4 Custom JWT service instead of an identity provider

- **Implemented:** `JwtService` builds claims and signs tokens with a symmetric key from configuration.
- *[Inferred] why:* minimal dependency footprint and full control over claims.
- **Advantages:** small, transparent, easy to demo; Swagger Bearer definition included.
- **Disadvantages:** no refresh rotation, no revocation, key rotation, or JWKS; symmetric key must be shared securely.
- **Improvement:** asymmetric signing (RS256), short-lived access tokens, refresh tokens persisted with rotation/reuse detection, and logout blacklisting.

### 17.5 Schema managed by SQL scripts, not EF migrations

- **Implemented:** five `.sql` files; no `Migrations/` directory and no migration API calls.
- *[Inferred] why:* quickest way to reset a demo database with predictable sample data.
- **Advantages:** deterministic seed, easy for manual SQL demos, full control of CHECK constraints.
- **Disadvantages:** no versioned schema history, no automated upgrade path, drift between model and schema (`ImageUrl`, role/status enums, database name).
- **Improvement:** introduce EF Core migrations and a small idempotent seeder; keep sample data in dev-only configuration.

### 17.6 Both DataAnnotations and FluentValidation

- **Implemented:** attributes on auth models/User entity; FluentValidation for DTOs; both active simultaneously.
- *[Inferred] why:* DataAnnotations cover simple auth fields; FluentValidation adds cross-field rules (e.g. `ToDateTime > FromDateTime`).
- **Advantages:** expressive rules and automatic 400 responses.
- **Disadvantages:** two validation systems to maintain; overlapping rules; validator enum sets disagree with SQL CHECK constraints.
- **Improvement:** consolidate on one approach and derive allowed values from a single source (constants/enums shared with the DB seed).

### 17.7 `ReferenceLoopHandling.Ignore` plus `[JsonIgnore]`

- **Implemented:** Newtonsoft configured globally; navigation collections marked `[JsonIgnore]`.
- *[Inferred] why:* EF navigation properties create cycles when serializing Bookings/Payments with included entities.
- **Advantages:** prevents infinite recursion with minimal code.
- **Disadvantages:** related data is silently dropped unless explicitly projected; the client cannot decide what to include.
- **Improvement:** explicit response DTOs or DTO projection with `Select`, plus opt-in expansion fields.

### 17.8 Ownership checks inline instead of authorization policies

- **Implemented:** repeated claim parsing and `Forbid()` calls in User/Booking/Payment controllers.
- *[Inferred] why:* straightforward to write for a small API.
- **Advantages:** explicit and easy to follow at the action level.
- **Disadvantages:** duplication, easy to omit in a new action, no single place to audit.
- **Improvement:** custom authorization policies/handlers (e.g. `MustOwnBooking`) and an extension method for the current user id.

### 17.9 Client-side search/filter in addition to server endpoints

- **Implemented:** backend `/filter` endpoints **and** frontend filtering of full lists.
- *[Inferred] why:* simple UI without extra round trips.
- **Advantages:** instant filtering, no backend changes for UI tweaks.
- **Disadvantages:** fetches entire tables on every search context update; does not scale; stale data possible.
- **Improvement:** server-side pagination/search with debounced queries and cancellable requests.

### 17.10 Hard-coded frontend API base URL

- **Implemented:** `http://localhost:5015/api` in `api.ts`.
- *[Inferred] why:* local development convenience.
- **Advantages:** zero configuration to start locally.
- **Disadvantages:** cannot deploy to another host without a code change; no runtime configuration.
- **Improvement:** Vite `import.meta.env.VITE_API_BASE_URL` with `.env` templates.

---

## 18. Known Limitations and Future Improvements

### 18.1 Confirmed limitations (observable in source)

| # | Limitation | Evidence |
|---|---|---|
| 1 | Refresh tokens are generated but never stored or validated; `/api/auth/refresh` always returns 400 | `AuthService.cs`, `AuthController.cs` |
| 2 | No logout, token revocation, or blacklist | no such action or table in repository |
| 3 | Frontend has no login flow, no token storage, and no `Authorization` header; all protected API calls from the UI would be 401 | `src/services/api.ts`, `App.tsx`, `UserContext.tsx` |
| 4 | Frontend field drift: `Vehicles.tsx` uses `make/year/licensePlate/color/dailyRate` and `Drivers.tsx` uses `licenseNumber/status/experienceYears`, none of which exist in the shared types or backend entities | page files vs `src/types/index.ts`, `Backend/Models/` |
| 5 | Database name mismatch: app uses `Database=VehicleBooking`, scripts create `vehicle_booking` | `appsettings*.json` vs `database/*.sql` |
| 6 | Seeded admin/user password hashes are hex strings while `AuthService` produces Base64; seeded sample users have non-hash placeholder values | `add_admin_user.sql`, `fresh_database.sql`, `AuthService.cs` |
| 7 | Validator enums disagree with SQL CHECK constraints: booking `Completed` and payment `Paid`/`Refunded` are accepted by validation but rejected by the DB; validator allows role `Driver` while DB CHECK allows only Admin/User | validators vs `fresh_database.sql` |
| 8 | `ImageUrl` exists in EF model and `add_image_url.sql` but not in `fresh_database.sql` | source files |
| 9 | No EF Core migrations or schema versioning | repository-wide search |
| 10 | No automated tests and no CI configuration | repository-wide search |
| 11 | No booking overlap check, no vehicle availability check, and no automatic `IsAvailable` update on booking | `BookingController.cs` |
| 12 | No fare calculation; payment amount is caller-supplied | `PaymentController.cs` |
| 13 | No pagination on any list endpoint; global search fetches all five collections | controllers, `SearchContext.tsx` |
| 14 | Booking/Payment/Profile "New/Edit/View/Logout/Settings" buttons in UI are not wired to handlers | page files, `Topbar.tsx` |
| 15 | `ApiDebug.tsx` calls a non-existent `/api/test/health` and is not routed | `ApiDebug.tsx`, `App.tsx`, `TestController.cs` |
| 16 | `Profile.tsx` sends a partial DTO to a full-field `PUT`, risking loss of role/password/active values | `Profile.tsx`, `UserController.UpdateUser` |
| 17 | Placeholder JWT secret committed in appsettings; no secret store | `appsettings*.json` |
| 18 | `ApiController` auto-validation responses plus manual `ModelState` checks coexist; unhandled exceptions in non-auth controllers have no custom handler | `AuthController.cs`, `Program.cs` |
| 19 | `RequireHttpsMetadata = false` and an HTTP dev profile are enabled | `Program.cs`, `launchSettings.json` |
| 20 | Unused DTO variants and unused service methods remain in source | `Models/`, `Services/` |
| 21 | `AuthResponse.ExpiresAt` is hard-coded to 60 minutes in `AuthService`; it ignores `JwtSettings:ExpirationMinutes`, so a changed setting makes `expiresAt` disagree with the JWT's real `exp` | `AuthService.cs` lines 53 and 101; `JwtService.cs` lines 46–48 |
| 22 | `UserController.CreateUser`/`UpdateUser` store `dto.PasswordHash` unchanged with no hashing; the frontend puts a plaintext password into that field | `UserController.cs` lines 55–62 and 86–90; `src/pages/Users.tsx` lines 91–99 |

### 18.2 Suggested improvements (not implemented)

**Security**

- Replace SHA-256 with a salted, adaptive password hash; migrate existing hashes on next login.
- Move secrets to environment variables / user-secrets / a vault; rotate the JWT key.
- Add refresh-token persistence with rotation and reuse detection, plus logout.
- Add rate limiting and account lockout on login/register.
- Enable HTTPS-only in production and consider `RequireHttpsMetadata = true`.

**Correctness and data integrity**

- Unify role/status enums across validators, SQL CHECK constraints, and frontend selects.
- Align the database name in configuration and scripts; add migrations so schema and model cannot drift.
- Add a unique/constraint-based check for overlapping bookings per vehicle (transactional), and derive fare from `RatePerKM` with server-side validation that `Amount` matches.
- Use rowversion concurrency tokens instead of relying on `DbUpdateConcurrencyException` without a concurrency token.

**Architecture and performance**

- Introduce service/query layers or MediatR for booking/payment rules; add `[ApiController]`-friendly response DTOs.
- Add pagination, filtering, and sorting server-side; stop fetching all records for client-side global search.
- Replace inline ownership checks with reusable authorization policies.
- Add `UseExceptionHandler` with consistent `ProblemDetails` and structured logging.

**Frontend**

- Implement a real auth flow (login page, token in memory/secure cookie, axios interceptor adding Bearer, protected routes, logout UI).
- Regenerate the `Vehicle`/`Driver` TypeScript types and forms from the actual API/DTOs; decide whether the extra UI fields should be added to the backend or removed from the UI.
- Wire up the inert buttons and add proper `.catch()` handling for all list requests.

**Testing and operations**

- Add xUnit unit/integration tests and Vitest/RTL component tests with CI.
- Replace smoke scripts with assertion-based contract tests covering all 38 endpoints.
- Add health endpoint, metrics, and deployment documentation.

---

## 19. Interview Preparation Guide

### 19.A Project explanation

#### 19.A.1 One-minute explanation

> "Vehicle Booking Web API is a vehicle-rental administration system with two parts. The backend is a single ASP.NET Core 8 Web API that exposes REST endpoints for users, vehicles, drivers, bookings, and payments, backed by SQL Server through EF Core. It uses JWT bearer authentication with role-based and ownership-based authorization. The frontend is a React 19 + TypeScript + Vite admin panel that consumes the API through a typed axios service layer and shows dashboards, CRUD screens, and global search. The schema and sample data are provisioned with SQL scripts rather than EF migrations, and two PowerShell scripts provide manual API smoke tests."

#### 19.A.2 Three-minute explanation

> "The repository contains a `Backend` folder and a `vehicle-booking-frontend` folder. The backend's `Program.cs` is the composition root: it registers a scoped `VehicleBookingContext` with SQL Server, configures JWT bearer validation for issuer, audience, signature and lifetime, registers `IAuthService`/`AuthService` and `IJwtService`/`JwtService`, enables automatic FluentValidation, Swagger in Development, a CORS policy for four localhost React ports, and then builds the pipeline in the order Swagger → HTTPS redirection → CORS → authentication → authorization → controller mapping.
>
> There are seven controllers. `AuthController` handles registration, login, a deliberately unimplemented refresh stub, password change and current-user lookup. `UserController`, `VehicleController`, `DriverController`, `BookingController` and `PaymentController` provide CRUD over five EF entities; the resource controllers inject the DbContext directly — there is no repository layer. `TestController` exposes public, authenticated, admin-only and user-only diagnostic endpoints.
>
> Authorization combines attributes with inline claim checks: non-admin users can only read and modify their own bookings, payments, and profile, and deletion is guarded by dependent-row checks. Data lives in five tables with identity primary keys, unique indexes on email, vehicle number and phone, a unique driver-to-vehicle assignment, and CHECK constraints for roles and statuses. No EF migrations exist; five SQL scripts create, seed, reset and patch the database.
>
> The frontend is a React admin panel with routes for dashboard, users, vehicles, drivers, bookings, payments and profile. It uses axios with a hard-coded base URL of `http://localhost:5015/api`, three contexts for dark mode, a mock current user, and debounced global search, plus page-level `useState` for CRUD modals and filters. A key caveat to be honest about in an interview is that the frontend does not yet implement a login flow or attach the JWT, and some page fields no longer match the backend model."

#### 19.A.3 Five-minute technical explanation

Cover, in order:

1. **Composition root** — `Program.cs` registrations and middleware order; explain why CORS precedes authentication and why Swagger is Development-only.
2. **Auth internals** — `RegisterRequest`/`LoginRequest` DataAnnotations; `AuthService` duplicate check, SHA-256 + Base64 hashing, `JwtService` claims and HMAC-SHA256 signing, 60-minute expiry, refresh stub; claim names consumed by controllers.
3. **Data access** — `VehicleBookingContext.OnModelCreating`: explicit key/column names, unique indexes, `DeleteBehavior.ClientSetNull`, default SQL values; async EF calls; `Include`/`ThenInclude` for booking/payment reads; no migrations.
4. **Controller behaviour** — route naming via `[Route("api/[controller]")]`; admin gates vs owner checks; delete guards; `DbUpdateConcurrencyException` handling; status codes.
5. **Validation** — FluentValidation auto-validation plus DataAnnotations; concrete rules and the mismatch with SQL CHECK constraints.
6. **Frontend integration** — axios instance, typed wrappers, contexts, routes, dashboard aggregation, global search; the missing Bearer header and field drift.
7. **Testing/ops** — two PowerShell smoke scripts, Swagger manual testing, SQL provisioning scripts, ports 5015/7010/5173.
8. **Critical assessment** — what is production-ready vs demo-grade (hashing, secrets, refresh/logout, migrations, tests, pagination, booking overlap).

### 19.B Technical discussion topics

All topics below are grounded in this repository:

- **Backend architecture:** minimal hosting in `Program.cs`, scoped DI, controller-over-DbContext design, absence of repository layer.
- **OOP and SOLID:** `IAuthService`/`IJwtService` interfaces and constructor injection; single responsibility of controllers vs services; where SOLID is violated (controllers doing authorization, persistence and mapping).
- **Dependency injection:** lifetimes (`AddDbContext`, `AddScoped`), `ILogger<T>`, `IConfiguration`, and how `VehicleBookingContext` is injected into five controllers.
- **REST API design:** `[Route("api/[controller]")]`, HTTP verb mapping, `ActionResult<T>`, status-code choices, `CreatedAtAction`, route ordering of `{id}` vs `filter`.
- **Database relationships:** one-to-many Users→Bookings, Vehicles→Bookings, Bookings→Payments; an optional one-to-zero-or-one Vehicle↔Driver (unique FK on `Drivers.AssignedVehicleID`); `ClientSetNull` delete behaviour; controller-level delete guards.
- **Entity Framework and ORM:** `DbSet`s, `OnModelCreating` fluent configuration, `AsQueryable` filter composition, `Include`/`ThenInclude`, `FindAsync`, `AnyAsync`, `EntityState.Modified`, concurrency exceptions, design-time `OnConfiguring` fallback.
- **Authentication and authorization:** JWT claim types, HMAC-SHA256, issuer/audience/lifetime validation, `[Authorize]` and role attributes, inline ownership checks, the refresh stub and absence of logout.
- **Async programming:** async EF APIs throughout controllers/services, `Task<ActionResult<T>>`, `await`, and the `async void`-free structure; no `ConfigureAwait` usage.
- **Exception handling:** per-action try/catch in `AuthController`, service-level catch-and-return-null, `DbUpdateConcurrencyException`, no global handler.
- **Validation:** DataAnnotations vs FluentValidation, automatic model validation, cross-field rules (`ToDateTime > FromDateTime`), enum whitelists and their mismatch with SQL CHECKs.
- **Frontend integration:** axios instance/interceptors, typed resource wrappers, React contexts, debounced client-side search, dashboard aggregation, route table, missing auth header.
- **Security:** SHA-256 hashing, secret in appsettings, CORS allowlist, EF parameterization, HTTPS redirection, no rate limiting or revocation.
- **Performance:** `ToListAsync()` without pagination, N+1 risk in global search, `Include` breadth on booking/payment reads, client-side filtering of full datasets.
- **Design trade-offs:** SQL scripts vs migrations, controller-direct EF vs service layer, Newtonsoft cycle handling vs response DTOs, symmetric vs asymmetric JWT keys, hardcoded API URL vs environment configuration.

### 19.C Instructions for AI Interviewers

> **Dedicated subsection: `Instructions for AI Interviewers`.** Any AI assistant generating interview material from this project must follow these rules.

1. **Read this README and inspect the actual source code before generating questions.** Use the repository tree in [Section 5](#5-repository-structure), then open the specific controller, service, model, validator, SQL script, or frontend file relevant to each question. Do not rely on the README alone if the code is available.
2. **Generate questions based on real classes, methods, endpoints, database relationships, and business logic.** Good examples: `AuthService.RegisterAsync`, `JwtService.GenerateJwtToken`, `VehicleController.DeleteVehicle`, `BookingController.UpdateBooking`, `BookingDtoValidator`, `VehicleBookingContext.OnModelCreating`, `Payments.BookingId` FK, `/api/test/admin`, `SearchContext.performSearch`.
3. **Avoid generic questions that have no connection to the project.** Do not ask "What is REST?" or "What is SQL?" in isolation; instead ask how this project uses `[Route("api/[controller]")]`, `ActionResult<T>`, or `UseSqlServer`.
4. **Ask questions about WHY a particular implementation was chosen.** Example: "Why might the authors have used controller-direct EF access instead of a repository layer, and what did that cost them?" Distinguish documented rationale from inference — see [Section 17](#17-design-decisions-and-technical-trade-offs).
5. **Ask what would happen if a particular method failed.** Example: "What happens if `SaveChangesAsync` in `AuthService.RegisterAsync` throws? Which layer catches it, what does the client receive, and what is logged?" Or: "What if `JwtService.GenerateRefreshToken` is compromised but `/api/auth/refresh` is a stub — what is the actual impact?"
6. **Ask about edge cases, concurrency, validation, security, and performance.** Examples: two users booking the same vehicle at overlapping times; a seeded 2024 booking updated through the future-date validator; a non-admin calling `PUT /api/booking/{id}` with another user's `UserId`; `Amount` supplied by the client; global search fetching all five collections.
7. **Ask questions about alternative implementations and technical trade-offs.** Always require the candidate to name at least one alternative and one cost/benefit (e.g. EF migrations vs SQL scripts, SHA-256 vs Argon2, inline ownership checks vs authorization policies, client-side vs server-side filtering).
8. **Generate follow-up questions based on the candidate's answers.** If they say "add a service layer", ask what interface they would define, how they would register it in `Program.cs`, and which controllers would change. If they say "use EF migrations", ask how they would handle the existing SQL CHECK constraints and sample data.
9. **Distinguish between questions about implemented features and hypothetical improvements.** Prefix hypothetical questions with "If you were to extend this project…" or "Given that this is not implemented…". Never imply that refresh validation, logout, a frontend login page, pagination, booking overlap checks, or tests exist.
10. **Never assume that an unimplemented feature exists.** Verify against [Section 18](#18-known-limitations-and-future-improvements). If unsure, say "Not verified in source code". Do not invent endpoints, columns, roles, statuses, or environment variables.

#### Difficulty levels

| Level | Focus | Example question grounded in this project |
|---|---|---|
| **Easy** | Basic project understanding and definitions | "Which controllers exist, and what does `TestController` demonstrate?" / "What are the five tables and their primary keys?" / "What claims does `GenerateJwtToken` put in a token?" |
| **Medium** | Implementation details, code flow, reasoning | "Trace `POST /api/booking` from middleware to `SaveChangesAsync`, including every authorization and validation step." / "Why does `DeleteVehicle` check both `Bookings` and `Drivers` before deleting?" |
| **Advanced** | Architecture, optimization, security, concurrency, failure scenarios | "Two users attempt to book the same vehicle for overlapping intervals. What does the current code do, what database constraints exist, and how would you fix it?" / "The seeded admin hash is hex while `AuthService` emits Base64 — explain the consequence and a migration strategy." / "How would you replace inline ownership checks with reusable authorization handlers?" |
| **Expert** | Deep trade-offs, scalability, design alternatives, system-level reasoning | "Design the evolution of this codebase from SQL-script provisioning and symmetric JWTs to versioned migrations, asymmetric keys, refresh rotation and revocation, without breaking existing clients. What are the compatibility steps and failure modes?" / "Evaluate whether to keep controller-direct EF access, introduce a service layer, or adopt CQRS for booking/payment rules — with concrete cost/benefit for this repository." |

#### Suggested question generation template

```text
Context: <file(s) and endpoint(s) from Sections 5–11>
Question: <project-specific question about real code>
Why it matters: <concept being tested>
Follow-ups: <2–3 adaptive probes based on the answer>
Feature status: Implemented | Explicitly unimplemented | Hypothetical improvement
```

### 19.D Recommended interview preparation topics (prioritized)

1. **`Program.cs` pipeline and DI registrations** — middleware order, scoped services, CORS, JWT options, Swagger.
2. **JWT flow end to end** — register/login, claims, validation parameters, protected endpoints, refresh stub, no logout.
3. **The five controllers and their status codes** — especially admin gates, ownership checks, and delete guards.
4. **EF Core model configuration** — keys, unique indexes, `ClientSetNull`, defaults, `Include`, async queries, no migrations.
5. **FluentValidation rules and the enum/CONSTRAINT mismatches** — a rich source of "why" and "what if" questions.
6. **Password hashing and seeded credentials** — SHA-256/Base64 vs hex, security weaknesses, migration strategy.
7. **Frontend-to-backend flow** — axios service layer, contexts, routes, dashboard aggregation, global search, and the missing auth integration.
8. **Booking/payment domain rules that are absent** — overlap detection, availability, fare computation, state transitions.
9. **Testing and operations** — PowerShell smoke scripts, Swagger, SQL scripts, ports, absence of automated tests.
10. **Trade-off fluency** — be ready to defend or critique each decision in [Section 17](#17-design-decisions-and-technical-trade-offs) and each item in [Section 18](#18-known-limitations-and-future-improvements).

---

## 20. Glossary

| Term | Meaning in this project |
|---|---|
| **API** | The ASP.NET Core Web API in `Backend/`, listening on port 5015 by default. |
| **Bearer token** | JWT sent as `Authorization: Bearer <token>`; the only authentication mechanism in the API. |
| **Claim** | A piece of identity data inside the JWT, e.g. `ClaimTypes.NameIdentifier`, `ClaimTypes.Role`. |
| **Controller** | ASP.NET Core class deriving from `ControllerBase` that maps HTTP routes to actions. |
| **DTO (Data Transfer Object)** | Simple class such as `VehicleDto`, `BookingDto`, `UserDto` used as request/response shapes, distinct from EF entities. |
| **DbContext** | `VehicleBookingContext` — EF Core's unit-of-work and query entry point. |
| **EF Core** | Entity Framework Core 8.0.17, the ORM mapping C# entities to SQL Server tables. |
| **Entity** | A class mapped to a table: `User`, `Vehicle`, `Driver`, `Booking`, `Payment`. |
| **FluentValidation** | Library used to declare validation rules in `Vaildators/*.cs`; auto-invoked for action parameters. |
| **HMAC-SHA256** | The symmetric signing algorithm used to sign JWTs with `JwtSettings:SecretKey`. |
| **`[Authorize]`** | ASP.NET Core attribute enforcing authentication; with `Roles = "Admin"` it enforces a role. |
| **Ownership check** | Inline comparison of a record's `UserId` against the token's `NameIdentifier` claim. |
| **`ClientSetNull`** | EF delete behaviour: EF nulls dependent FKs client-side instead of relying on a database cascade. |
| **Navigation property** | EF reference/collection such as `Booking.User` or `User.Bookings`; marked `[JsonIgnore]` here. |
| **Migration** | Versioned schema change in EF Core — **none exist** in this repository. |
| **Seed data** | Sample rows inserted by the SQL scripts (8 users, 10 vehicles, 8 drivers, 10 bookings, 10 payments). |
| **Swagger / OpenAPI** | Generated API documentation UI at `/swagger`, enabled in Development only. |
| **CORS** | Backend policy `AllowReactApp` that permits the React dev origins to call the API. |
| **Interceptor** | axios request/response hook in `api.ts`; currently only logs. |
| **Context (React)** | `DarkModeContext`, `UserContext`, `SearchContext` — shared state providers used by `App.tsx`. |
| **Vite** | Frontend dev server and bundler (`npm run dev`, `npm run build`). |
| **Smoke test** | A shallow connectivity check; here the two `.ps1` scripts that call endpoints and print results. |
| **Refresh token stub** | `/api/auth/refresh` — always returns 400; a random refresh token is issued but never persisted. |

---

## 21. Author and Repository

- **Repository:** <https://github.com/Trivediutsav89/Vehicle_Booking_webapi>
- **Author:** Utsav Trivedi
- **Portfolio:** <https://www.utsav.live/>
- **LinkedIn:** <https://www.linkedin.com/in/utsav-trivedi82/>

---

*This README was generated from direct source inspection of the repository. It intentionally documents only implemented behaviour and marks unverified or absent capabilities explicitly. No application source code, configuration, database schema, or dependency was modified in producing it.*
