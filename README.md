# Payroll API

Initial design for a web-based payroll application for Colombia. The project is intended to launch with one company and support additional companies later, with company-level data isolation and permissions.

## Project documentation

- [API and data model design](payroll-api-design.md): entities, application services, CRUD methods, REST endpoints, authentication, persistence, and payroll workflows.
- [Copilot instructions](payroll-copilot-instructions.md): architecture conventions, backend and Razor Pages web development, Aspire, and security.
- [Country payroll calculators](.github/docs/country-payroll-calculators.md): per-country net-pay calculation, effective-dated rules, and how to add a country.

## Proposed technology stack

- **Backend:** .NET 10, ASP.NET Core Minimal API, layered architecture, and SOLID principles.
- **Persistence:** Entity Framework Core 10; database provider to be determined.
- **Frontend:** ASP.NET Core Razor Pages (server-side), calling the API through a typed client.
- **Local orchestration and observability:** .NET Aspire.
- **Authentication:** JWT Bearer, with short-lived access tokens and revocable refresh tokens.
- **API documentation:** Swagger/OpenAPI.
- **Logging and telemetry:** structured ILogger<T> logging and OpenTelemetry through Aspire Service Defaults.

## Initial scope

- Weekly, biweekly, and monthly payroll periods.
- Configurable salaries, commissions, allowances, contributions, and benefits.
- Vacation entitlement according to the Colombian legal rules applicable to each period.
- Payroll calculation, review, approval, closeout, and pay stubs.
- Cost reports by company, period, team, and representative; COP as the base currency, with optional conversion to USD.
- Five-year information retention, subject to validation against applicable Colombian requirements.

Formulas, rates, withholdings, benefits, and official formats must be validated with specialists before the system is used in production. Rules should be effective-dated and should not be hard-coded as fixed values in the UI or in logic that is difficult to update.

### Country-calculator integration

Payroll runs support explicit, per-company and per-country statutory payroll opt-in. Existing companies continue using their existing payroll-item calculation until an authorized Administrator enables statutory payroll.

- Colombia and Ecuador calculators are resolved by ISO country code through registered implementations; no country switch is used.
- Contribution bases are country-specific and effective-dated. Pay items are classified separately for Colombia health, Colombia pension, and Ecuador IESS. Gross earnings are never an implicit fallback.
- Colombia statutory payroll itemizes employee health (4%) and pension (4%) deductions separately from employer health (8.5%) and pension (12%) contributions. Employer lines increase total employer cost and never reduce employee net pay.
- Enabling statutory payroll requires effective country rules, required `CountryStatutory` deduction and employer-contribution pay items, and complete contribution-base classifications. Missing configuration blocks calculation.
- Statutory rules, classifications, warnings, and calculator results are retained in the payroll-run snapshot. Legal rates and classifications require qualified payroll-specialist confirmation.

The API exposes configuration and readiness operations under `/api/v1/companies/{companyId}/statutory-payroll`, including `readiness`, `enable`, `disable`, and contribution-base classification management.

### Commissions and holiday premium

- **Commissions** (`POST/PUT /adjustments/commissions`): a period-specific `Comisiones` earning (item `COMMISSION`) that never changes the employee's base salary. Whether it counts toward a statutory contribution base is decided only by the pay-item classification; if unclassified, calculation is blocked when statutory payroll is enabled.
- **Holiday premium** (`POST /adjustments/holiday-premiums`, Razor page *Payroll → Holiday premium*): item `CO.HOLYDAYS`, amount `BaseSalary / 30 × 0.90` (decimal, COP rounding) read from the `HolidayPremium` configuration section (`Divisor`, `Rate`; in `Payroll.ApiService\appsettings.json`, no code defaults). Each premium stores the values used, so changing them never alters existing adjustments. The formula is a **user-provided business rule that needs payroll-specialist validation**, not verified law.
- **Holiday calendar** (`/public-holidays`): no holiday list ships with the app. Payroll/Administrator users configure each date with an official source reference; the API accepts a premium only for an active configured holiday inside the period.
- Both flows require Payroll or Administrator, an open period, and no submitted/approved/closed run; every change is audited.

### Benefits and ARL

