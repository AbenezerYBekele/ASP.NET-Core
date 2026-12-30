# TaskFlow API

[![CI](https://github.com/AbenezerYBekele/ASP.NET-Core/actions/workflows/ci.yml/badge.svg)](https://github.com/AbenezerYBekele/ASP.NET-Core/actions/workflows/ci.yml)

A REST API for managing projects and tasks, built with **ASP.NET Core 10**. Users register, sign in with bearer tokens, and manage their own projects and tasks: filtering, search, sorting, paging, due dates and progress summaries. No user can see or change another user's data.

**Stack:** C# 14 · ASP.NET Core 10 (controllers) · EF Core 10 + SQLite · ASP.NET Core Identity · OpenAPI + Swagger UI · xUnit + `WebApplicationFactory` · Docker · GitHub Actions

## Features

- **Authentication** with ASP.NET Core Identity: register, log in, refresh tokens. Accounts lock for 5 minutes after 5 failed logins.
- **Per-user data isolation.** Every query is filtered by the user id from the validated token.
- **Projects**: CRUD, case-insensitive unique names per user (`409 Conflict` on a duplicate), search and paging, and a summary endpoint with counts by status, overdue tasks and completion rate.
- **Tasks**: CRUD plus a status endpoint. Filter by status, priority and overdue; search title and description; sort by created date, due date, priority or title; page through the results.
- **Validation** on every input, with errors returned as [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457) problem details that name the bad field.
- **Rate limiting**: per user on the API and per IP on login and registration, with `429` and a `Retry-After` header.
- **Health check** at `/health` that also checks the database.
- **OpenAPI document and Swagger UI** in Development, including an Authorize button for bearer tokens.

## Quick start

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```bash
git clone https://github.com/AbenezerYBekele/ASP.NET-Core.git
cd ASP.NET-Core
dotnet run --project src/TaskFlow.Api
```

The API listens on `http://localhost:5286`. It creates the SQLite database (`taskflow.db`) and applies migrations on startup.

- Swagger UI: http://localhost:5286/swagger
- OpenAPI document: http://localhost:5286/openapi/v1.json
- Ready-made requests: [`src/TaskFlow.Api/TaskFlow.Api.http`](src/TaskFlow.Api/TaskFlow.Api.http) (VS Code REST Client, Visual Studio or Rider)

### With Docker

```bash
docker build -t taskflow-api .
docker run -p 8080:8080 -v taskflow-data:/app/data taskflow-api
```

The container runs as a non-root user. The database and the token-encryption keys are stored in the `taskflow-data` volume, so data and sign-ins survive restarts. Swagger UI is only served in Development; add `-e ASPNETCORE_ENVIRONMENT=Development` to see it.

### Behind a reverse proxy

The login limit counts requests per client IP, so the API must know which proxies to believe about the client's address. A proxy on the same machine is trusted by default. List any other proxy by address or CIDR range:

```bash
docker run -p 8080:8080 -v taskflow-data:/app/data \
  -e ForwardedHeaders__KnownProxies__0=10.0.0.5 \
  -e ForwardedHeaders__KnownNetworks__0=172.16.0.0/12 \
  taskflow-api
```

If your proxy is not listed, its `X-Forwarded-For` header is ignored and all of its users share one login limit. Only list proxies you control: a trusted address can claim to be any client.

### Try it with curl

```bash
curl -X POST localhost:5286/api/auth/register -H "Content-Type: application/json" \
  -d '{"email":"ana@example.com","password":"Passw0rd!"}'

TOKEN=$(curl -s -X POST localhost:5286/api/auth/login -H "Content-Type: application/json" \
  -d '{"email":"ana@example.com","password":"Passw0rd!"}' | jq -r .accessToken)

curl -X POST localhost:5286/api/projects -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"name":"Website relaunch"}'

curl "localhost:5286/api/projects/1/tasks?status=Todo&sort=dueDate" -H "Authorization: Bearer $TOKEN"
```

## Endpoints

All `/api/projects` endpoints need `Authorization: Bearer <accessToken>`.

| Method | Path | Description |
|---|---|---|
| `POST` | `/api/auth/register` | Create an account |
| `POST` | `/api/auth/login` | Get an access token (1 hour) and a refresh token |
| `POST` | `/api/auth/refresh` | Exchange a refresh token for a new access token |
| `GET` | `/api/projects` | Your projects, by name. `search`, `page`, `pageSize` |
| `POST` | `/api/projects` | Create a project `{ name, description? }` |
| `GET` | `/api/projects/{id}` | One project, with its task count |
| `PUT` | `/api/projects/{id}` | Replace name and description |
| `DELETE` | `/api/projects/{id}` | Delete the project and its tasks |
| `GET` | `/api/projects/{id}/summary` | `{ total, todo, inProgress, done, overdue, completionRate }` |
| `GET` | `/api/projects/{id}/tasks` | Tasks. `status`, `priority`, `overdue`, `search`, `sort`, `page`, `pageSize` |
| `POST` | `/api/projects/{id}/tasks` | Create `{ title, description?, status?, priority?, dueDate? }` |
| `GET` | `/api/projects/{id}/tasks/{taskId}` | One task |
| `PUT` | `/api/projects/{id}/tasks/{taskId}` | Replace every field of a task |
| `PATCH` | `/api/projects/{id}/tasks/{taskId}/status` | Change only the status `{ status }` |
| `DELETE` | `/api/projects/{id}/tasks/{taskId}` | Delete a task |
| `GET` | `/health` | Health check (no auth) |

`status` is `Todo`, `InProgress` or `Done`. `priority` is `Low`, `Medium` or `High`. `sort` is `createdAt`, `dueDate`, `priority` or `title`, with a leading `-` for descending order (default `-createdAt`). Lists return `{ items, page, pageSize, totalCount, totalPages }`; `pageSize` is at most 100.

Identity also maps its account-management endpoints under `/api/auth/manage/...`; see Swagger UI for the full list.

## Design decisions

- **Another user's data returns 404, not 403.** A 403 would confirm that the id exists. Ownership is checked inside the same query that loads the data (`WHERE Id = @id AND OwnerId = @user`), so there is no window between "check" and "use". A task is only reachable through its own project: `/projects/2/tasks/7` is a 404 if task 7 belongs to project 1, even for the same user.
- **The user id comes only from the validated token**, never from the URL or the body.
- **The domain keeps its own rules.** `TaskItem.Status` has a private setter; `SetStatus()` records `CompletedAt` when a task becomes Done and clears it when the task is reopened, so the two can never disagree.
- **Paging is stable.** Every sort ends with the id as a tie-breaker, so rows never repeat or go missing between pages. Tasks without a due date sort last in both directions.
- **Search treats input literally.** `%`, `_` and `\` are escaped before they reach `LIKE`, so searching for `100%` finds "100%" and not "100 anything".
- **Case-insensitive names at the database level.** The project name column uses SQLite's `NOCASE` collation, so the uniqueness check and the unique index agree that "Website" and "website" are the same name.
- **Testable time.** Code reads time from an injected `TimeProvider`. Tests use a fake clock, so "overdue" and timestamps are checked exactly instead of approximately.
- **Errors never leak internals.** Errors are problem details. JSON parse errors name the field (`$.priority`) but not .NET types. An enum must be exactly one of its names: `7` and `"Medium, High"` are both rejected, so an undefined value can't be stored.
- **The database decides races.** Two requests can both find a project name free before either saves. The unique index rejects the second one, and the API turns that into the same `409` as the normal check.
- **Forwarded headers are only believed from known proxies.** Otherwise a client could send a fake `X-Forwarded-For` with every request and never reach the login limit.
- **Migrations run on startup** for a single-instance, zero-setup deployment. With several instances, run them as a deployment step instead (for example with an EF Core migration bundle).

## Tests

```bash
dotnet test
```

61 tests:

- **Integration tests.** These start the real application in memory with `WebApplicationFactory`: the real middleware, Identity, EF Core and migrations, against a private in-memory SQLite database and a fake clock. They cover:
  - authentication (401, account lockout)
  - validation (400s that name the field)
  - conflicts (409), including two requests racing for the same name
  - the ownership rules, by attempting every endpoint as a second user
  - filtering, search, sorting and paging
  - cascade deletes
  - rate limiting per user and per client IP, including forged `X-Forwarded-For` headers
- **Unit tests** for the task status and overdue rules.

CI (`.github/workflows/ci.yml`) runs on every push and pull request. It checks formatting, builds with warnings as errors, verifies the EF Core migrations match the model, and runs the tests.

## Project structure

```
src/TaskFlow.Api/
  Controllers/      HTTP layer: routing, status codes, OpenAPI metadata
  Services/         Use cases and queries; ownership is enforced here
  Domain/           Entities and their rules (Project, TaskItem, AppUser)
  Contracts/        Request and response types, with validation attributes
  Data/             EF Core DbContext, migrations, UTC DateTime converter
  Infrastructure/   Rate limiting, forwarded headers, JSON enums, OpenAPI security scheme, startup migrations
  Program.cs        Service registration and middleware pipeline
tests/TaskFlow.Api.Tests/
  TaskFlowApiFactory.cs   In-memory test host (SQLite + fake clock)
  *Tests.cs               Auth, projects, tasks, ownership, rate limiting, domain
```

## Limitations and next steps

- Identity's email confirmation and password reset endpoints exist, but no email sender is configured, so no email is sent.
- SQLite suits a single instance. For several instances, move to PostgreSQL (`Npgsql.EntityFrameworkCore.PostgreSQL`). That means regenerating the migrations and replacing the SQLite `NOCASE` collation with a case-insensitive one for PostgreSQL. The services and controllers stay the same.
- Registration reveals whether an email already has an account, and five wrong passwords lock an account for 5 minutes even if someone else typed them. Both are Identity defaults; avoiding them needs email confirmation and a softer throttle.
- Concurrent edits are last-write-wins. ETags with `If-Match` would turn conflicting edits into `412 Precondition Failed`.
