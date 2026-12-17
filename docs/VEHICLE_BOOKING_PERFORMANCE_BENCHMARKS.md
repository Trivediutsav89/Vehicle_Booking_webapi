# Vehicle Booking System — Performance Benchmarks (Local Only)

**Purpose:** reproducible, evidence-driven before/after measurements for the local development application. **No deployment, no external service, no database writes, no credentials in output.**

---

## 1. Benchmark Environment

| Item | Value |
|---|---|
| Machine | Local Windows 11 laptop |
| OS build | Windows 10 Home Single Language 10.0 (build 26300) per SQL Server banner |
| .NET SDK | 10.0.400, building `net8.0` target |
| Node.js | v26.13.1; npm 11.20.0 |
| SQL Server | Microsoft SQL Server 2022 (RTM) 16.0.1000.6, Express Edition (64-bit) |
| Database | `vehicle_booking` on `localhost\SQLEXPRESS` (existing, not modified) |
| Row counts (read-only) | Users 12, Vehicles 9, Drivers 8, Bookings 10, Payments 11 |
| Baseline process | port 5016, built from `git archive HEAD Backend` in `%TEMP%\opencode\vehicle-booking-baseline` |
| Optimized process | port 5015, working tree `E:\sem_5\project\Vehicle_Booking` |
| Benchmark client | `docs/benchmark.mjs`, Node built-in `http`, `crypto`, `fs` only |
| k6 / Lighthouse | Not installed; not installed during this work |

The connection string was supplied **per process** through `ConnectionStrings__DefaultConnection` as an environment variable. No configuration file was edited and the value is not reproduced in this document.

---

## 2. Methodology

1. A short-lived JWT is generated inside the Node process using the locally configured JWT settings; the token and secret are never printed.
2. Five warm-up requests per endpoint are discarded.
3. Each trial issues 300 measured GET requests per endpoint at concurrency 5.
4. Baseline (port 5016) and optimized (port 5015) processes are run alternately for three trials each, so system load trends affect both variants.
5. Per-endpoint statistics: min, median, average, p90, p95, p99, max, requests/second, status-code distribution, average response bytes.
6. Published comparison uses the **median across the three trials** for each metric.
7. No write endpoints were exercised. No records were inserted, updated or deleted.

**Endpoints measured:** `/api/auth/me`, `/api/vehicle`, `/api/vehicle/1`, `/api/vehicle/filter?type=SUV&isAvailable=true&minCapacity=5`, `/api/driver`, `/api/booking`, `/api/payment`, `/api/user`.

---

## 3. Commands Used

```powershell
# Build both variants
dotnet build Backend/Vehicle_Booking.csproj --nologo -v:minimal
$tmp='C:\Users\utsav\AppData\Local\Temp\opencode\vehicle-booking-baseline'
git archive HEAD Backend -o "$tmp\baseline.tar"
tar -xf "$tmp\baseline.tar" -C $tmp
dotnet build "$tmp\Backend\Vehicle_Booking.csproj" --nologo -v:minimal

# Start each process with a per-process connection-string override
$env:ConnectionStrings__DefaultConnection = '<local SQLEXPRESS connection string>'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://127.0.0.1:5015'   # 5016 for the baseline copy
dotnet run --project Backend/Vehicle_Booking.csproj --no-build --no-launch-profile

# Benchmarks
$env:BENCH_PORT='5016'; node docs/benchmark.mjs baseline-t1 300 5
$env:BENCH_PORT='5015'; node docs/benchmark.mjs after-t1 300 5

# Median comparison
node docs/compare-benchmarks.mjs

# SQL diagnostics (read-only)
sqlcmd -S "localhost\SQLEXPRESS" -E -d vehicle_booking -i docs/sql-measure.sql -W > docs/sql-baseline.txt
sqlcmd -S "localhost\SQLEXPRESS" -E -d vehicle_booking -i docs/sql-after.sql   -W > docs/sql-after.txt
sqlcmd -S "localhost\SQLEXPRESS" -E -d vehicle_booking -i docs/sql-plan-all.sql -W > docs/sql-plan-all.txt

# Functional verification (read-only)
node docs/verify-api.mjs

# Build / test
dotnet build Backend/Vehicle_Booking.csproj
dotnet test  Backend/Vehicle_Booking.csproj
npm run build      # in vehicle-booking-frontend
npm run lint       # in vehicle-booking-frontend
```

