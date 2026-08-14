# OrderFlow API

An operational order API built with .NET 10 and C# 14. It demonstrates the
kind of backend concerns that matter beyond basic CRUD: idempotent writes,
explicit workflow rules, optimistic concurrency, validation, observability
endpoints, automated tests and container delivery.

> **Portfolio engineering case study.** This project was created as a
> self-directed technical demonstration. It does not represent a client
> engagement or a production system.

## Product interface

[Ops Command Center](https://github.com/leo8190/ops-dashboard) is the Angular
client for this API. It lists and creates orders, demonstrates idempotent
retries, and exposes only the workflow actions allowed by the current state.
Run both sibling repositories locally for the complete full-stack case study.

## Why this project exists

Order creation is a common integration boundary. Networks retry, users
double-click, multiple workers race, and business states must still remain
valid. OrderFlow turns that small domain into a focused example of resilient
API design:

- Repeating a `POST` with the same `Idempotency-Key` and body returns the
  original order instead of creating a duplicate.
- Reusing that key with another body returns `409 Conflict`.
- State transitions enforce
  `Received → Processing → Completed`, with cancellation allowed only while
  an order is active.
- Version checks protect updates from lost-write races.
- Critical work is listed before lower-priority work.
- Errors use RFC 7807-compatible problem details.
- Browser clients can call the API from explicitly configured origins; create
  retries can also read the replay and correlation headers.

## Technical highlights

| Concern | Implementation |
| --- | --- |
| Runtime | .NET 10 LTS, C# 14, ASP.NET Core Minimal APIs |
| API contract | OpenAPI document at `/openapi/v1.json` |
| Reliability | Atomic idempotent creation and request fingerprints |
| Consistency | Domain state machine and optimistic version checks |
| Validation | Boundary and application-level validation |
| Operations | Liveness, readiness and correlation response headers |
| Testing | Domain unit tests and HTTP integration tests |
| Delivery | Multi-stage, non-root Docker image and GitHub Actions CI |

## Architecture

The code stays in one deployable project while keeping responsibilities
separate. That makes the design easy to navigate without introducing
ceremonial projects for a small service.

```mermaid
flowchart LR
    Client["API client"] --> Endpoints["HTTP endpoints<br/>contracts + problem details"]
    Endpoints --> Service["Application service<br/>validation + orchestration"]
    Service --> Domain["Order domain<br/>workflow invariants"]
    Service --> Port["IOrderRepository"]
    Port --> Memory["In-memory adapter<br/>atomic idempotency + versions"]
```

```text
src/OrderFlow.Api/
├── Application/     use cases and repository port
├── Contracts/       public request and response models
├── Domain/          order model and state transitions
├── Endpoints/       HTTP route definitions
├── Health/          machine-readable health responses
└── Infrastructure/  in-memory repository adapter

tests/OrderFlow.Api.Tests/
├── OrderDomainTests.cs
└── OrderApiTests.cs
```

The in-memory store is deliberate: it keeps the repository runnable without
external infrastructure while preserving a clear persistence boundary.
Replacing it with SQL Server, PostgreSQL or SQLite means implementing
`IOrderRepository`; the API and domain layers do not depend on the adapter.
Data resets whenever the process restarts.

## Cursor

This repository is ready for Cursor Cloud Agents and My Machines. `AGENTS.md` has the product rules. `.cursor/environment.json` restores the solution with the .NET 10 SDK image and starts the API on port 5099. The sibling [Ops Command Center](https://github.com/leo8190/ops-dashboard) is listed as a repository dependency so a Cloud Agent token can reach both repos. Do not add secrets to the environment file.

## Run locally

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```bash
dotnet restore OrderFlow.slnx
dotnet run --project src/OrderFlow.Api --urls http://localhost:5099
```

Then inspect:

- Service information: <http://localhost:5099/>
- OpenAPI: <http://localhost:5099/openapi/v1.json>
- Readiness: <http://localhost:5099/health/ready>

The ready-to-run request collection is
[`OrderFlow.Api.http`](src/OrderFlow.Api/OrderFlow.Api.http).

### Connect a browser frontend

The development configuration allows Angular's default origins,
`http://localhost:4200` and `http://127.0.0.1:4200`. Set deployment origins
through standard ASP.NET Core configuration, for example:

```bash
Cors__AllowedOrigins__0=https://operations.example.com \
dotnet run --project src/OrderFlow.Api --urls http://localhost:5099
```

Additional origins use increasing indexes (`__1`, `__2`, and so on). Origins
are explicit rather than wildcarded. The API exposes `Idempotency-Replayed`
and `X-Correlation-ID` so a browser UI can explain safe retries and trace
requests.

## Create and process an order

Create requests require an `Idempotency-Key` between 8 and 128 characters.

```bash
curl --request POST http://localhost:5099/api/v1/orders/ \
  --header 'Content-Type: application/json' \
  --header 'Idempotency-Key: demo-order-2026-0001' \
  --data '{
    "externalReference": "OPS-2026-0001",
    "customerName": "Northwind Traders",
    "description": "Prepare an expedited warehouse dispatch.",
    "priority": "Critical"
  }'
```

The response is `201 Created` and includes
`Idempotency-Replayed: false`. Send the exact request again and the API returns
the same order with `Idempotency-Replayed: true`.

That replay is the retry contract: clients retry `POST /api/v1/orders/` with
the same key and body. There is no separate retry endpoint and no duplicate
order is created.

```json
{
  "id": "9ef7ccba-ad42-4d13-932a-e5b925fa0d28",
  "externalReference": "OPS-2026-0001",
  "customerName": "Northwind Traders",
  "description": "Prepare an expedited warehouse dispatch.",
  "priority": "Critical",
  "status": "Received",
  "createdAt": "2026-07-31T12:00:00+00:00",
  "updatedAt": "2026-07-31T12:00:00+00:00",
  "completedAt": null,
  "cancellationReason": null,
  "version": 1
}
```

Start and complete the workflow:

```bash
curl --request POST \
  http://localhost:5099/api/v1/orders/9ef7ccba-ad42-4d13-932a-e5b925fa0d28/start

curl --request POST \
  http://localhost:5099/api/v1/orders/9ef7ccba-ad42-4d13-932a-e5b925fa0d28/complete
```

## Endpoints

| Method | Route | Purpose |
| --- | --- | --- |
| `POST` | `/api/v1/orders/` | Create or safely replay an order |
| `GET` | `/api/v1/orders/` | Filter and paginate the priority queue |
| `GET` | `/api/v1/orders/{id}` | Retrieve one order |
| `POST` | `/api/v1/orders/{id}/start` | Start processing |
| `POST` | `/api/v1/orders/{id}/complete` | Mark processing as complete |
| `POST` | `/api/v1/orders/{id}/cancel` | Cancel an active order with a reason |
| `GET` | `/health/live` | Process liveness |
| `GET` | `/health/ready` | Dependency readiness |

List filters:

```text
GET /api/v1/orders/?status=Received&priority=Critical&page=1&pageSize=20
```

`pageSize` accepts values from 1 to 100. Enums are serialized as readable
strings.

## Error contract

Validation, missing resources and conflicts use
`application/problem+json`. Every domain error carries a stable `code`, so
clients do not need to branch on human-readable messages.

```json
{
  "type": "urn:orderflow:problem:invalid_order_state",
  "title": "Order conflict",
  "status": 409,
  "detail": "Only processing orders can be completed; the current state is Received.",
  "code": "invalid_order_state"
}
```

Every response also contains `X-Correlation-ID`, backed by the current
distributed trace identifier.

## Tests

```bash
dotnet test OrderFlow.slnx --configuration Release
```

The test suite covers:

- valid and invalid domain transitions;
- same-key idempotency replay;
- conflicting reuse of an idempotency key;
- the full HTTP workflow;
- validation problem responses;
- liveness and readiness.

CI restores, builds with warnings treated as errors, runs the tests with code
coverage collection, and verifies that the container builds.

## Run with Docker

```bash
docker build --tag orderflow-api .
docker run --rm --publish 8080:8080 orderflow-api
```

To call that container from another deployed frontend, add its exact origin:

```bash
docker run --rm --publish 8080:8080 \
  --env Cors__AllowedOrigins__0=https://operations.example.com \
  orderflow-api
```

Open <http://localhost:8080/openapi/v1.json>.

The runtime image uses the official Alpine ASP.NET image and runs as the
non-root `app` user.

## Production evolution

The current scope is intentionally bounded. A production deployment would
add durable database-backed idempotency, authentication and authorization,
OpenTelemetry export, rate-limit policy, secret management, and contract/load
tests based on its actual traffic and service-level objectives.

## Author

Built by [Leonardo Apollonio](https://leonardo-apollonio-engineer.leon2845.chatgpt.site) —
[GitHub](https://github.com/leo8190).

Licensed under the [MIT License](LICENSE).
