# OrderFlow API

Operational order API built with .NET 10 and C# 14. This repository is the Cursor home for the backend. It is a self-directed portfolio case study, not a client engagement or a production system.

The Angular product client lives in [ops-dashboard](https://github.com/leo8190/ops-dashboard).

Cloud Agent env: `.cursor/environment.json` (`.NET 10` image, API on port 5099). Do not put secrets in that file. The sibling dashboard is listed as a repository dependency.

## Commands

Requires the .NET 10 SDK.

```bash
dotnet restore OrderFlow.slnx
dotnet run --project src/OrderFlow.Api --urls http://localhost:5099
dotnet test OrderFlow.slnx --configuration Release
```

Useful local URLs after the API starts:

- Service information: `http://localhost:5099/`
- OpenAPI: `http://localhost:5099/openapi/v1.json`
- Readiness: `http://localhost:5099/health/ready`

## Product rules

- Repeating `POST /api/v1/orders/` with the same `Idempotency-Key` and body returns the original order.
- Reusing that key with a different body returns `409 Conflict`.
- Allowed states are `Received → Processing → Completed`, plus cancellation while the order is active.
- Version checks protect updates from lost-write races.
- Errors use RFC 7807-compatible problem details with a stable `code`.
- The in-memory repository is intentional. Data resets when the process restarts.

## Constraints

- Do not add authentication, durable persistence, or secret management unless the task explicitly expands production scope.
- Do not commit `.env*` files, tokens, or secrets.
- Keep CORS origins explicit. Do not switch to a wildcard policy.
- Prefer implementing `IOrderRepository` if persistence changes; do not leak storage details into the domain.