Benefits are company-scoped, effective-dated configuration. A benefit item points to an existing employer-contribution or statutory-benefit payroll item, and each configuration chooses either a percentage of base salary/gross earnings or a fixed amount. Employee associations are required before the benefit is included in a payroll run; employer benefit lines are separate from employee deductions and net pay.

ARL risk classes are maintained as a company catalog with a configurable rate, source reference, benefit item, and effective-dated employee association. The calculation uses `eligible earning lines × configured ARL rate / 100`, rounded to two decimals, and records the risk-class source and effective window in the payroll line details and run snapshot.

The administrator-only `POST /api/v1/companies/{companyId}/benefits/initialize-defaults` operation is repeatable and creates missing Colombian defaults without changing existing records: ARL I `0.522%`, II `1.044%`, III `2.436%`, IV `4.350%`, V `6.960%`; Caja de Compensación Familiar `4%`; and severance interest `1%`. ARL classes are cataloged but are not assigned automatically because employee risk classification is company-specific. The operation associates the CCF and severance-interest defaults with currently active employees; rerun it after adding employees. The ARL rates are documented from the supplied VUE/UGPP employer guidance source: https://www.vue.gov.co/tramites-y-consultas/orientacion-empleadores-liquidacion-aportes-al-sps. The Decreto 1072 reference is recorded for the supplied severance-interest default and requires payroll-specialist confirmation: https://www.serviciodeempleo.gov.co/normatividad/decreto-unico-del-sector-trabajo/.

Benefits management is available at `/api/v1/companies/{companyId}/benefits` and in the top-level **Benefits** navigation menu. The schema migration `20261215181506_AddBenefitsAndArl` creates the catalog, effective-dated configuration, employee associations, ARL catalog, and ARL employee association tables. Apply it through the normal reviewed EF migration deployment process; application startup does not apply production migrations.

## Planned architecture

    src/
      Payroll.sln
      Payroll.AppHost/
      Payroll.ServiceDefaults/
      Payroll.ApiService/
      Payroll.Application/
      Payroll.Domain/
      Payroll.Infrastructure/
      Payroll.Web/

- **AppHost:** runs and connects the API, the Razor Pages web application, and configured infrastructure resources. The web app waits for the API and reaches it through Aspire service discovery.
- **ServiceDefaults:** shares health checks, OpenTelemetry, service discovery, and resilient HTTP configuration.
- **Api:** defines Minimal API endpoints, authentication/authorization, Swagger, and middleware.
- **Application:** contains interfaces, DTOs, validation, and use cases.
- **Domain:** contains entities and business rules.
- **Infrastructure:** implements EF Core, repositories, migrations, and integrations.
- **Web:** ASP.NET Core Razor Pages UI (`Payroll.Web`) with a typed API client and a server-side session; tokens never reach the browser. Contains no payroll logic or database access.

## Running locally

After the .NET 10 SDK and Aspire CLI are installed, start from the src directory:

    aspire run

The AppHost starts `apiservice` and then `webfrontend` (Razor Pages); open the web endpoint shown in the Aspire dashboard and sign in. To run the web app on its own, set `Api:BaseAddress` to the API URL.

To build the solution from the repository root:

    dotnet build src\Payroll.sln

Sessions are stored in PostgreSQL (`web_sessions`, managed by the API's `/api/v1/web-sessions` endpoints), so they survive restarts and are shared by every web instance. Each row has a sliding `LifetimeMinutes` (default 1440 = 24 hours, editable per row); expired and long-revoked rows are purged hourly. Tokens are encrypted with ASP.NET Data Protection (keys in the `DataProtectionKeys` table) and the session id is stored only as a SHA-256 hash. The web app and the API must share the secret `WebSessions:ServiceKey` (Aspire generates and injects it; outside Aspire set the `WebSessions__ServiceKey` environment variable on both). Optional: `Session:LifetimeMinutes` on the web app sets the lifetime of new sessions (default 1440, max 10080).

## Security and data

- Every query and operation must verify the company scope and the authenticated user's permissions.
- Do not store secrets, signing keys, passwords, or connection strings in the repository or in web configuration files.
- Do not include salaries, bank details, personal identification numbers, JWTs, or pay stub contents in logs.
- Payroll closeouts and their approvals must preserve history; corrections to closed payroll runs must use explicit operations.
- Review data retention and deletion requirements with specialists before deployment.

