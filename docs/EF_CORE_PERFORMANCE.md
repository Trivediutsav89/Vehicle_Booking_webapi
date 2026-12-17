# Vehicle Booking System — EF Core Performance

**All figures are local development benchmark results, not production guarantees.** Source: `VEHICLE_BOOKING_PERFORMANCE_BENCHMARKS.md`.

## Original query problems

- Read endpoints tracked every returned entity.
- Booking and payment queries used `Include`/`ThenInclude` for navigations marked `[JsonIgnore]` — the joins ran but the related data was never serialized.
- Payment detail loaded Booking, User and Vehicle just to read `Booking.UserId` for ownership.
- All list endpoints returned whole tables with no pagination.
- Global search fetched all five collections and filtered client-side.

## Implemented changes

| Change | Files | Reason |
|---|---|---|
| `AsNoTracking()` on read paths (14 usages) | Vehicle, Driver, User, Booking, Payment controllers and AuthService | Read-only responses do not need change tracking |
| Removed unused `Include` chains | `BookingController`, `PaymentController` | Navigations were `[JsonIgnore]` and never serialized |
| Scalar owner-id projection | `PaymentController.GetPaymentById` | Preserves 403 ownership without materializing Booking/User/Vehicle |
| Explicit `Select` projections | `UserController` | Loads only response fields and prevents hash exposure |

Two `Include` calls remain in payment update/delete where the `Booking` navigation is needed for the ownership check.

## SQL logical reads

Measured with `SET STATISTICS IO ON` on SQL Server 2022 Express using read-only queries:

| Query shape | Tables / logical reads | Total |
|---|---|---:|
| Booking listing **with** unused joins | Payments 21 + Bookings 2 | 23 |
| Booking listing **without** joins | Bookings 2 | 2 |

**Reduction: 23 → 2, or 91.3%.** Estimated plans (`SHOWPLAN_ALL`) showed `Clustered Index Scan` on `Vehicles` for filtering and `Nested Loops` with clustered scans on `Bookings`/`Payments` for the join shape. No index was added to the existing database; recommended indexes are in `VEHICLE_BOOKING_RECOMMENDED_INDEXES.sql`.

## Benchmark methodology

- Dependency-free Node harness (`docs/benchmark.mjs`) signs a short-lived local test JWT internally; no credentials in output.
- Baseline built from `git archive HEAD`; optimized build from the working tree; processes on separate ports.
- Three interleaved A/B trials; five warm-up requests per endpoint; **300 measured requests per endpoint per trial at concurrency 5**.
- Published figures are medians across trials; a noisy single 500-request run is retained as raw evidence but not used for reporting.

## Local benchmark results

| Endpoint | Average latency reduction | P95 reduction | Throughput change |
|---|---:|---:|---:|
| Vehicle listing | 59.3% | 47.3% | +59.1% RPS |
| Booking listing | 64.9% | 47.0% | +64.8% RPS |
| Payment listing | 71.4% | 61.2% | +71.3% RPS |

JSON response byte counts were identical before and after for auth/me (119), vehicle list (2,041), booking list (1,707) and payment list (1,128) — no API contract change.

## Limitations

- Small dataset (12 users, 9 vehicles, 10 bookings); index benefits are structural rather than large absolute SQL timings.
- Two separate local processes and host load contribute variance; interleaving and medians mitigate but do not eliminate it.
- Debug build, one machine; not representative of production hardware or concurrency.
- P99 was not published; 300 samples per trial is a thin tail sample.
- No new performance claim is made without a new benchmark.
