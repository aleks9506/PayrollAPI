# Payroll API Design (.NET 10 Minimal API)

## 1. Product scope

- Country: Colombia.
- Web API built with ASP.NET Core Minimal APIs on .NET 10.
- Start with one company; support multiple companies through company-scoped data and authorization.
- Pay frequencies: weekly, biweekly, and monthly.
- Currency: COP as the initial payroll currency; USD conversion is for reporting.
- Vacation entitlement and accrual must follow Colombian rules applicable to the relevant date. Keep rules configurable and effective-dated.
- Retain payroll and related information for five years, subject to confirmation against applicable Colombian retention and privacy requirements.
- Use .NET Aspire to orchestrate the API, the Razor Pages web application, and selected infrastructure resources during local development, with shared telemetry and health checks.

.NET 10
 is an LTS release. ASP.NET Core recommends Minimal APIs for new HTTP API projects; endpoint groups can organize route modules and apply shared authorization and metadata. [Microsoft: Minimal API overview](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/overview?view=aspnetcore-10.0) · [.NET release and support policy](https://learn.microsoft.com/en-us/dotnet/core/releases-and-support)

## 2. Suggested solution structure

```text
src/
  Payroll.AppHost/         # .NET Aspire AppHost; orchestrates API, web, and infrastructure
  Payroll.ServiceDefaults/ # shared Aspire health, telemetry, and service-discovery defaults
  Payroll.ApiService/      # Program.cs, endpoint groups, auth, Swagger, HTTP filters
  Payroll.Application/     # service interfaces, DTOs, validators, use cases
  Payroll.Domain/          # entities, value objects, enums, domain rules
  Payroll.Infrastructure/  # EF Core, database, repositories, integrations
  Payroll.Web/             # ASP.NET Core Razor Pages frontend; typed API client, cookie session, no payroll logic
```

Use dependency inversion: API endpoints depend on application interfaces; application services depend on repository and integration interfaces; infrastructure implements those interfaces. Register these dependencies through ASP.NET Core Dependency Injection. Keep HTTP concerns out of domain entities. Use request/response DTOs instead of binding or returning database entities directly.

For larger modules, define endpoint groups such as `CompanyEndpoints`, `EmployeeEndpoints`, and `PayrollRunEndpoints`, each exposing a `Map…Endpoints(IEndpointRouteBuilder)` method. Register application services through dependency injection.

### Aspire orchestration

Use a C# Aspire AppHost (`Payroll.AppHost`) to run the Minimal API (`apiservice`), the Razor Pages web app (`webfrontend`), and configured infrastructure resources as one local application. Both are ASP.NET Core project resources with HTTP health checks; the web resource references the API and waits for it to be healthy. Keep the AppHost limited to orchestration; payroll rules and service registrations belong in their application projects.

Reference `Payroll.ServiceDefaults` from the API and the web project. Call `AddServiceDefaults()` during host setup and `MapDefaultEndpoints()` when mapping endpoints. These defaults provide OpenTelemetry, health checks, service discovery, and resilient `HttpClient` configuration. Keep the shared project limited to service-default behavior; do not put payroll models or business logic there. Restrict health endpoints and dashboards outside development.

### Web application (`Payroll.Web`)

Razor Pages call the API server-side, so the browser never needs the API's address: the web project resolves the API through Aspire service discovery (`https+http://apiservice`) or `Api:BaseAddress` when set. Authentication is a backend-for-frontend: the user signs in on the web app, which calls `POST /api/v1/auth/login`, keeps the access and refresh tokens in a database-backed session (encrypted `web_sessions` rows managed through service-key-protected `/api/v1/web-sessions` endpoints; sliding `LifetimeMinutes`, default 24 hours), and gives the browser only an `HttpOnly`, `SameSite` session cookie (`Secure` outside development). The web app refreshes tokens itself (one instance at a time via a database lease, because refresh tokens rotate) and revokes the refresh token on logout. State-changing handlers are POST-only with antiforgery validation. The API remains the authorization boundary for company membership and role; UI role checks only hide controls.

Page-to-endpoint mapping (all under `/api/v1`): Login/Logout → `auth/login`, `auth/logout`, `auth/me`; Companies and Members → `companies`, `companies/{id}/memberships`; Employees → `companies/{id}/employees` (+ `pay-schedule`); Teams, Representatives → `teams`, `representatives`; Pay schedules, Periods, Payroll items, Rules (draft/publish), Exchange rates, Adjustments → `pay-schedules`, `pay-periods`, `pay-items`, `payroll-rules`, `exchange-rates`, `adjustments`; Benefits → `companies/{id}/benefits/items`, `configurations`, `allowances`, `employee-associations`, `arl-risk-classes`, and `employee-arl-risk-classes`; Runs and Approvals → `payroll-runs` and its `calculate|submit|approve|reject|close|cancel|reopen`, `lines`, `approvals` sub-resources (the approval queue is `payroll-runs?status=Submitted`); Vacation → `employees/{id}/vacation/...`; Pay stubs → `pay-stubs`; Reports → `reports/payroll-costs`, `reports/by-representative`, `reports/payroll-costs/export`; Audit → `audit-events`. Company-scoped routes are prefixed with `companies/{companyId}/`.

Known API gaps affecting the web app: `EmployeeDto` does not return `UserId` or `PaymentDetailsReference` although `PUT` overwrites them; the Employee role has no endpoint to discover its own employee id (self-service pages need a link carrying `employeeId`); memberships expose only `UserId`; there is no dedicated approval-queue, list-all-pay-stubs, or run-level validation-error endpoint.

Aspire supports C# AppHosts; `aspire run` starts the AppHost, resources, and dashboard. [Aspire AppHost overview](https://learn.microsoft.com/en-us/dotnet/aspire/fundamentals/app-host-overview) · [Service Defaults](https://learn.microsoft.com/en-us/dotnet/aspire/fundamentals/service-defaults) · [Aspire CLI](https://learn.microsoft.com/en-us/dotnet/aspire/cli/overview)

## 3. Core data models

Properties below are a starting schema, not final legal or accounting rules. Use `Guid` identifiers, UTC timestamps, `decimal` for money/rates, and effective dates for rule changes. Add concurrency tokens (for example, a row version) to records that can be edited concurrently.

### Company and access

| Model | Main properties |
|---|---|
| `Company` | `Id`, `LegalName`, `TaxId`, `CountryCode`, `BaseCurrency`, `TimeZone`, `IsActive`, `CreatedAtUtc` |
| `UserAccount` | `Id`, `Email`, `DisplayName`, `IsActive` (identity provider owns credentials) |
| `CompanyMembership` | `Id`, `CompanyId`, `UserId`, `Role`, `IsActive` |
| `Team` | `Id`, `CompanyId`, `Name`, `IsActive` |
| `Representative` | `Id`, `CompanyId`, `TeamId?`, `Name`, `Code?`, `IsActive` |

Roles can include Administrator, HumanResources, Payroll, Approver, and Employee. A user may have memberships in multiple companies. Resolve company access from the authenticated principal and membership; never trust a submitted `CompanyId` alone.

### Authentication and authorization

Use JWT Bearer authentication for API access tokens. Authenticate users with ASP.NET Core Identity or a trusted identity provider; do not implement password storage or cryptography from scratch. Include the user identifier and required claims in the access token. Company membership and role authorization must still be checked for every company-scoped request.

Suggested authentication services:

| Interface / implementation | Main methods |
|---|---|
| `IAuthService / AuthService` | `LoginAsync`, `RefreshAsync`, `RevokeRefreshTokenAsync`, `GetCurrentUserAsync` |
| `IAccessTokenService / JwtAccessTokenService` | `CreateAccessToken`, `ValidateToken` (or delegate validation to JwtBearer middleware) |
| `IRefreshTokenStore / RefreshTokenStore` | `SaveAsync`, `GetActiveAsync`, `RevokeAsync`, `RevokeAllForUserAsync` |

Use short-lived access tokens and rotating refresh tokens. Store only a hash of refresh tokens, support revocation, and keep signing keys in a managed secret store with rotation. Validate issuer, audience, signature, and expiration. Never log passwords, tokens, payment details, or sensitive employee data.

### Employees and pay configuration

| Model | Main properties |
|---|---|
| `Employee` | `Id`, `CompanyId`, `EmployeeNumber`, `FirstName`, `LastName`, `Email?`, `JobTitle`, `Department?`, `TeamId?`, `RepresentativeId?`, `HireDate`, `EndDate?`, `EmploymentStatus`, `PayType`, `BaseSalary`, `Currency`, `PaymentDetailsReference?` |
| `PaySchedule` | `Id`, `CompanyId`, `Name`, `Frequency` (Weekly/Biweekly/Monthly), `PayDayRule`, `IsActive` |
| `EmployeePaySchedule` | `Id`, `CompanyId`, `EmployeeId`, `PayScheduleId`, `EffectiveFrom`, `EffectiveTo?` |

Store bank or payment account data through a secured provider/token reference where possible. Avoid exposing it in general employee DTOs.

### Payroll periods and calculations

| Model | Main properties |
|---|---|
| `PayrollPeriod` | `Id`, `CompanyId`, `PayScheduleId`, `StartDate`, `EndDate`, `PayDate`, `Status` |
| `PayrollRun` | `Id`, `CompanyId`, `PayrollPeriodId`, `RunNumber`, `Status`, `CreatedBy`, `CreatedAtUtc`, `CalculatedAtUtc?`, `ApprovedAtUtc?`, `ClosedAtUtc?` |
| `PayrollItemDefinition` | `Id`, `CompanyId`, `Code`, `Name`, `Category`, `CalculationMethod`, `Payer` (Employee/Employer/Both), `IsTaxable?`, `EffectiveFrom`, `EffectiveTo?`, `IsActive` |
| `PayrollLine` | `Id`, `CompanyId`, `PayrollRunId`, `EmployeeId`, `ItemDefinitionId`, `Quantity?`, `Rate?`, `CalculationBasis?`, `Amount`, `Currency`, `CalculationDetailsJson?` |
| `PayrollAdjustment` | `Id`, `CompanyId`, `EmployeeId`, `PayrollPeriodId`, `ItemDefinitionId`, `Amount`, `Reason`, `CreatedBy`, `CreatedAtUtc` |

The run should calculate and retain gross pay, employee deductions, employer contributions, statutory benefits, and net pay through its payroll lines. Save a calculation snapshot so later rule updates do not change a closed run.

### Country-calculator integration

Statutory payroll is opt-in for each company and country. A company remains on its existing configured payroll-item calculation until an authorized Administrator explicitly enables statutory payroll from an effective date.

The architecture uses `IPayrollCalculator`, `CountryPayrollCalculator<TInput>`, country-specific input models, `PayrollResult`, `PayrollDeduction`, `ICountryPayrollRulesProvider`, and `PayrollCalculatorResolver`. Colombia and Ecuador are implemented first and are selected by registered ISO country-code calculators; adding a country does not require a central switch.

Contribution bases are effective-dated, country-specific classifications of earning pay items. The model supports separate Colombia health and pension bases and Ecuador IESS. Gross earnings are not a fallback. Before statutory calculation runs, the application validates the enablement, required effective-dated country rules, required `CountryStatutory` deduction and employer-contribution pay items, and classifications for every effective earning item. Missing configuration blocks calculation with clear details.

Statutory lines remain itemized, employer contributions remain separate from employee deductions and net pay, and the run snapshot retains the rules, classifications, and warnings used. Colombia currently models employee health and pension at 4% each and employer health at 8.5% and pension at 12% as effective-dated rules; these seeded values are marked for authoritative payroll-specialist confirmation before production use.

### Rules, vacation, currency, and reporting

| Model | Main properties |
|---|---|
| `PayrollRule` | `Id`, `CompanyId`, `CountryCode`, `RuleType`, `ParametersJson`, `EffectiveFrom`, `EffectiveTo?`, `SourceReference?`, `Version` |
| `VacationBalance` | `Id`, `CompanyId`, `EmployeeId`, `AsOfDate`, `AccruedDays`, `UsedDays`, `AvailableDays` |
| `VacationTransaction` | `Id`, `CompanyId`, `EmployeeId`, `Type` (Accrual/Use/Adjustment), `Days`, `Date`, `PayrollRunId?`, `Reason?` |
| `ExchangeRate` | `Id`, `CompanyId`, `FromCurrency`, `ToCurrency`, `Rate`, `RateDate`, `Source` |
| `PayStub` | `Id`, `CompanyId`, `PayrollRunId`, `EmployeeId`, `DocumentReference`, `GeneratedAtUtc` |
| `Approval` | `Id`, `CompanyId`, `PayrollRunId`, `ApproverUserId`, `Decision`, `Comment?`, `DecidedAtUtc` |
| `AuditEvent` | `Id`, `CompanyId`, `ActorUserId`, `Action`, `EntityType`, `EntityId`, `OccurredAtUtc`, `MetadataJson?` |

Treat audit events and closed payroll results as append-only. Correct finalized payroll through a reversal or adjustment workflow, not by silently editing history. Generate report totals from saved payroll data and store the exchange-rate snapshot used for COP/USD reports.

## 4. Application services and CRUD methods

Each service should have an interface in the Application project. Use asynchronous methods and pass a `CancellationToken`. Prefer `GetByIdAsync`, `ListAsync` with pagination/filtering, `CreateAsync`, `UpdateAsync`, and `DeactivateAsync` for maintainable reference data. Use soft deactivation for employees and configuration; avoid hard deletes where payroll history depends on the record.

| Service interface / implementation | Main methods |
|---|---|
| `ICompanyService / CompanyService` | `GetByIdAsync`, `ListAsync`, `CreateAsync`, `UpdateAsync`, `DeactivateAsync` |
| `ICompanyMembershipService / CompanyMembershipService` | `ListAsync`, `AddUserAsync`, `UpdateRoleAsync`, `RemoveUserAsync` |
| `IEmployeeService / EmployeeService` | `GetByIdAsync`, `ListAsync`, `CreateAsync`, `UpdateAsync`, `DeactivateAsync`, `AssignPayScheduleAsync` |
| `ITeamService / TeamService` | `GetByIdAsync`, `ListAsync`, `CreateAsync`, `UpdateAsync`, `DeactivateAsync` |
| `IRepresentativeService / RepresentativeService` | `GetByIdAsync`, `ListAsync`, `CreateAsync`, `UpdateAsync`, `DeactivateAsync` |
| `IPayScheduleService / PayScheduleService` | `GetByIdAsync`, `ListAsync`, `CreateAsync`, `UpdateAsync`, `DeactivateAsync` |
| `IPayrollPeriodService / PayrollPeriodService` | `GetByIdAsync`, `ListAsync`, `CreateAsync`, `UpdateAsync`, `CancelAsync` |
| `IPayrollItemDefinitionService / PayrollItemDefinitionService` | `GetByIdAsync`, `ListAsync`, `CreateAsync`, `UpdateAsync`, `DeactivateAsync` |
| `IPayrollRuleService / PayrollRuleService` | `GetByIdAsync`, `ListAsync`, `CreateVersionAsync`, `UpdateDraftAsync`, `DeactivateAsync` |
| `IPayrollAdjustmentService / PayrollAdjustmentService` | `GetByIdAsync`, `ListAsync`, `CreateAsync`, `UpdateAsync`, `CancelAsync` (before run is finalized) |
| `ICommissionService`, `IHolidayPremiumService`, `IPublicHolidayService` | Commission create/update; holiday premium create (rule-driven amount); company holiday calendar list/add/deactivate |
| `IPayrollRunService / PayrollRunService` | `GetByIdAsync`, `ListAsync`, `CreateAsync`, `CalculateAsync`, `SubmitForApprovalAsync`, `ReopenAsync` (authorized only), `CloseAsync`, `CancelAsync` |
| `IApprovalService / ApprovalService` | `ListByRunAsync`, `ApproveAsync`, `RejectAsync` |
| `IVacationService / VacationService` | `GetBalanceAsync`, `ListTransactionsAsync`, `CreateAdjustmentAsync`, `RecordUsageAsync`, `AccrueAsync` |
| `IExchangeRateService / ExchangeRateService` | `GetByIdAsync`, `ListAsync`, `CreateAsync`, `UpdateAsync`, `DeleteAsync` (only if unused) |
| `IPayStubService / PayStubService` | `GetByIdAsync`, `ListByEmployeeAsync`, `GenerateAsync`, `GetDownloadAsync` |
| `IPayrollReportService / PayrollReportService` | `GetCostSummaryAsync`, `GetTotalsByRepresentativeAsync`, `ExportAsync` |
| `IAuditQueryService / AuditQueryService` | `ListAsync`, `GetByIdAsync` (read-only; events written by an audit component) |

CRUD on a payroll run is not ordinary CRUD: calculations, approvals, closing, and cancellation are explicit commands with state-transition checks. Payroll line items are created by calculation; do not expose general-purpose edit/delete endpoints for finalized lines.

## 5. REST endpoints

All business routes are company-scoped:

```text
/api/v1/companies/{companyId}/...
```

Require authentication and verify company membership and role on every request. Apply pagination to collection endpoints. Use `ProblemDetails` for errors, `201 Created` for creation, `204 No Content` for successful deletion/deactivation, and `409 Conflict` for invalid state transitions or duplicate periods.

| Resource / action | HTTP endpoint |
|---|---|
| Authentication | `POST /api/v1/auth/login` · `POST /api/v1/auth/refresh` · `POST /api/v1/auth/logout` · `GET /api/v1/auth/me` |
| Company | `GET /api/v1/companies` · `POST /api/v1/companies` |
| Company details | `GET /api/v1/companies/{companyId}` · `PUT /api/v1/companies/{companyId}` |
| Company memberships | `GET /api/v1/companies/{companyId}/memberships` · `POST /api/v1/companies/{companyId}/memberships` · `PUT /api/v1/companies/{companyId}/memberships/{userId}` · `DELETE /api/v1/companies/{companyId}/memberships/{userId}` |
| Employees | `GET /api/v1/companies/{companyId}/employees` · `POST /api/v1/companies/{companyId}/employees` · `GET /api/v1/companies/{companyId}/employees/{employeeId}` · `PUT /api/v1/companies/{companyId}/employees/{employeeId}` · `DELETE /api/v1/companies/{companyId}/employees/{employeeId}` |
| Teams | `GET /api/v1/companies/{companyId}/teams` · `POST /api/v1/companies/{companyId}/teams` · `GET /api/v1/companies/{companyId}/teams/{teamId}` · `PUT /api/v1/companies/{companyId}/teams/{teamId}` · `DELETE /api/v1/companies/{companyId}/teams/{teamId}` |
| Representatives | `GET /api/v1/companies/{companyId}/representatives` · `POST /api/v1/companies/{companyId}/representatives` · `GET /api/v1/companies/{companyId}/representatives/{representativeId}` · `PUT /api/v1/companies/{companyId}/representatives/{representativeId}` · `DELETE /api/v1/companies/{companyId}/representatives/{representativeId}` |
| Pay schedules | `GET /api/v1/companies/{companyId}/pay-schedules` · `POST /api/v1/companies/{companyId}/pay-schedules` · `GET /api/v1/companies/{companyId}/pay-schedules/{scheduleId}` · `PUT /api/v1/companies/{companyId}/pay-schedules/{scheduleId}` · `DELETE /api/v1/companies/{companyId}/pay-schedules/{scheduleId}` |
| Payroll periods | `GET /api/v1/companies/{companyId}/pay-periods` · `POST /api/v1/companies/{companyId}/pay-periods` · `GET /api/v1/companies/{companyId}/pay-periods/{periodId}` · `PUT /api/v1/companies/{companyId}/pay-periods/{periodId}` · `DELETE /api/v1/companies/{companyId}/pay-periods/{periodId}` |
| Payroll item definitions | `GET /api/v1/companies/{companyId}/pay-items` · `POST /api/v1/companies/{companyId}/pay-items` · `GET /api/v1/companies/{companyId}/pay-items/{itemId}` · `PUT /api/v1/companies/{companyId}/pay-items/{itemId}` · `DELETE /api/v1/companies/{companyId}/pay-items/{itemId}` |
| Benefits and ARL | `.../benefits/items` · `.../benefits/configurations` · `.../benefits/employee-associations` · `.../benefits/arl-risk-classes` · `.../benefits/employee-arl-risk-classes` |

Transportation and digital connectivity allowances are separate recurring employee earnings configured through effective-dated, company-scoped allowance records. The Colombian 2026 transportation amount is seeded as COP 249,095 from Decreto 1470 de 2025; the effective Colombian minimum wage is stored with the configuration and is never hard-coded in calculation code. On-site and hybrid employees use transportation eligibility at up to two minimum wages; telework and work-from-home employees use connectivity eligibility below two minimum wages. The alternatives are mutually exclusive, are prorated for payable employment days, and are capped at the configured monthly amount across weekly, biweekly, and monthly runs. Allowances increase gross cash earnings, net pay, and employer payroll cost, are excluded from health/pension contribution bases and ARL/CCF bases, and remain available to statutory benefit calculations that use earning bases. Sources: [Ley 15 de 1959](https://www.funcionpublica.gov.co/eva/gestornormativo/norma.php?i=172765), [Ley 1221 de 2008](https://www.funcionpublica.gov.co/eva/gestornormativo/norma.php?i=31431), [Ley 2088 de 2021](https://www.funcionpublica.gov.co/eva/gestornormativo/norma_pdf.php?i=162970), [Decreto 1470 de 2025](https://www.alcaldiabogota.gov.co/sisjur/normas/Norma1.jsp?i=191926).

Benefit configuration is effective-dated and company-scoped. The administrator-only, repeatable defaults initialization creates missing ARL classes I–V at 0.522%, 1.044%, 2.436%, 4.350%, and 6.960%, plus CCF at 4% and severance interest at 1%. It never overwrites existing records, assigns no ARL class automatically, and associates CCF/severance-interest defaults only with currently active employees. ARL values are documented from the supplied VUE/UGPP employer guidance source; the severance-interest default remains explicitly marked as a supplied value requiring payroll-specialist confirmation against Decreto 1072. Existing and newly added companies must call the initialization operation explicitly; migrations do not create company-owned defaults.
| Payroll rules | `GET /api/v1/companies/{companyId}/payroll-rules` · `POST /api/v1/companies/{companyId}/payroll-rules` · `GET /api/v1/companies/{companyId}/payroll-rules/{ruleId}` · `PUT /api/v1/companies/{companyId}/payroll-rules/{ruleId}` · `DELETE /api/v1/companies/{companyId}/payroll-rules/{ruleId}` |
| Statutory payroll | `GET /api/v1/companies/{companyId}/statutory-payroll` · `GET /api/v1/companies/{companyId}/statutory-payroll/readiness` · `POST /api/v1/companies/{companyId}/statutory-payroll/enable` · `POST /api/v1/companies/{companyId}/statutory-payroll/disable` |
| Contribution-base classifications | `GET /api/v1/companies/{companyId}/statutory-payroll/contribution-base-classifications` · `POST /api/v1/companies/{companyId}/statutory-payroll/contribution-base-classifications` · `DELETE /api/v1/companies/{companyId}/statutory-payroll/contribution-base-classifications/{classificationId}` |
| Payroll adjustments | `GET /api/v1/companies/{companyId}/adjustments?periodId={id}` · `POST /api/v1/companies/{companyId}/adjustments` · `GET /api/v1/companies/{companyId}/adjustments/{adjustmentId}` · `PUT /api/v1/companies/{companyId}/adjustments/{adjustmentId}` (not for commission/holiday-premium rows) · `DELETE /api/v1/companies/{companyId}/adjustments/{adjustmentId}` |
| Commissions | `POST /api/v1/companies/{companyId}/adjustments/commissions` · `PUT .../adjustments/commissions/{adjustmentId}` (cancel via the adjustment `DELETE`). Payroll/Administrator only. Item `COMMISSION` ("Comisiones"), period-specific earning; base salary untouched; contribution-base treatment comes only from the company's pay-item classification |
| Holiday premium | `POST /api/v1/companies/{companyId}/adjustments/holiday-premiums` (`employeeId`, `payrollPeriodId`, `holidayDate`, `reason?`). Payroll/Administrator only. Item `CO.HOLYDAYS`; amount = `BaseSalary / divisor × rate` from the `HolidayPremium` configuration section (`Divisor`, `Rate`; currently 30 and 0.90: a **user-provided rule pending payroll-specialist validation**; missing/non-positive values block the flow); the date must be an active configured holiday inside the period; the basis, divisor, rate and date are stored on the adjustment |
| Public holidays | `GET /api/v1/companies/{companyId}/public-holidays?year=&month=` (any member) · `POST .../public-holidays` · `DELETE .../public-holidays/{holidayId}` (Payroll/Administrator; soft-deactivate). No holiday list is built in: dates are configured per company with a required official source reference. The Razor page `Holidays` shows the current `America/Bogota` month only |
| Payroll runs | `GET /api/v1/companies/{companyId}/payroll-runs` · `POST /api/v1/companies/{companyId}/payroll-runs` · `GET /api/v1/companies/{companyId}/payroll-runs/{runId}` |
| Run commands | `POST /api/v1/companies/{companyId}/payroll-runs/{runId}/calculate` · `POST .../{runId}/submit` · `POST .../{runId}/approve` · `POST .../{runId}/reject` · `POST .../{runId}/close` · `POST .../{runId}/cancel` |
| Run details | `GET /api/v1/companies/{companyId}/payroll-runs/{runId}/lines` · `GET /api/v1/companies/{companyId}/payroll-runs/{runId}/approvals` |
| Employee vacation | `GET /api/v1/companies/{companyId}/employees/{employeeId}/vacation` · `GET .../{employeeId}/vacation/transactions` · `POST .../{employeeId}/vacation/usage` · `POST .../{employeeId}/vacation/adjustments` |
| Exchange rates | `GET /api/v1/companies/{companyId}/exchange-rates` · `POST /api/v1/companies/{companyId}/exchange-rates` · `GET /api/v1/companies/{companyId}/exchange-rates/{rateId}` · `PUT /api/v1/companies/{companyId}/exchange-rates/{rateId}` · `DELETE /api/v1/companies/{companyId}/exchange-rates/{rateId}` |
| Pay stubs | `GET /api/v1/companies/{companyId}/employees/{employeeId}/pay-stubs` · `GET /api/v1/companies/{companyId}/pay-stubs/{payStubId}` · `GET /api/v1/companies/{companyId}/pay-stubs/{payStubId}/download` |
| Reports | `GET /api/v1/companies/{companyId}/reports/payroll-costs?periodId={id}` · `GET /api/v1/companies/{companyId}/reports/by-representative?periodId={id}&currency=COP` · `GET /api/v1/companies/{companyId}/reports/payroll-costs/export?periodId={id}&format=csv` |
| Audit | `GET /api/v1/companies/{companyId}/audit-events?from={date}&to={date}&entityType={type}` |

For readability, the abbreviated `POST .../{runId}/...` and vacation routes above inherit the full prefix `/api/v1/companies/{companyId}/payroll-runs` or `/api/v1/companies/{companyId}/employees`, respectively.

### Endpoint behavior

- `DELETE` on employees, companies, pay items, and schedules should normally deactivate the record rather than erase payroll history.
- Do not allow deletion of payroll periods or rules already used in a run; return `409 Conflict`.
- `calculate` is repeatable only while the run is in a draft state. Each recalculation should replace the draft snapshot and record the actor/time.
- `approve`, `reject`, `close`, and `cancel` require role checks, state checks, and audit events.
- A closed run is immutable. Corrections use a new adjustment or reversal run.
- Pay stub downloads should use short-lived authorized access and avoid public permanent URLs.

## 6. SOLID implementation notes

- **Single Responsibility:** endpoint modules handle HTTP mapping; validators validate input; application services coordinate one use case/domain area; repositories handle persistence.
- **Open/Closed:** add a new payroll calculation strategy through an interface such as `IPayrollCalculationRule` rather than growing a large conditional service.
- **Liskov Substitution:** implementations of repository/calculation interfaces honor the same contracts and error behavior.
- **Interface Segregation:** keep interfaces focused (for example, `IPayStubGenerator` separate from `IPayStubQueryService`).
- **Dependency Inversion:** application/domain layers define abstractions; infrastructure supplies database, document storage, FX, and payment-provider implementations.
- Validate request DTOs at the boundary and enforce business invariants again in application/domain logic.
- Use a transaction around payroll calculation and state changes; use idempotency keys for payment/export integrations.
- Enforce company scoping in the persistence layer as well as authorization checks to reduce cross-company data exposure.
- Use structured logs, health checks, OpenAPI metadata, and centralized exception handling.

## 7. Dependency Injection, Swagger, and logging

### Dependency Injection

Register application services and infrastructure adapters in their respective composition modules (for example, `ApplicationServiceCollectionExtensions` and `InfrastructureServiceCollectionExtensions`). Use scoped lifetime for request-oriented services, repositories, and EF Core `DbContext`; use singleton only for stateless, thread-safe components and immutable configuration. Avoid injecting concrete infrastructure classes into endpoints or application services.

Typical registrations:

- `IEmployeeService` → `EmployeeService` (scoped)
- `IPayrollRunService` → `PayrollRunService` (scoped)
- `IEmployeeRepository` → `EmployeeRepository` (scoped)
- `IPayrollCalculator` → calculation strategies/dispatcher (scoped or transient, according to dependencies)
- `IAuthService` → `AuthService` (scoped)
- `IRefreshTokenStore` → persistence-backed implementation (scoped)
- `DbContext` → scoped through `AddDbContext`

Use Entity Framework Core 10 with .NET 10 and the matching database-provider package. EF Core 10 is an LTS release aligned with .NET 10. `AddDbContext` registers the context as scoped by default, which fits the usual request/unit-of-work lifecycle in a web API. The database provider remains a project decision. [EF Core 10 release information](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-10.0/whatsnew) · [DbContext lifetime and configuration](https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/)

Keep registration centralized and validate the service provider at startup in development so missing or invalid dependencies are found early.

### Entity Framework Core

Keep the EF Core implementation in `Payroll.Infrastructure`. Define a `PayrollDbContext` with `DbSet<T>` properties for the persistent models, and configure table names, required fields, relationships, indexes, precision, and delete behavior with `IEntityTypeConfiguration<T>` classes. Use explicit decimal precision for money and rates; enforce uniqueness such as employee number per company and pay-period boundaries per schedule. Use restrictive deletes for payroll history and soft deactivation for reference data.

Apply company isolation consistently in queries and writes. EF Core global query filters can provide a safety layer for `CompanyId`, but authorization and explicit company checks are still required; do not rely on filters alone. Add database constraints for important invariants and concurrency tokens for editable data. Run database calls asynchronously and pass cancellation tokens. Avoid parallel operations on one `DbContext` instance.

Use EF Core migrations to version schema changes. Generate and review migrations as part of development/release workflows; do not have every production application instance independently apply migrations at startup. Back up the database before production schema changes. Keep closed payroll runs, their calculation snapshots, approvals, and audit history immutable at the application level.

Use repository interfaces for meaningful domain queries (for example, `IPayrollRunRepository.GetForCalculationAsync`) rather than adding a generic repository that simply duplicates every `DbSet` operation. Application services should coordinate business actions and transactions; persistence details remain in Infrastructure.

### Swagger / OpenAPI

Register OpenAPI/Swagger generation and UI for the API. Add metadata for API title, version, operation summaries, request/response DTOs, validation errors, and authorization requirements. Configure an HTTP Bearer security definition using JWT, then apply the security requirement to protected operations. Mark login and refresh operations as anonymous. Restrict or disable the interactive Swagger UI in production unless access is protected.

### Logging

Use ASP.NET Core `ILogger<T>` with structured message templates. Log request correlation/trace ID, route, status code, duration, company ID, actor ID, and important payroll state transitions. Use centralized exception handling and structured error logs. Do not log credentials, access/refresh tokens, bank/payment details, national identifiers, or full pay-stub contents. Configure retention and access controls for application logs separately from the five-year business-record retention policy.

## 8. Example application bootstrap

The following is a composition sketch, not a complete compilable `Program.cs`; provider and database choices remain project decisions:

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
// Infrastructure registers PayrollDbContext with AddDbContext and the selected provider.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Bind validated issuer, audience, and signing-key settings from secure configuration.
    });