Raw outputs are in `docs/benchmark-*.json`, `docs/sql-*.txt`, `docs/dotnet-test.txt`.

---

## 4. Initial Single-Run Baseline (500 requests, concurrency 10)

Retained as raw evidence of run-to-run variance; **not** used for published comparisons.

| Endpoint | avg ms | median ms | p90 ms | p95 ms | p99 ms | min ms | max ms | RPS | Status |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| auth/me | 1.48 | — | — | 2.57 | — | — | — | 6586.9 | 200×500 |
| vehicle/list | 9.47 | — | — | 11.44 | — | — | — | 1046.6 | 200×500 |
| vehicle/detail | 3.75 | — | — | 5.45 | — | — | — | 2621.6 | 200×500 |
| vehicle/filter | 4.41 | — | — | 7.88 | — | — | — | 2230.3 | 200×500 |
| driver/list | 12.55 | — | — | 5.58 | — | — | — | 794.1 | 200×500 |
| booking/list | 4.97 | — | — | 6.32 | — | — | — | 1926.7 | 200×500 |
| payment/list | 7.05 | — | — | 11.94 | — | — | — | 1403.6 | 200×500 |
| user/list | 3.13 | — | — | 4.38 | — | — | — | 3137.3 | 200×500 |

`—` means the value exists in the raw JSON but is not reproduced here. The driver/list average exceeding its p95 demonstrates why single runs were rejected for reporting.

---

## 5. Interleaved A/B Trials (300 requests, concurrency 5)

### Trial 1 — baseline

| Endpoint | avg ms | p95 ms | RPS |
|---|---:|---:|---:|
| auth/me | 1.01 | 1.93 | 4803.6 |
| vehicle/list | 3.91 | 5.83 | 1266.0 |
| vehicle/detail | 3.53 | 4.30 | 1406.1 |
| vehicle/filter | 3.84 | 6.01 | 1295.7 |
| driver/list | 3.34 | 4.30 | 1482.9 |
| booking/list | 4.65 | 5.79 | 1069.0 |
| payment/list | 5.42 | 6.91 | 914.1 |
| user/list | 2.69 | 3.73 | 1849.3 |

### Trial 1 — optimized

| Endpoint | avg ms | p95 ms | RPS |
|---|---:|---:|---:|
| auth/me | 1.22 | 2.10 | 3964.1 |
| vehicle/list | 4.26 | 6.07 | 1164.4 |
| vehicle/detail | 3.68 | 4.88 | 1340.0 |
| vehicle/filter | 10.07 | 7.42 | 495.4 |
| driver/list | 3.13 | 4.57 | 1569.1 |
| booking/list | 4.15 | 6.00 | 1179.3 |
| payment/list | 4.32 | 4.48 | 1142.3 |
| user/list | 2.79 | 3.89 | 1774.6 |

### Trial 2 — baseline

| Endpoint | avg ms | p95 ms | RPS |
|---|---:|---:|---:|
| auth/me | 1.19 | 2.21 | 4079.7 |
| vehicle/list | 4.03 | 5.84 | 1221.6 |
| vehicle/detail | 3.29 | 5.67 | 1507.7 |
| vehicle/filter | 3.11 | 4.25 | 1593.8 |
| driver/list | 2.68 | 4.32 | 1851.5 |
| booking/list | 4.62 | 5.86 | 1075.6 |
| payment/list | 5.54 | 7.42 | 895.1 |
| user/list | 2.13 | 3.39 | 2330.8 |

### Trial 2 — optimized

