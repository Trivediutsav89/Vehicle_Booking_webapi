---
name: Bug report
about: Report reproducible API or frontend behavior (redact tokens and connection strings)
title: "bug: "
labels: bug
assignees: ''
---

## Summary
A concise description of the problem.

## Steps to reproduce
1. Start the local backend/frontend against an isolated database (never production).
2. Call endpoint / perform UI action:
3. ...

## Expected behavior
Expected HTTP status, response shape, or UI result.

## Actual behavior
Actual result with redacted logs. Remove JWTs, passwords, emails, and connection strings.

## Environment
- .NET SDK / Node version:
- SQL Server version (local/isolated):
- Branch / commit:

## Checks already run
- [ ] `dotnet build Backend\Vehicle_Booking.csproj`
- [ ] `dotnet test` (unit only / with isolated `vehicle_booking_security_test`)
- [ ] `npm run lint` (frontend)

> Do NOT include `JwtSettings__SecretKey`, connection strings, tokens, or personal data. Report security vulnerabilities privately.
