---
name: Feature request
about: Suggest an API, database, security, or frontend improvement
title: "feat: "
labels: enhancement
assignees: ''
---

## Problem
What fleet administration or engineering problem does this solve?

## Proposed change
Describe affected controllers/DTOs/services, SQL schema, or frontend pages.

## Transaction & security implications
- Does it affect booking overlap checks or `sp_getapplock` ownership?
- Does it affect JWT claims, role/ownership checks, or password hashing?
- Does it require a SQL schema/script change or a new environment variable? (No real values in the issue.)

## Verification plan
Which NUnit unit/integration tests (isolated SQL Server/Kestrel) and frontend checks would prove the change?

## Alternatives considered
Other approaches and trade-offs.
