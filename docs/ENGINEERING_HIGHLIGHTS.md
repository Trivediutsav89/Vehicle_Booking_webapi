# Vehicle Booking System — Engineering Highlights & Verified Evidence

**Verification date:** 2026-12-29 (local / isolated SQL Server Express and Kestrel only).
**Boundary:** All numbers below are **local verification results**. No staging or production deployment was performed; the React admin UI does not yet send Bearer tokens.

---

## 1. Headline achievements

| # | Achievement | Verified result | Evidence |
|---|---|---|---|
| 1 | Comprehensive automated backend testing | **54/54 NUnit tests passing**: 33 unit + **21 SQL Server / Kestrel HTTP integration tests** (up from 41/41 = 32 + 9) | `engineering-audit/05`, `13` |
| 2 | Closed self-service privilege escalation | Restricted `SelfUpdateUserDto` (`PUT /api/User/me`, server-derived identity) + `[Authorize(Roles="Admin")]` on `PUT /api/User/{id}`; **6 HTTP integration tests** cover role/deactivation/other-user denial and authorized admin updates | `engineering-audit/13` §2, `07` |
| 3 | Transaction-safe booking creation **and updates** | `sp_getapplock` per vehicle (sorted original + target vehicle on update), overlap check excluding `BookingId != id`, `await using` rollback; **12 EF/live-HTTP concurrency tests** prove simultaneous conflicts yield **one 200 + one 409, 1 active overlap**; FK-failure rollback verified | `engineering-audit/13` §3, `05` |
| 4 | Password storage migration | Versioned `$pbkdf2-sha256$` (600,000 iterations, 16-byte salt, 32-byte key, fixed-time compare) replacing unsalted SHA-256; race-safe conditional SQL `UPDATE ... WHERE PasswordHash = @old`; 12 hasher + 3 migration integration tests; measured cost **143 ms hash / 139.10 ms verify** median (Phase 2 run) | `engineering-audit/02`, `05`, `13` |
| 5 | Fail-fast JWT configuration & auth hardening | `JwtConfiguration.Validate` rejects missing/<32-byte secret/invalid expiry at startup; HS256 issuer/audience/signature/lifetime with `ClockSkew=0`; rate limiter (5/min per connection IP) on login/register; explicit `UserResponseDto` redaction tested | `engineering-audit/02`, `07` |
| 6 | Dependency hygiene | **0 vulnerable NuGet packages** (direct + transitive, `dotnet list package --vulnerable --include-transitive`); no packages upgraded during remediation | `engineering-audit/04`, `05` |
| 7 | EF Core read-path optimization | Removed unused navigation joins, no-tracking reads, scalar ownership lookups; prior local microbenchmark (3 trials × 300 GET @ conc 5): list endpoints avg **3.91–5.42 ms → 1.55–1.64 ms** | `README.md` §11, `VEHICLE_BOOKING_PERFORMANCE_BENCHMARKS.md` |

---

## 2. Test suite breakdown (54 tests)

| Suite | Tests | Area |
|---|---:|---|
| `PasswordHasherTests.cs` | 12 | PBKDF2 format, unique salts, legacy verify, malformed hash, upgrade detection |
| `BookingValidatorTests.cs` | 6 | Future start, end > start, status enum, positive IDs |
| `EndpointSecurityMetadataTests.cs` | 6 | Rate-limit policy, resource authorization, admin role attributes, restricted self-update DTO |
| `JwtConfigurationTests.cs` | 4 | Valid config, missing secret, short secret, invalid expiry |
| `SensitiveDataTests.cs` | 4 | No `PasswordHash` in DTOs, responses, lists |
| `PasswordBenchmarkTests.cs` | 1 | Work-factor cost measurement |
| *Subtotal unit* | **33** | |
| `LegacyPasswordMigrationTests.cs` | 3 | SQL Server SHA-256/100k upgrade, concurrent login safety |
| `BookingConcurrencyTests.cs` | 3 | Concurrent overlapping create, non-overlap, different vehicles |
| `HttpConcurrencyTests.cs` | 3 | Live Kestrel HTTP create concurrency (200/409, 1 overlap) |
| `UserUpdateAuthorizationTests.cs` | 6 | HTTP self-update, role/deactivation blocking, other-user 403, admin update |
| `BookingUpdateSecurityTests.cs` | 6 | HTTP valid update, overlap 409, unchanged dates, occupied target vehicle, concurrent conflicting updates, FK rollback |
| *Subtotal integration* | **21** | all guarded by `vehicle_booking_security_test` DB-name check |

**Command:** `dotnet test` with `VEHICLE_BOOKING_TEST_CONNECTION` set to the isolated database → **54/54 passed**; without the env var → 33 passed, 21 skipped by `Assert.Ignore` (deliberate safety rail).

---

## 3. Verification boundaries & remaining risks
- **Locally verified:** backend build (0 errors, 4 pre-existing `CS8602` nullable warnings in `PaymentController.cs`), 54/54 tests on isolated SQL Server Express + Kestrel, 0 vulnerable NuGet packages, frontend lint/build (JS 339.87 kB / gzip 100.98 kB).
- **Not verified:** staging/production deployment, sustained load testing, DAST/penetration tests.
- **Open limitations:** React frontend has **no login flow or Bearer token wiring** and carries 1 critical / 3 high / 1 moderate production npm advisories; no refresh-token persistence/rotation; in-memory per-IP rate limiter (not distributed); no DB-level overlap constraint or EF migrations; no pagination; `TestController` diagnostic endpoints; no security-headers middleware; password minimum length 6; `AuthController.ChangePassword`/`GetCurrentUser` rely on claim checks without `[Authorize]`.

See [ARCHITECTURE.md](ARCHITECTURE.md) for 6 Mermaid diagrams and [LOCAL_DEVELOPMENT.md](LOCAL_DEVELOPMENT.md) for setup and API examples.
