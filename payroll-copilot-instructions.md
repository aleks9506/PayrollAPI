# Payroll Copilot Instructions

## Build and run

- The backend targets .NET 10 and uses ASP.NET Core Minimal APIs, Entity Framework Core 10, JWT Bearer authentication, Swagger/OpenAPI, structured logging, and .NET Aspire for local orchestration and observability.
- The web frontend is a React single-page application using TypeScript. The proposed frontend toolchain is Vite; confirm the repository's package manager and scripts before changing commands.
- Proposed repository layout:

  ```text
  src/
    Payroll.sln
    Payroll.ApiService/
    Payroll.Application/
    Payroll.Domain/
    Payroll.Infrastructure/
    Payroll.AppHost/
    Payroll.ServiceDefaults/
    payroll-web/
  ```

- Once the solution and frontend scaffold exist, build the backend from the repository root with:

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

- Use standalone API or frontend commands only for focused debugging. Keep commands aligned with the actual solution, package manager, and scripts once they are created. Do not claim that tests or linting exist unless the repository defines those projects/scripts.

## Product scope

- The initial payroll jurisdiction is Colombia. Keep tax, social security, withholding, statutory benefit, and vacation rules configurable and effective-dated; do not hard-code rates or entitlements in frontend code.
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
- `Payroll.AppHost` is the Aspire orchestration entry point. It starts `Payroll.ApiService`, the React/Vite frontend, and any explicitly configured infrastructure resources, and expresses resource references and startup dependencies.
- `Payroll.ServiceDefaults` contains only shared Aspire service-default extensions. The API calls `AddServiceDefaults()` during setup and `MapDefaultEndpoints()` for development health endpoints. Keep business models and application services out of this project.
- `payroll-web` contains the React + TypeScript web application. Keep UI components, application hooks/use cases, API client code, and shared types organized in separate modules.
- Aspire's dashboard provides the local resource view, logs, traces, and health status. Use service discovery/resource references rather than hard-coded local ports for service-to-service configuration.
- The backend flow is endpoint module → application service → domain logic/repository abstraction → EF Core implementation. Endpoints translate HTTP input/output; application services coordinate payroll use cases; domain logic enforces business invariants.
- The frontend flow is page/component → feature hook or client-side service → shared API client → Minimal API. Do not put fetch logic or payroll calculation rules directly in presentation components.
- Use DTOs on the API boundary. Never expose EF Core entities directly from endpoints or bind incoming requests directly to persistence entities.
- Prefer feature-based organization for the web UI, for example `features/employees`, `features/payroll-runs`, `features/vacation`, and `features/reports`, alongside shared `app`, `components`, and `lib/api` modules.
- Make API base URL configurable through frontend environment configuration (for example, `VITE_API_BASE_URL`). Do not commit secrets or production credentials to frontend environment files.

## Backend API conventions

- Implement Minimal API features as endpoint extension modules, such as `CompanyEndpoints`, `EmployeeEndpoints`, and `PayrollRunEndpoints`. Map each module once from `Program.cs`.
- Use company-scoped routes under `/api/v1/companies/{companyId}/...`. Verify the authenticated user's company membership and role on every request; never trust the route's `companyId` alone.
- Add endpoint tags, stable operation names, summaries, and authorization metadata for Swagger/OpenAPI. Use typed results where practical and return `ProblemDetails` for errors.
- Use `201 Created` for creation, `204 No Content` for successful deactivation, `404 Not Found` for absent resources, and `409 Conflict` for duplicate records or invalid payroll state transitions.
- Apply pagination and filtering to list endpoints. Validate request DTOs at the boundary and enforce business invariants again in the application/domain layer.
- Treat payroll runs as a state machine: draft, calculated, submitted, approved/rejected, and closed/cancelled as appropriate. Calculation, approval, close, and cancel are explicit commands, not generic CRUD updates.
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

## React frontend conventions

