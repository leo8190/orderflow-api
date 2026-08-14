# OrderFlow API — Cursor / agent notes

Public portfolio demo: a .NET 10 / C# 14 order API with idempotent writes, a visible state machine, optimistic concurrency, and health endpoints. Data lives in memory and resets when the process restarts.

This is an original demo by Leonardo Apollonio (`leo8190/orderflow-api`). It is not client work.

The Angular product client is [ops-dashboard](https://github.com/leo8190/ops-dashboard).

## Stack

- .NET 10 LTS, C# 14, ASP.NET Core Minimal APIs
- Tests in `tests/OrderFlow.Api.Tests`
- Docker multi-stage image (non-root)

## Commands

```bash
dotnet restore OrderFlow.slnx
dotnet run --project src/OrderFlow.Api --urls http://localhost:5099
dotnet test OrderFlow.slnx --configuration Release
```

Useful local URLs:

- http://localhost:5099/
- http://localhost:5099/openapi/v1.json
- http://localhost:5099/health/ready

## Boundaries

- Keep the in-memory `IOrderRepository` adapter. Do not add a database unless the task explicitly asks for one.
- Preserve idempotent `POST /api/v1/orders/` via `Idempotency-Key`.
- Preserve `Received → Processing → Completed` and cancellation only while active.
- CORS origins must stay explicit. Do not use wildcards.
- Do not add authentication, secret stores, or telemetry exporters unless asked.
- Do not commit secrets, connection strings, or API keys.

## Sibling frontend

```bash
cd ../ops-dashboard
npm ci
npm start
```
