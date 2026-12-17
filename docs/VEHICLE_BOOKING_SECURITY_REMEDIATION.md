# Vehicle Booking System — Security Remediation Report

**Date:** 2026-12-17. **Scope:** local development only. No deployment, no external service, no schema changes applied.

---

## 1. Re-audit and remediation checklist

| Finding | Existing implementation (before) | Risk | Fix implemented | Files affected | DB change? |
|---|---|---|---|---|---|
| Unsalted SHA-256 password hashing | `AuthService.HashPassword`: `Base64(SHA256(UTF8(password)))` | Fast, unsalted, GPU/rainbow-table attack; identical passwords produce identical hashes | PBKDF2-HMAC-SHA256, **600,000** iterations (OWASP), 16-byte random salt, 32-byte key, versioned self-describing format, fixed-time comparison; 100,000-iteration and legacy hashes still verify and upgrade on login | `Services/PasswordHasher.cs`, `Services/AuthService.cs` | No - `NVARCHAR(255)` accommodates the encoded value |
| Password hash exposed by admin endpoints | `UserController` returned tracked `User` entities containing `PasswordHash`; `AuthResponse.User` was `UserDto` with that field | Credential material returned to clients | Explicit `UserResponseDto` projections for all user responses; `AuthResponse.User` changed to `UserResponseDto`; no authentication field in any response | `Models/User.cs`, `Models/AuthModels.cs`, `Controllers/UserController.cs`, `Controllers/AuthController.cs`, `Services/AuthService.cs` | No |
| Admin user create/update stored caller-provided hash | `PasswordHash = dto.PasswordHash` verbatim | Plaintext or arbitrary hash persisted | Server hashes the supplied password; new optional `Password` field preferred; legacy field treated as plaintext input | `Controllers/UserController.cs`, `Models/User.cs`, `Vaildators/UserDtoValidator.cs` | No |
| Placeholder JWT secret in tracked configuration | Both appsettings files contained a placeholder key | Predictable signing key; false sense of security | Removed key from both files; startup validation fails fast; secret supplied through configuration/env | `appsettings.json`, `appsettings.Development.json`, `Services/JwtConfiguration.cs`, `Program.cs` | No |
| No authentication rate limiting | None | Unlimited credential stuffing / brute force | Built-in ASP.NET Core 8 fixed-window limiter, 5 requests/minute per connection IP on login and register; HTTP 429 | `Program.cs`, `Controllers/AuthController.cs` | No |
| Booking overlap race | `AnyAsync` then insert, no transaction | Two concurrent overlapping bookings | Transaction + `sp_getapplock` keyed by vehicle; overlap check and insert inside lock | `Controllers/BookingController.cs` | No (recommended index script not executed) |
| No automated tests | No test project; `dotnet test` discovered none | Regressions undetected | NUnit test project from cached packages, 31 tests | `Backend.Tests/` | No |
| Refresh token / logout incomplete | Refresh token generated, never stored; refresh endpoint 400; no logout | Incomplete session lifecycle | **Not fixed** — requires schema change and explicit approval | — | Yes (would need a refresh-token table) |

---

## 2. Password hash format and legacy migration

**New format:** `$pbkdf2-sha256$<iterations>$<base64(salt)>$<base64(derived-key)>`
- Iterations for new hashes and upgrades: **`600_000`** (`PasswordHasher.TargetIterations`)
- Older supported value: `100_000` (`PasswordHasher.LegacyIterations`) — still verifies, marked for upgrade
- Salt: 16 cryptographically random bytes per password
- Derived key: 32 bytes via `Rfc2898DeriveBytes.Pbkdf2(..., HashAlgorithmName.SHA256, ...)`
- Comparison: `CryptographicOperations.FixedTimeEquals`
- `GetIterations(stored)` reads the stored work factor; malformed values return null and never verify

**Detection and upgrade:**
1. `NeedsUpgrade(stored)` returns true for legacy SHA-256 hashes, for PBKDF2 hashes with a stored iteration count below the target, and for malformed PBKDF2 strings.
2. `AuthenticateAsync` / `ValidateUserAsync` verify the submitted password against the *stored* format — legacy SHA-256 and 100,000-iteration PBKDF2 both remain valid.
3. On success, a new hash at the target work factor is generated and persisted with a **conditional update** (`UPDATE ... WHERE UserID = ... AND PasswordHash = <original>`), so two concurrent logins cannot overwrite a newer hash.
4. Invalid logins never trigger an upgrade. A persistence failure is logged as a warning (user id only) and does not lock the user out.
5. Changed passwords and new registrations always write the target format. No code path downgrades a hash.
6. No password, salt or hash is logged anywhere.

