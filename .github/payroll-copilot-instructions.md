# Payroll Copilot Instructions

## Build and run

- The backend targets .NET 10 and uses ASP.NET Core Minimal APIs, Entity Framework Core 10, JWT Bearer authentication, Swagger/OpenAPI, structured logging, and .NET Aspire for local orchestration and observability.
- The web frontend is an ASP.NET Core Razor Pages application (`Payroll.Web`) that calls the Minimal API server-side. There is no JavaScript build toolchain (no React, Vite, or npm).
- Repository layout:

  ```text
  src/
    Payroll.sln
    Payroll.ApiService/
    Payroll.Application/
    Payroll.Domain/
    Payroll.Infrastructure/
    Payroll.AppHost/
    Payroll.ServiceDefaults/
    Payroll.Web/
  ```

- Build the backend from the repository root with:

  ```powershell
  dotnet build src\Payroll.sln
  ```

- Start the distributed application with Aspire CLI from `src`:

  ```powershell
  cd src
  aspire run
  ```

- Alternatively, launch the C# AppHost directly from the repository root:

  ```powershell
  dotnet run --project src\Payroll.AppHost
  ```

- Use standalone API or web commands (`dotnet run --project src\Payroll.ApiService`, `dotnet run --project src\Payroll.Web`) only for focused debugging; when running the web app standalone, set `Api:BaseAddress`. Do not claim that tests or linting exist unless the repository defines those projects/scripts.

## Product scope

- The initial payroll jurisdiction is Colombia. Keep tax, social security, withholding, statutory benefit, and vacation rules configurable and effective-dated; do not hard-code rates or entitlements in the web project.
- Country statutory payroll is explicitly opt-in per company and country. Existing companies remain unchanged until an authorized Administrator enables it.
- Use the country-calculator resolver and registered implementations for statutory runs; do not add a country switch statement.
- Contribution bases must use effective-dated, country-specific pay-item classifications. Support separate Colombia health and pension and Ecuador IESS categories; never fall back silently to gross earnings.
- Before enabled statutory calculation, validate required country rules, `CountryStatutory` deduction items, and classifications for every effective earning item. Missing configuration must block the run and identify the missing setup.
- Do not seed legal rates or classifications without qualified payroll-specialist confirmation. Preserve statutory rules, classifications, and warnings in the payroll-run snapshot.
- Start with one company while supporting multiple companies through company-scoped data and authorization.
- Support weekly, biweekly, and monthly pay schedules.
- Use COP as the payroll base currency and support COP/USD report conversion with the rate and date recorded.
- Retain payroll and related information for five years, subject to validation against applicable Colombian retention and privacy requirements.
- The web application should be responsive on desktop and mobile browsers.

## Architecture

- `Payroll.ApiService` is an ASP.NET Core Minimal API. Keep `Program.cs` focused on application-wide configuration, dependency registration, authentication/authorization, middleware, OpenAPI, and mapping endpoint modules.
- `Payroll.Application` contains service interfaces, DTOs, validators, and use cases. It coordinates domain operations without depending on ASP.NET Core HTTP types or EF Core.
- `Payroll.Domain` contains business entities, value objects, enums, and invariants. Keep persistence and transport details out of this layer.
- `Payroll.Infrastructure` contains EF Core `PayrollDbContext`, entity configurations, migrations, repository implementations, and external service adapters.
- `Payroll.AppHost` is the Aspire orchestration entry point. It starts `Payroll.ApiService`, the `Payroll.Web` Razor Pages application, and any explicitly configured infrastructure resources, and expresses resource references and startup dependencies.
- `Payroll.ServiceDefaults` contains only shared Aspire service-default extensions. The API calls `AddServiceDefaults()` during setup and `MapDefaultEndpoints()` for development health endpoints. Keep business models and application services out of this project.
- `Payroll.Web` is the ASP.NET Core Razor Pages application. It contains Razor Pages/PageModels (`Pages/<Feature>`), a typed API client and focused API services (`Api/`), and the cookie/session and token handling (`Security/`). It references no Domain, Application, or Infrastructure project and holds no EF Core or payroll rules.
- Aspire's dashboard provides the local resource view, logs, traces, and health status. Use service discovery/resource references rather than hard-coded local ports for service-to-service configuration.
- The backend flow is endpoint module → application service → domain logic/repository abstraction → EF Core implementation. Endpoints translate HTTP input/output; application services coordinate payroll use cases; domain logic enforces business invariants.
- The web flow is Razor Page/PageModel → focused API service (`IPeopleApi`, `IPayrollRunApi`, ...) → typed `PayrollApiClient` → Minimal API. PageModels coordinate input and presentation only; they must not query the database, call `HttpClient` directly, or implement payroll calculations.
- Use DTOs on the API boundary. Never expose EF Core entities directly from endpoints or bind incoming requests directly to persistence entities.
- Organize web pages by feature folder under `Pages/`, for example `Employees`, `Runs`, `Vacation`, and `Reports`, with shared layout and partials in `Pages/Shared`.
- The API base address is `Api:BaseAddress`; when empty it defaults to the Aspire service-discovery address (`https+http://apiservice`). Do not commit secrets or production credentials to web configuration files.

