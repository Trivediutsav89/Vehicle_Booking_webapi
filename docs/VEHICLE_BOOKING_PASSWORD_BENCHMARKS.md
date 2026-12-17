# Vehicle Booking System — Password Hashing Benchmarks

**Date:** 2026-12-17. **Scope:** local development machine only. No production hardware claim.

---

## 1. Methodology

- Benchmark implemented as an NUnit test in `Backend.Tests/PasswordBenchmarkTests.cs` (category `Benchmark`), using `System.Diagnostics.Stopwatch`. No benchmarking package was added.
- 3 warm-up iterations per operation, then **12 measured samples** per operation.
- Operations measured: PBKDF2 hash generation at 600,000 iterations; verification of legacy SHA-256; verification of existing 100,000-iteration PBKDF2; verification of 600,000-iteration PBKDF2.
- No passwords, salts or hashes are printed. Test strings are fixed local-only placeholders.
- Command: `dotnet test Backend.Tests/Vehicle_Booking.Tests.csproj --filter FullyQualifiedName~PasswordBenchmarkTests --logger "console;verbosity=normal"`.
- Raw output: `docs/password-benchmark-output.txt`.

**Environment:** .NET SDK 10.0.400 building `net8.0`, Debug configuration, local Windows laptop; `PBKDF2-HMAC-SHA256` via `Rfc2898DeriveBytes.Pbkdf2`; 16-byte random salt, 32-byte derived key.

---

## 2. Results (milliseconds)

| Operation | Samples | Min | Median | Average | Max |
|---|---:|---:|---:|---:|---:|
| Hash generation, 600,000 iterations | 12 | 76.75 | 89.34 | 90.23 | 104.56 |
| Verify legacy SHA-256 | 12 | 0.00 | 0.00 | 0.01 | 0.10 |
| Verify PBKDF2, 100,000 iterations | 12 | 11.34 | 11.89 | 12.27 | 17.01 |
| Verify PBKDF2, 600,000 iterations | 12 | 70.09 | 78.86 | 79.36 | 94.80 |

Raw lines:
```text
BENCH hash_generation_600k samples=12 min=76.75ms median=89.34ms avg=90.23ms max=104.56ms
BENCH verify_legacy_sha256 samples=12 min=0.00ms median=0.00ms avg=0.01ms max=0.10ms
BENCH verify_pbkdf2_100k samples=12 min=11.34ms median=11.89ms avg=12.27ms max=17.01ms
BENCH verify_pbkdf2_600k samples=12 min=70.09ms median=78.86ms avg=79.36ms max=94.80ms
```

**Repeatability:** the same benchmark executed as part of the final 41-test run produced different but comparable values (hash generation median 70.96 ms, 100k verification median 11.45 ms, 600k verification median 68.89 ms), confirming run-to-run variance. Both runs used the same machine and methodology; neither represents production hardware.

---

## 3. Chosen work factor and justification

**Target: 600,000 iterations** — the current OWASP recommendation for PBKDF2-HMAC-SHA256. New hashes and successful-login upgrades use this value. The stored format is self-describing (`$pbkdf2-sha256$<iterations>$<salt>$<key>`), so 600,000 requires no schema change and older 100,000-iteration hashes remain verifiable.

**Trade-off:** verification costs ~79 ms median locally versus ~12 ms at 100,000 (≈6.6× slower). This is acceptable for interactive login on this machine, but it is a local development measurement only. Production hardware, concurrent login volume and rate-limit configuration must be evaluated separately. No weaker target was chosen silently.

---

## 4. Limitations

- 12 samples per operation; no confidence intervals; JIT/GC/system load influence results.
- Debug build, single local machine, no production-like concurrency.
- Benchmark excludes HTTP/serialization/database time — it measures cryptographic cost only.
- P99 is not reported because the sample size does not support a stable tail estimate.
