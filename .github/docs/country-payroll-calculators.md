# Country payroll calculators

Net pay is calculated per country by `IPayrollCalculator` implementations in `Payroll.Application.Countries`. This is separate from the run-level engine in `Payroll.Application.Calculation` (also named `IPayrollCalculator`, left unchanged).

## Pieces

| Piece | Location | Role |
|---|---|---|
| `PayrollInput` + `ColombiaPayrollInput`, `EcuadorPayrollInput` | Application | Shared inputs (effective date, salary, contribution base, other earnings, other deductions) plus country-only inputs |
| `PayrollResult`, `PayrollDeduction`, `EmployerContribution` | Application | Itemized, auditable output; employer costs are reported apart from employee deductions and net pay |
| `CountryPayrollCalculator<TInput>` | Application | Validation, rounding, earnings, aggregation, result creation. Country-agnostic |
| `ICountryPayrollRulesProvider` | Application | Returns a rule by country, rule code, jurisdiction and effective date |
| `PayrollCalculatorResolver` | Application | Picks the calculator by ISO country code from all registered `IPayrollCalculator`s; no `switch` |
| `CountryPayrollRule` + `CountryPayrollRulesProvider` | Domain / Infrastructure | Global, effective-dated, versioned rules in table `country_payroll_rules` |

## Rules

- Rates are data, not code. A rule has `CountryCode`, `RuleCode`, `Jurisdiction` (default `NATIONAL`), `ParametersJson` (for example `{"rate": 0.04}`, a fraction), `EffectiveFrom`, optional `EffectiveTo`, `Version`, `SourceReference`.
- Lookup is exact-date. If no active rule covers the date, the calculation fails with `MissingConfigurationException` (HTTP 422); no other date's rate is used. If versions overlap, the highest version wins.
- To change a rate, add a new version with a new `EffectiveFrom`; close the old one with `EffectiveTo`.
- Currency and rounding are per country (`ColombiaPayrollOptions` = COP, 0 decimals; `EcuadorPayrollOptions` = USD, 2 decimals), rounding away from zero. Override with `services.Configure<ColombiaPayrollOptions>(...)`. Each deduction is rounded first and totals are sums of the rounded amounts.
- Seed rules are placeholders (`SourceReference` says so) and must be confirmed before production use.

## Add a country (no existing file changes)

1. Add input: `public sealed record XxPayrollInput(...) : PayrollInput(...)` with only that country's fields.
2. Add options: `public sealed class XxPayrollOptions() : CountryPayrollOptions("XX", "CUR", decimals);`
3. Add calculator: derive from `CountryPayrollCalculator<XxPayrollInput>`, override `CalculateEmployeeDeductionsAsync` (use `RateDeductionAsync` for rate-based rules), optionally `Validate` and `CalculateEmployerContributionsAsync`.
4. Add rule data: a migration (or admin tooling) inserting `country_payroll_rules` rows for your rule codes.
5. Register: `services.AddCountryCalculator<XxPayrollCalculator, XxPayrollOptions>();`

The resolver, base class and other countries are untouched. Registering two calculators for one country throws `DuplicateCountryCalculatorException`; an unknown code throws `UnsupportedCountryException` (HTTP 422).

## Example

```csharp
// CompanyNetPayService: authorize, read company.CountryCode, resolve, calculate.
var company = await companies.GetByIdAsync(companyId, ct);
var calculator = resolver.Resolve(company.CountryCode);   // "CO" -> ColombiaPayrollCalculator
var result = await calculator.CalculateAsync(
    new ColombiaPayrollInput(new DateOnly(2025, 6, 1), Salary: 2_000_000m, ContributionBase: 1_800_000m), ct);
// result.NetPay, result.EmployeeDeductions (itemized, with rule version and source)
```

Inject `ICompanyNetPayService` to do this with the Payroll/Administrator role check included.

## Unresolved requirements (confirm with qualified payroll specialists)

- Verify the seeded rates and their effective dates; no legal rate is hard-coded.
- Colombia pension solidarity: eligibility threshold, tiers and rule data are not defined. It is applied only when `PensionSolidarityApplicable` is true and its rule `CO.PENSION_SOLIDARITY_EMPLOYEE` exists.
- Colombia/Ecuador contribution-base caps and floors, exemptions and thresholds.
- Ecuador income-tax withholding is an input amount; its calculation is not implemented.
- Employer contributions are not calculated (the result field exists and is empty).
- Behavior when deductions exceed earnings: currently rejected.
- Payroll periods (weekly/biweekly/monthly) are not yet applied to these calculators.