## Backend API conventions

- Implement Minimal API features as endpoint extension modules, such as `CompanyEndpoints`, `EmployeeEndpoints`, and `PayrollRunEndpoints`. Map each module once from `Program.cs`.
- Use company-scoped routes under `/api/v1/companies/{companyId}/...`. Verify the authenticated user's company membership and role on every request; never trust the route's `companyId` alone.
- Add endpoint tags, stable operation names, summaries, and authorization metadata for Swagger/OpenAPI. Use typed results where practical and return `ProblemDetails` for errors.
- Use `201 Created` for creation, `204 No Content` for successful deactivation, `404 Not Found` for absent resources, and `409 Conflict` for duplicate records or invalid payroll state transitions.
- Apply pagination and filtering to list endpoints. Validate request DTOs at the boundary and enforce business invariants again in the application/domain layer.
- Treat payroll runs as a state machine: draft, calculated, submitted, approved/rejected, and closed/cancelled as appropriate. Calculation, approval, close, and cancel are explicit commands, not generic CRUD updates.
- Payroll-run calculation uses the registered country calculator only when company statutory payroll is enabled for the period. Statutory deductions are itemized as payroll lines; employer contributions never reduce employee net pay.
- Closed payroll runs and their calculation snapshots are immutable. Correct finalized payroll with an adjustment or reversal workflow.
- Use asynchronous EF Core operations and pass `CancellationToken`. Keep company filters in persistence queries as defense in depth, alongside authorization checks.
- Use EF Core migrations for schema changes. Keep migration creation/review in the development and deployment workflow; do not have every production instance apply migrations independently on startup.
- Register services through ASP.NET Core Dependency Injection. Keep scoped lifetime for request-scoped services, repositories, and `DbContext`; use singleton only for stateless thread-safe components.
- Use `AddAuthentication().AddJwtBearer(...)` and `AddAuthorization()` for protected routes. Validate token issuer, audience, signature, and expiration. Keep signing keys in managed secret storage and support rotation.
- Expose login, refresh, logout/revocation, and current-user endpoints. Prefer a trusted identity provider or ASP.NET Core Identity for credentials; do not implement password hashing or token cryptography from scratch. Use short-lived access tokens and rotating refresh tokens stored server-side as hashes.
- Configure Swagger with an HTTP Bearer/JWT security definition. Keep Swagger UI access restricted or disabled in production unless explicitly secured.
- Use structured `ILogger<T>` logging and centralized exception handling. Include trace/correlation ID, route, status, duration, actor, company, and payroll state transitions when appropriate. Never log credentials, JWTs, bank details, national identifiers, or full pay-stub data.
- Preserve Aspire Service Defaults wiring in the API: call `AddServiceDefaults()` during host setup and `MapDefaultEndpoints()` during endpoint setup. Do not duplicate its health checks, OpenTelemetry, service discovery, or resilient `HttpClient` configuration.
- Keep the Aspire AppHost focused on orchestration and resource wiring. Do not move payroll business logic into the AppHost or Service Defaults project.

## Razor Pages web conventions

