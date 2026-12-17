# Vehicle Booking System — Authentication and Security

## Registration flow

`POST /api/auth/register` validates `RegisterRequest` with DataAnnotations, checks for an existing email, hashes the password with PBKDF2-HMAC-SHA256, inserts the user as active, and returns `AuthResponse` (JWT, refresh token string, `expiresAt`, user DTO). Status 201 via `CreatedAtAction(nameof(Login), response)`.

## Login flow

`POST /api/auth/login` validates the request, finds an active user by exact email, verifies the password, and returns `AuthResponse`. Failures return 401 with a generic message. On success, an older stored hash is upgraded (see below).

## Password hash format and configuration

Stored format:

```text
$pbkdf2-sha256$<iterations>$<base64 salt>$<base64 derived key>
```

| Property | Value |
|---|---|
| Algorithm | PBKDF2-HMAC-SHA256 (`Rfc2898DeriveBytes.Pbkdf2`) |
| Target iterations | 600,000 (`PasswordHasher.TargetIterations`) |
| Legacy supported | 100,000 PBKDF2 and unsalted SHA-256/Base64 |
| Salt | 16 cryptographically random bytes |
| Derived key | 32 bytes |
| Comparison | `CryptographicOperations.FixedTimeEquals` |

`GetIterations(stored)` reads the stored work factor; `NeedsUpgrade` detects legacy SHA-256 or a PBKDF2 count below the target. Malformed values fail verification safely.

## Legacy hash migration

1. `Verify(password, stored)` uses the format recorded in the hash — legacy SHA-256 and old PBKDF2 both work.
2. On successful login, `AuthService.UpgradeHashIfNeededAsync` generates a hash at the target work factor.
3. Persistence uses a conditional SQL update: `UPDATE dbo.Users SET PasswordHash = {new} WHERE UserID = {id} AND PasswordHash = {original}`. Two concurrent logins cannot overwrite a newer hash.
4. Invalid logins never trigger an upgrade. The password itself never changes. Persistence failures are logged as warnings with user id only; the login still succeeds.

Database verification: `LegacyPasswordMigrationTests` proved that a legacy SHA-256 hash in the isolated test database becomes `$pbkdf2-sha256$600000$...` after a real login, still verifies with the same password, is unchanged by an invalid login, and is not rehashed on a second login.

## JWT generation and validation

`JwtService.GenerateJwtToken` creates claims for `NameIdentifier`, `Email`, `Name`, `Role` and `IsActive`, sets issuer/audience from configuration, expiry from `ExpirationMinutes`, and signs with HMAC-SHA256. `Program.cs` configures validation of signature, issuer, audience and lifetime with `ClockSkew = TimeSpan.Zero`. `ValidateToken` and `GetPrincipalFromExpiredToken` exist as unused helpers.

The refresh token is random bytes returned in the response but is never stored or validated; `/api/auth/refresh` returns 400. There is no logout or revocation.

## Authorization and ownership

- `[Authorize]` on User, Vehicle, Driver, Booking and Payment controllers.
- `[Authorize(Roles = "Admin")]` on user list/create/delete and vehicle/driver create/update/delete.
- `[Authorize(Roles = "User")]` on `/api/test/user`.
- Ownership: inline comparison of `UserId` claim against record `UserId`; `Forbid()` returns 403. Non-admin list endpoints add a `Where` filter instead.

## Rate limiting

Built-in ASP.NET Core 8 fixed-window limiter, policy `auth`, 5 requests per minute keyed by `HttpContext.Connection.RemoteIpAddress`, applied only to login and register. Exceeding the limit returns HTTP 429 with a generic message. Forwarded headers are not trusted. Limitations: in-memory and per-process, IP-based, no account lockout.

## Sensitive-data protection

`UserResponseDto` contains only `UserId`, `Name`, `Email`, `Role` and `IsActive`. User list/detail use EF `Select` projections, `AuthResponse.User` and `/api/auth/me` use the same DTO. No API response contains a password hash. `SensitiveDataTests` and runtime checks verify this.

## Configuration validation

`JwtConfiguration.Validate(builder.Configuration)` runs at startup and throws if the signing key is missing or shorter than 32 characters, if issuer/audience are missing, or if expiration is not positive. No secret is logged. Signing keys are supplied through configuration (for example `JwtSettings__SecretKey`); appsettings files contain no secret.

## Authentication flow diagram

```mermaid
sequenceDiagram
    participant C as Client
    participant AC as AuthController
    participant AS as AuthService
    participant PH as PasswordHasher
    participant DB as SQL Server
    participant JW as JwtService

    C->>AC: POST /api/auth/login {email,password}
    AC->>AS: AuthenticateAsync(request)
    AS->>DB: SELECT active user by email
    DB-->>AS: user (stored hash)
    AS->>PH: Verify(password, storedHash)
    PH-->>AS: true / false
    alt invalid credentials
        AS-->>AC: null
        AC-->>C: 401 Invalid email or password
    else valid
        AS->>PH: Hash(password) if NeedsUpgrade
        PH-->>AS: new 600k hash
        AS->>DB: Conditional UPDATE if upgrade needed
        AS->>JW: GenerateJwtToken(user)
        JW-->>AS: JWT
        AS-->>AC: AuthResponse (UserResponseDto)
        AC-->>C: 200 OK
    end
```

## Known security limitations

- Refresh-token storage/validation and logout are not implemented.
- Rate limiting is in-memory and per-process.
- No HTTPS-only enforcement; `RequireHttpsMetadata = false`.
- CORS allowlist contains only localhost origins.
- Admin user create/update still accepts the legacy `passwordHash` field as password input for compatibility.
- No audit logging or account lockout beyond IP throttling.