| Endpoint | avg ms | p95 ms | RPS |
|---|---:|---:|---:|
| auth/me | 0.61 | 1.48 | 7872.1 |
| vehicle/list | 1.59 | 3.07 | 3093.1 |
| vehicle/detail | 1.75 | 3.09 | 2825.7 |
| vehicle/filter | 2.17 | 4.78 | 2282.2 |
| driver/list | 1.56 | 2.61 | 3155.9 |
| booking/list | 1.62 | 3.07 | 3052.1 |
| payment/list | 1.55 | 2.68 | 3185.0 |
| user/list | 1.64 | 2.73 | 3014.7 |

### Trial 3 — baseline

| Endpoint | avg ms | p95 ms | RPS |
|---|---:|---:|---:|
| auth/me | 0.71 | 1.45 | 6810.5 |
| vehicle/list | 1.81 | 3.44 | 2719.5 |
| vehicle/detail | 2.14 | 3.44 | 2314.7 |
| vehicle/filter | 2.36 | 4.71 | 2101.6 |
| driver/list | 1.89 | 3.21 | 2598.5 |
| booking/list | 3.19 | 4.79 | 1542.9 |
| payment/list | 3.71 | 5.14 | 1332.2 |
| user/list | 1.45 | 2.87 | 3396.2 |

### Trial 3 — optimized

| Endpoint | avg ms | p95 ms | RPS |
|---|---:|---:|---:|
| auth/me | 0.79 | 1.30 | 6136.8 |
| vehicle/list | 1.41 | 2.63 | 3484.6 |
| vehicle/detail | 2.00 | 3.94 | 2472.1 |
| vehicle/filter | 1.54 | 3.10 | 3202.5 |
| driver/list | 1.29 | 2.38 | 3830.3 |
| booking/list | 1.35 | 2.44 | 3642.9 |
| payment/list | 1.16 | 2.03 | 4242.4 |
| user/list | 1.32 | 2.49 | 3754.6 |

**Interpretation:** trial-to-trial variance is large (both variants improved from trial 1 to trial 3), which is why medians across interleaved trials are published. One endpoint (`vehicle/filter` p95) shows a small negative delta (-1.49%); it is reported as-is.

---

## 6. Median Comparison (published result)

| Endpoint | Base avg | Opt avg | Avg Δ | Base p95 | Opt p95 | p95 Δ | Base RPS | Opt RPS | RPS Δ |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| auth/me | 1.01 | 0.79 | +21.78% | 1.93 | 1.48 | +23.32% | 4803.6 | 6136.8 | +21.72% |
| vehicle/list | 3.91 | 1.59 | +59.34% | 5.83 | 3.07 | +47.34% | 1266.0 | 3093.1 | +59.07% |
| vehicle/detail | 3.29 | 2.00 | +39.21% | 4.30 | 3.94 | +8.37% | 1507.7 | 2472.1 | +39.01% |
| vehicle/filter | 3.11 | 2.17 | +30.23% | 4.71 | 4.78 | -1.49% | 1593.8 | 2282.2 | +30.16% |
| driver/list | 2.68 | 1.56 | +41.79% | 4.30 | 2.61 | +39.30% | 1851.5 | 3155.9 | +41.33% |
| booking/list | 4.62 | 1.62 | +64.94% | 5.79 | 3.07 | +46.98% | 1075.6 | 3052.1 | +64.76% |
| payment/list | 5.42 | 1.55 | +71.40% | 6.91 | 2.68 | +61.22% | 914.1 | 3185.0 | +71.30% |
| user/list | 2.13 | 1.64 | +23.00% | 3.39 | 2.73 | +19.47% | 2330.8 | 3014.7 | +22.69% |

Calculation: `(baseline - optimized) / baseline × 100` for latencies; `(optimized - baseline) / baseline × 100` for RPS. Source: `docs/benchmark-comparison.json`.

---

## 7. SQL Server Measurements

`STATISTICS IO/TIME` output (`docs/sql-baseline.txt`, `docs/sql-after.txt`):

