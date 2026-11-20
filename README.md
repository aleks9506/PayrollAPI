# Payroll API

Initial design for a web-based payroll application for Colombia. The project is intended to launch with one company and support additional companies later, with company-level data isolation and permissions.

## Project documentation

- [API and data model design](payroll-api-design.md): entities, application services, CRUD methods, REST endpoints, authentication, persistence, and payroll workflows.
- [Copilot instructions](payroll-copilot-instructions.md): architecture conventions, backend and React frontend development, Aspire, and security.

## Proposed technology stack

- **Backend:** .NET 10, ASP.NET Core Minimal API, layered architecture, and SOLID principles.
- **Persistence:** Entity Framework Core 10; database provider to be determined.
- **Frontend:** React, TypeScript, and Vite.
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

## Planned architecture

    src/
      Payroll.sln
      Payroll.AppHost/
      Payroll.ServiceDefaults/
      Payroll.ApiService/
      Payroll.Application/
      Payroll.Domain/
      Payroll.Infrastructure/
      payroll-web/

- **AppHost:** runs and connects the API, React/Vite application, and configured infrastructure resources.
- **ServiceDefaults:** shares health checks, OpenTelemetry, service discovery, and resilient HTTP configuration.
- **Api:** defines Minimal API endpoints, authentication/authorization, Swagger, and middleware.
- **Application:** contains interfaces, DTOs, validation, and use cases.
- **Domain:** contains entities and business rules.
- **Infrastructure:** implements EF Core, repositories, migrations, and integrations.
- **payroll-web:** contains the React interface and API client.

## Running locally

After the solution scaffold has been created and the .NET 10 SDK and Aspire CLI are installed, start from the src directory:

    aspire run

To build the solution from the repository root:

    dotnet build src\Payroll.sln

This folder currently contains design documents. The commands above match the proposed structure and will be available once the projects have been created.

## Security and data

- Every query and operation must verify the company scope and the authenticated user's permissions.
- Do not store secrets, signing keys, passwords, or connection strings in the repository or in public frontend variables.
- Do not include salaries, bank details, personal identification numbers, JWTs, or pay stub contents in logs.
- Payroll closeouts and their approvals must preserve history; corrections to closed payroll runs must use explicit operations.
- Review data retention and deletion requirements with specialists before deployment.