builder.Services.AddAuthorization();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    // Define HTTP Bearer/JWT security and API metadata.
});

var app = builder.Build();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.UseSwagger();
app.UseSwaggerUI();
app.MapDefaultEndpoints();
app.MapAuthEndpoints();
app.MapCompanyEndpoints();
app.MapEmployeeEndpoints();
app.MapPayrollEndpoints();
app.Run();
```

The Aspire AppHost is a separate project and registers the API project and the Razor Pages web project using the Aspire hosting integrations. From the `src` directory, start the full local application with `aspire run`; use `dotnet run --project src/Payroll.AppHost` from the repository root as an alternative. Install the .NET 10 SDK and Aspire CLI, and keep the AppHost SDK and hosting integration package versions aligned. The Aspire CLI documentation describes `aspire run` as the command that builds and starts the AppHost resources and launches the dashboard. [Aspire CLI overview](https://learn.microsoft.com/en-us/dotnet/aspire/cli/overview)

## 9. First implementation sequence

1. Company, membership, employee, team, and pay-schedule setup.
2. Pay periods, payroll-item definitions, and draft payroll runs.
3. Calculation and detail lines, with configurable rule versions.
4. Approval workflow, closing, and immutable pay stubs.
5. Vacation accrual/usage and Colombian rule configuration.
6. Cost reports, representative breakdowns, and COP/USD conversion.
7. Five-year retention and secure deletion/archival workflow.