- Use ASP.NET Core Razor Pages with nullable reference types. PageModels derive from `PayrollPageModel`, bind a request record with `[BindProperty]`, and use post-redirect-get after successful state-changing handlers.
- Web-side DTO/enum copies live in `Api/ApiModels.cs` and must stay aligned with the backend DTOs. Do not reference the Application or Domain projects from the web project.
- Centralize HTTP behavior in `PayrollApiClient`: base path, bearer token attachment, JSON handling, cancellation, and ProblemDetails parsing into `ApiException`. Feature API services wrap it with typed operations. Pass `CancellationToken` on every call.
- Represent empty, success, and error states explicitly. Show field-level validation errors (copied into `ModelState`) and API `ProblemDetails` messages; unexpected failures go to the error page.
- Keep company selection explicit: the selected company is held in the server-side session and every company-scoped API call uses it. The backend remains authoritative for access.
- Provide role-aware navigation and actions for Administrator, Human Resources, Payroll, Approver, and Employee roles. `[CompanyRoles]`, `RoleSets`, and hidden controls are UI hints only; the API must enforce permissions.
- Do not calculate Colombian payroll taxes, contributions, statutory benefits, or vacation entitlement in the web project. Display calculation details returned by the API and clearly identify the pay period, currency, and exchange-rate date.
- Use server-side validation from the API for correctness. Every state-changing handler is a POST protected by antiforgery validation; consequential actions (submit, approve, reject, close, cancel, reopen, publish, deactivate) require confirmation through `data-confirm`.
- Format COP/USD values and dates through `Fmt`; preserve exact `decimal` values from the API and never use floating-point arithmetic for money. The web app uses a fixed `en-US` culture; revisit it if per-user locales are required.
- Authentication is a server-side backend-for-frontend: the browser holds only a `HttpOnly`, `SameSite` (and `Secure` outside Development) session cookie. Access and refresh tokens are stored encrypted in the PostgreSQL `web_sessions` table through the API's service-key-protected `/api/v1/web-sessions` endpoints (the Web project has no database access), are loaded once per request by `WebSessionManager`, and are refreshed there under a database lease because refresh tokens rotate (so only one web instance rotates at a time). They are never sent to JavaScript, URLs, logs, or browser storage. Session lifetime is the sliding `LifetimeMinutes` column (default 1440); the shared secret `WebSessions:ServiceKey` must be configured on both the API and the web app.
- Do not put sensitive employee or payroll data in logs, URLs, or client-side caches. Pay stubs are streamed from the API as downloads and not stored by the web app. Salaries are not shown in list pages.

## Authentication and company context

- JWT identifies the caller; company membership and role determine access within each company.
- Web pages can require authentication for navigation, but the API remains the security boundary.
- Refresh tokens must be revocable and rotated after use. Logout revokes the refresh token; access tokens expire quickly.
- Return only claims needed by the application. Do not encode sensitive personal or payroll information in JWT claims.
- Enforce HTTPS in deployed environments. The browser never calls the API directly, so no browser CORS policy is required for the web app; keep any API CORS policy limited to known origins.

## Payroll UI features

- Employee management: profile, job title, team/representative, pay type, salary, and pay schedule.
- Payroll periods and runs: create period, enter adjustments, calculate, review line items, submit, approve/reject, close, and view history.
- Cost summaries: salary, commission, connectivity allowance, social security, statutory benefits, and total payroll costs.
- Vacation: show accrued, used, and available days from the API, including effective rule context where useful.
- Reports: filter by period, employee, team, or representative; show COP totals and optional USD conversion with the applied rate/date.
- Pay stubs: authorized employee-specific access and download.
- Preserve the five-year records requirement through backend retention and archival policies; do not treat browser storage as the system of record.

## .NET 10 style

- Target `net10.0` and use compatible ASP.NET Core and EF Core 10 packages. Keep package versions aligned and use the latest approved servicing patch.
- Follow modern C# conventions: nullable reference types, async/await, cancellation tokens, file-scoped namespaces, and focused interfaces.
- Keep business rules in the backend domain/application layers. Razor Pages should present API results and collect user input, not become a second payroll engine.
- Use accessible semantic HTML, keyboard-operable controls, visible focus styles, and labels for form fields.

## Aspire conventions

- Use a C# Aspire AppHost in `Payroll.AppHost`. Register `Payroll.ApiService` (`apiservice`) and `Payroll.Web` (`webfrontend`) as ASP.NET Core project resources; no JavaScript hosting integration is needed.
- Give both resources an HTTP health check, reference the API from the web resource, and make the web resource wait for the API. Razor Pages call the API server-side through Aspire service discovery (`https+http://apiservice`), so the browser never needs an internal Aspire address. Only the web resource has external HTTP endpoints.
- If a database or other infrastructure resource is added to Aspire, declare it in the AppHost and pass connection configuration through resource references and secrets. Never commit connection strings, passwords, signing keys, or production secrets.
- Use `aspire run` as the normal local full-stack launch command and the Aspire dashboard for resource status and observability. Keep standalone project commands available for focused debugging.
- Add Aspire packages/integrations using the Aspire CLI or project templates, and keep AppHost SDK and hosting package versions aligned. Do not hand-edit generated Aspire SDK files.
- Treat health endpoints and dashboards as operational surfaces: restrict them appropriately outside development and avoid exposing secrets or sensitive payroll payloads in telemetry.

## Change workflow

- When adding an API feature, update the application service, DTOs/validation, domain behavior if needed, persistence mapping/migration, endpoint module, authorization, and OpenAPI metadata together.
- When adding a UI feature, add a Razor Page and PageModel, typed API operations in the focused API service, error/empty states, antiforgery-protected POST handlers, and role-aware controls as needed.
- Update API request examples or web API-mapping documentation when endpoint contracts change.
- Do not add or run tests unless the user asks. If asked to verify, use the repository's existing test and lint commands and report the exact commands and results.