**Database verification:** `LegacyPasswordMigrationTests` (3 integration tests) create a temporary user with a legacy hash in the isolated `vehicle_booking_security_test` database, log in through the real `AuthService`, and read the stored hash back: format changed to PBKDF2, stored iterations = 600,000, password still verifies, invalid login does not alter the hash, second login does not rehash. All three tests passed; see `docs/VEHICLE_BOOKING_TEST_REPORT.md`.

---

## 3. JWT configuration hardening

- `JwtConfiguration.Validate(builder.Configuration)` runs before any service registration; missing/short key, missing issuer/audience or non-positive expiration throws `InvalidOperationException` with a message that **does not contain the secret**.
- Signing key is read from configuration at runtime, e.g. environment variable `JwtSettings__SecretKey`. No real secret was generated, committed or printed.
- Claim semantics, HMAC-SHA256 signing, issuer/audience/lifetime validation and `ClockSkew = TimeSpan.Zero` are unchanged.
- Local setup: set `JwtSettings__SecretKey` to your own value of at least 32 characters before running the API. Development and production should use different values.
- There is no `.env.example` in this repository. `appsettings*.json` now contain no secret at all.

---

## 4. Rate-limiting policy

| Property | Value |
|---|---|
| Policy name | `auth` |
| Algorithm | Fixed window, `PermitLimit = 5`, `Window = 1 minute`, `QueueLimit = 0` |
| Partition key | `HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"` |
| Applied to | `POST /api/auth/login`, `POST /api/auth/register` only |
| Rejection | HTTP 429 with generic text; no credential information |
| Middleware order | after CORS, before authentication/authorization |
| Forwarded headers | Not trusted; `X-Forwarded-For` cannot spoof the partition key |

**Limitations:** in-memory per-process counters (not shared across multiple instances), IP-based partitioning can affect users behind NAT, and this is not a substitute for account lockout or MFA.

**Runtime evidence:** six consecutive invalid login attempts returned `[401,401,401,401,401,429]`; an unrelated `GET /api/vehicle` immediately afterwards returned 200.

---

## 5. Sensitive-data protection

- `UserResponseDto` contains only `UserId`, `Name`, `Email`, `Role`, `IsActive`.
- `GetAllUsers` and `GetUserById` project directly to this DTO with EF `Select`, so the entity is never serialized.
- `AuthResponse.User` and `GET /api/auth/me` use the same DTO.
- Runtime checks confirmed `GET /api/user`, `GET /api/user/2` and `GET /api/auth/me` contain neither `passwordHash` nor a stored-hash pattern.
- Unit tests serialize lists and nested DTOs and assert the same.

---

## 6. Tests and evidence

| Evidence | Result |
|---|---|
| `dotnet test Backend.Tests/Vehicle_Booking.Tests.csproj` (with local DB env set) | 31 discovered, 31 passed, 0 failed |
| Without integration env var | 31 discovered, 28 passed, 3 skipped |
| `docs/verify-api.mjs` | 13/13 authorization checks passed |
| `docs/verify-security.mjs` | 7/7 security checks passed |
| Startup without signing key | Fails fast with generic message; no secret in output |

Test files: `PasswordHasherTests.cs`, `JwtConfigurationTests.cs`, `SensitiveDataTests.cs`, `BookingValidatorTests.cs`, `EndpointSecurityMetadataTests.cs`, `BookingConcurrencyTests.cs`.

---

## 7. Remaining security risks

1. Refresh tokens remain generated-but-unstored; `/api/auth/refresh` is a 400 stub and there is no logout/revocation. **Requires approval for a schema change.**
2. The admin user API still accepts the legacy `passwordHash` field as plaintext input for compatibility. A dedicated `Password`-only contract is preferred long term.
3. JWT uses a symmetric key; asymmetric signing with rotation would be stronger.
4. No HTTPS-only enforcement in production configuration; `RequireHttpsMetadata = false` remains.
5. CORS allowlist contains only localhost origins.
6. Rate limiting is per-process and IP-based; no distributed store or account lockout.
7. No audit log for authentication events beyond warning-level failure messages.
8. No database-level constraint prevents duplicate/overlapping active bookings (see concurrency document).
9. Code coverage NOT MEASURED; no coverage tool configured.