| Query | Table | Scan count | Logical reads | Physical reads | Elapsed |
|---|---|---:|---:|---:|---:|
| Vehicle list | Vehicles | 1 | 2 | 0 | 0 ms |
| Vehicle detail (PK) | Vehicles | 0 | 2 | 0 | 0 ms |
| Vehicle filter | Vehicles | 1 | 2 | 0 | 0 ms |
| Bookings **with** unused joins | Payments | 1 | 21 | 0 | 0 ms |
|  | Bookings | 1 | 2 | 0 |  |
| Bookings **without** joins | Bookings | 1 | 2 | 0 | 0 ms |
| Payments with booking navigation | Payments | 1 | 2 | 0 | 0 ms |
| Payment ownership projection | Payments + Bookings | 0 | 2 + 2 | 0 | 0 ms |

Derived result: booking-listing query shape logical reads **23 → 2**, a **91.3%** reduction.

Estimated plan (`docs/sql-plan-all.txt`):
- Vehicle filter: `Clustered Index Scan` on `PK__Vehicles__...` with residual predicates for `Type`, `IsAvailable`, `Capacity`.
- Join query: `Nested Loops` (left outer join) with `Clustered Index Scan` on `Bookings` and `Clustered Index Scan` on `Payments` (estimated 10 executions).
- No `Table Scan`, no `Index Seek`; no FK supporting indexes exist.

No DDL was executed. No index was added to the existing database.

---

## 8. Functional Verification Output

`node docs/verify-api.mjs` produced:

```text
PASS  public endpoint without token: expected 200, got 200
PASS  protected endpoint without token: expected 401, got 401
PASS  protected endpoint with User token: expected 200, got 200
PASS  admin endpoint with Admin token: expected 200, got 200
PASS  admin endpoint with User token: expected 403, got 403
PASS  user endpoint with User token: expected 200, got 200
PASS  user list with Admin token: expected 200, got 200
PASS  user list with User token: expected 403, got 403
PASS  own booking with User token: expected 200, got 200
PASS  other user's booking with User token: expected 403, got 403
PASS  own payment with User token: expected 200, got 200
PASS  other user's profile with User token: expected 403, got 403
PASS  vehicle list with User token: expected 200, got 200
Verification: 13/13 checks passed
```

Response byte medians (baseline → optimized): auth/me 119 → 119; vehicle/list 2041 → 2041; booking/list 1707 → 1707; payment/list 1128 → 1128.

Build: baseline 8 warnings / 0 errors; optimized 4 warnings / 0 errors. `dotnet test`: exit 0, no tests discovered. Frontend build/lint: failed before and after, unchanged by this work.

---

## 9. Limitations

- Two separate local processes were compared; JIT, GC and host load are uncontrolled variables. Interleaving and medians mitigate but do not remove them.
- Dataset is tiny (9 vehicles, 10 bookings); index and join improvements are structural, not large absolute SQL timings.
- P99 is present in raw JSON but not published; 300 samples per trial is a thin basis for a stable tail metric.
- No write endpoint was benchmarked or functionally exercised, so the new 409 overlap path is source-verified only.
- EF command counts are from source inspection (one `SaveChangesAsync`/async query per action); no diagnostic interceptor was enabled.
- No browser/Lighthouse measurements; no frontend changes were made.
- No coverage measurement; no test project exists.
- Benchmark artifacts contain no tokens, passwords, connection strings or production data; only record counts and aggregate timings are reported.

---

## 10. Reproducibility Checklist

1. Use the existing local clone and an existing SQL Server instance with the same schema.
2. Supply the connection string via environment variable only; never edit `appsettings.json`.
3. Build HEAD copy from `git archive HEAD Backend` for the baseline; build the working tree for optimized.
4. Run both with distinct `ASPNETCORE_URLS` ports and `--no-build --no-launch-profile`.
5. Run `node docs/benchmark.mjs <label> 300 5` with `BENCH_PORT` set to each port, three interleaved trials.
6. Run `node docs/compare-benchmarks.mjs`.
7. Run `node docs/verify-api.mjs` against the optimized process.
8. Stop both local processes when finished. No deployment step exists or is required.