- Use React with TypeScript and strict type checking. Prefer function components, hooks, explicit prop types, and small components with one clear responsibility.
- Keep API request and response types aligned with backend DTOs. If OpenAPI-generated clients are introduced, use them as the source of truth rather than maintaining duplicate handwritten types.
- Centralize HTTP behavior in one API client: base URL, authorization, JSON handling, request cancellation, and consistent error parsing. Feature modules may wrap that client with typed operations.
- Represent loading, empty, success, and error states explicitly. Display field-level validation errors and API `ProblemDetails` messages in a user-friendly way.
- Keep company selection and active company context explicit in the UI. Send the selected company scope to the API, while treating the backend as authoritative for access.
- Provide role-aware navigation and actions for Administrator, Human Resources, Payroll, Approver, and Employee roles. Hiding a control in React is not authorization; the API must enforce permissions.
- Do not calculate Colombian payroll taxes, contributions, statutory benefits, or vacation entitlement in the browser. Display calculation details returned by the API and clearly identify the pay period, currency, and exchange-rate date.
- Use forms with client-side validation for usability, while relying on server-side validation for correctness. Protect destructive or state-changing payroll actions with confirmation and clear status feedback.
- Format COP/USD values and dates consistently with the selected company/user locale. Preserve exact decimal values from the API; do not use JavaScript floating-point arithmetic for payroll calculations.
- Avoid storing access tokens in `localStorage` or `sessionStorage`. Prefer a backend-for-frontend or secure HttpOnly, Secure, SameSite refresh-token cookie design with short-lived access tokens held in memory. If cookie-based refresh is used, implement appropriate CSRF defenses and configure CORS/credentials narrowly.
- Do not put sensitive employee or payroll data in browser logs, analytics events, URLs, or persistent client caches beyond what the UI needs.

## Authentication and company context

- JWT identifies the caller; company membership and role determine access within each company.
- Frontend routes can require authentication for navigation, but the server remains the security boundary.
- Refresh tokens must be revocable and rotated after use. Logout revokes the refresh token; access tokens expire quickly.
- Return only claims needed by the application. Do not encode sensitive personal or payroll information in JWT claims.
- Enforce HTTPS in deployed environments and restrict CORS to known frontend origins.

## Payroll UI features

- Employee management: profile, job title, team/representative, pay type, salary, and pay schedule.
- Payroll periods and runs: create period, enter adjustments, calculate, review line items, submit, approve/reject, close, and view history.
- Cost summaries: salary, commission, connectivity allowance, social security, statutory benefits, and total payroll costs.
- Vacation: show accrued, used, and available days from the API, including effective rule context where useful.
- Reports: filter by period, employee, team, or representative; show COP totals and optional USD conversion with the applied rate/date.
- Pay stubs: authorized employee-specific access and download.
- Preserve the five-year records requirement through backend retention and archival policies; do not treat browser storage as the system of record.

## .NET 10 and TypeScript style

- Target `net10.0` and use compatible ASP.NET Core and EF Core 10 packages. Keep package versions aligned and use the latest approved servicing patch.
- Follow modern C# conventions: nullable reference types, async/await, cancellation tokens, file-scoped namespaces, and focused interfaces.
- Follow TypeScript strict mode. Avoid `any`; use `unknown` and narrow types when data is not yet validated.
- Keep business rules in the backend domain/application layers. React should present API results and collect user input, not become a second payroll engine.
- Use accessible semantic HTML, keyboard-operable controls, visible focus styles, and labels for form fields.

## Aspire conventions

- Use a C# Aspire AppHost in `Payroll.AppHost` because the API and solution are .NET-centered; add the official JavaScript/Vite hosting integration to orchestrate the React frontend.
- Register the API and frontend as separate resources. Add an API health check and make the frontend wait for the API during local startup. Keep the API URL/proxy configuration environment-aware so the browser can reach the API in development and deployed hosting.
- If a database or other infrastructure resource is added to Aspire, declare it in the AppHost and pass connection configuration through resource references and secrets. Never commit connection strings, passwords, signing keys, or production secrets.
- Use `aspire run` as the normal local full-stack launch command and the Aspire dashboard for resource status and observability. Keep standalone project commands available for focused debugging.
- Add Aspire packages/integrations using the Aspire CLI or project templates, and keep AppHost SDK and hosting package versions aligned. Do not hand-edit generated Aspire SDK files.
- Treat health endpoints and dashboards as operational surfaces: restrict them appropriately outside development and avoid exposing secrets or sensitive payroll payloads in telemetry.

## Change workflow

- When adding an API feature, update the application service, DTOs/validation, domain behavior if needed, persistence mapping/migration, endpoint module, authorization, and OpenAPI metadata together.
- When adding a UI feature, add a route/page, feature components/hooks, typed API operations, loading/error/empty states, and role-aware controls as needed.
- Update API request examples or frontend API documentation when endpoint contracts change.
- Do not add or run tests unless the user asks. If asked to verify, use the repository's existing test and lint commands and report the exact commands and results.

