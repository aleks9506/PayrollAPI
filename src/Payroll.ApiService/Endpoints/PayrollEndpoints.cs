using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Services;
using Payroll.Domain.Enums;

namespace Payroll.ApiService.Endpoints;

internal static class PayrollSetupEndpoints
{
    public static void MapPayrollSetupEndpoints(this RouteGroupBuilder api)
    {
        var periods = api.MapGroup("/companies/{companyId:guid}/pay-periods").WithTags("Payroll periods");
        periods.MapGet("/", async (Guid companyId, [AsParameters] PageRequest page, IPayrollPeriodService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, page, ct)));
        periods.MapPost("/", async (Guid companyId, PayrollPeriodRequest request, IPayrollPeriodService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/pay-periods/{created.Id}", created);
        });
        periods.MapGet("/{periodId:guid}", async (Guid companyId, Guid periodId, IPayrollPeriodService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByIdAsync(companyId, periodId, ct)));
        periods.MapPut("/{periodId:guid}", async (Guid companyId, Guid periodId, PayrollPeriodRequest request, IPayrollPeriodService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateAsync(companyId, periodId, request, ct)));
        periods.MapDelete("/{periodId:guid}", async (Guid companyId, Guid periodId, IPayrollPeriodService s, CancellationToken ct) =>
        {
            await s.CancelAsync(companyId, periodId, ct);
            return TypedResults.NoContent();
        });

        var items = api.MapGroup("/companies/{companyId:guid}/pay-items").WithTags("Payroll item definitions");
        items.MapGet("/", async (Guid companyId, [AsParameters] PageRequest page, IPayrollItemDefinitionService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, page, ct)));
        items.MapPost("/", async (Guid companyId, PayrollItemDefinitionRequest request, IPayrollItemDefinitionService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/pay-items/{created.Id}", created);
        });
        items.MapGet("/{itemId:guid}", async (Guid companyId, Guid itemId, IPayrollItemDefinitionService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByIdAsync(companyId, itemId, ct)));
        items.MapPut("/{itemId:guid}", async (Guid companyId, Guid itemId, PayrollItemDefinitionRequest request, IPayrollItemDefinitionService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateAsync(companyId, itemId, request, ct)));
        items.MapDelete("/{itemId:guid}", async (Guid companyId, Guid itemId, IPayrollItemDefinitionService s, CancellationToken ct) =>
        {
            await s.DeactivateAsync(companyId, itemId, ct);
            return TypedResults.NoContent();
        });

        var rules = api.MapGroup("/companies/{companyId:guid}/payroll-rules").WithTags("Payroll rules");
        rules.MapGet("/", async (Guid companyId, string? ruleType, [AsParameters] PageRequest page, IPayrollRuleService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, ruleType, page, ct)));
        rules.MapPost("/", async (Guid companyId, PayrollRuleRequest request, IPayrollRuleService s, CancellationToken ct) =>
        {
            var created = await s.CreateVersionAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/payroll-rules/{created.Id}", created);
        });
        rules.MapGet("/{ruleId:guid}", async (Guid companyId, Guid ruleId, IPayrollRuleService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByIdAsync(companyId, ruleId, ct)));
        rules.MapPut("/{ruleId:guid}", async (Guid companyId, Guid ruleId, PayrollRuleRequest request, IPayrollRuleService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateDraftAsync(companyId, ruleId, request, ct)));
        rules.MapPost("/{ruleId:guid}/publish", async (Guid companyId, Guid ruleId, IPayrollRuleService s, CancellationToken ct) =>
            TypedResults.Ok(await s.PublishAsync(companyId, ruleId, ct)));
        rules.MapDelete("/{ruleId:guid}", async (Guid companyId, Guid ruleId, IPayrollRuleService s, CancellationToken ct) =>
        {
            await s.DeactivateAsync(companyId, ruleId, ct);
            return TypedResults.NoContent();
        });

        var adjustments = api.MapGroup("/companies/{companyId:guid}/adjustments").WithTags("Payroll adjustments");
        adjustments.MapGet("/", async (Guid companyId, Guid? periodId, [AsParameters] PageRequest page, IPayrollAdjustmentService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, periodId, page, ct)));
        adjustments.MapPost("/", async (Guid companyId, PayrollAdjustmentRequest request, IPayrollAdjustmentService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/adjustments/{created.Id}", created);
        });
        adjustments.MapGet("/{adjustmentId:guid}", async (Guid companyId, Guid adjustmentId, IPayrollAdjustmentService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByIdAsync(companyId, adjustmentId, ct)));
        adjustments.MapPut("/{adjustmentId:guid}", async (Guid companyId, Guid adjustmentId, PayrollAdjustmentRequest request, IPayrollAdjustmentService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateAsync(companyId, adjustmentId, request, ct)));
        adjustments.MapDelete("/{adjustmentId:guid}", async (Guid companyId, Guid adjustmentId, IPayrollAdjustmentService s, CancellationToken ct) =>
        {
            await s.CancelAsync(companyId, adjustmentId, ct);
            return TypedResults.NoContent();
        });
        adjustments.MapPost("/commissions", async (Guid companyId, CommissionRequest request, ICommissionService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/adjustments/{created.Id}", created);
        });
        adjustments.MapPut("/commissions/{adjustmentId:guid}", async (Guid companyId, Guid adjustmentId, CommissionRequest request, ICommissionService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateAsync(companyId, adjustmentId, request, ct)));
        adjustments.MapPost("/holiday-premiums", async (Guid companyId, HolidayPremiumRequest request, IHolidayPremiumService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/adjustments/{created.Id}", created);
        });

        var holidays = api.MapGroup("/companies/{companyId:guid}/public-holidays").WithTags("Public holidays");
        holidays.MapGet("/", async (Guid companyId, int year, int month, IPublicHolidayService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, year, month, ct)));
        holidays.MapPost("/", async (Guid companyId, PublicHolidayRequest request, IPublicHolidayService s, CancellationToken ct) =>
        {
            var created = await s.AddAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/public-holidays?year={created.Date.Year}&month={created.Date.Month}", created);
        });
        holidays.MapDelete("/{holidayId:guid}", async (Guid companyId, Guid holidayId, IPublicHolidayService s, CancellationToken ct) =>
        {
            await s.DeactivateAsync(companyId, holidayId, ct);
            return TypedResults.NoContent();
        });
        holidays.MapPost("/sync-calendar", async (Guid companyId, int year, int month, IPublicHolidayService s, CancellationToken ct) =>
        {
            var synced = await s.SyncFromCalendarAsync(companyId, year, month, ct);
            return TypedResults.Ok(synced);
        });
    }

}

internal static class BenefitsEndpoints
    {
        public static void MapBenefitsEndpoints(this RouteGroupBuilder api)
        {
            var b = api.MapGroup("/companies/{companyId:guid}/benefits").WithTags("Benefits");
            b.MapGet("/items", async (Guid companyId, [AsParameters] PageRequest p, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.ListItemsAsync(companyId, p, ct)));
            b.MapPost("/items", async (Guid companyId, BenefitItemRequest r, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.CreateItemAsync(companyId, r, ct)));
            b.MapPut("/items/{id:guid}", async (Guid companyId, Guid id, BenefitItemRequest r, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.UpdateItemAsync(companyId, id, r, ct)));
            b.MapDelete("/items/{id:guid}", async (Guid companyId, Guid id, IBenefitsService s, CancellationToken ct) => { await s.DeactivateItemAsync(companyId, id, ct); return TypedResults.NoContent(); });
            b.MapPost("/items/{id:guid}/status", async (Guid companyId, Guid id, SetBenefitItemStatusRequest r, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.SetItemStatusAsync(companyId, id, r.IsActive, ct)));
            b.MapGet("/configurations", async (Guid companyId, [AsParameters] PageRequest p, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.ListConfigurationsAsync(companyId, p, ct)));
            b.MapPost("/configurations", async (Guid companyId, BenefitConfigurationRequest r, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.CreateConfigurationAsync(companyId, r, ct)));
            b.MapPut("/configurations/{id:guid}", async (Guid companyId, Guid id, BenefitConfigurationRequest r, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.UpdateConfigurationAsync(companyId, id, r, ct)));
            b.MapDelete("/configurations/{id:guid}", async (Guid companyId, Guid id, IBenefitsService s, CancellationToken ct) => { await s.DeactivateConfigurationAsync(companyId, id, ct); return TypedResults.NoContent(); });
            b.MapGet("/employee-associations", async (Guid companyId, Guid? employeeId, [AsParameters] PageRequest p, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.ListAssociationsAsync(companyId, employeeId, p, ct)));
            b.MapPost("/employee-associations", async (Guid companyId, EmployeeBenefitAssociationRequest r, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.CreateAssociationAsync(companyId, r, ct)));
            b.MapPut("/employee-associations/{id:guid}", async (Guid companyId, Guid id, EmployeeBenefitAssociationRequest r, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.UpdateAssociationAsync(companyId, id, r, ct)));
            b.MapDelete("/employee-associations/{id:guid}", async (Guid companyId, Guid id, IBenefitsService s, CancellationToken ct) => { await s.DeactivateAssociationAsync(companyId, id, ct); return TypedResults.NoContent(); });
            b.MapGet("/arl-risk-classes", async (Guid companyId, [AsParameters] PageRequest p, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.ListRiskClassesAsync(companyId, p, ct)));
            b.MapPost("/arl-risk-classes", async (Guid companyId, ArlRiskClassRequest r, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.CreateRiskClassAsync(companyId, r, ct)));
            b.MapDelete("/arl-risk-classes/{id:guid}", async (Guid companyId, Guid id, IBenefitsService s, CancellationToken ct) => { await s.DeactivateRiskClassAsync(companyId, id, ct); return TypedResults.NoContent(); });
            b.MapPost("/employee-arl-risk-classes", async (Guid companyId, EmployeeArlRiskClassRequest r, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.CreateEmployeeRiskClassAsync(companyId, r, ct)));
            b.MapGet("/employee-arl-risk-classes", async (Guid companyId, [AsParameters] PageRequest p, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.ListEmployeeRiskClassesAsync(companyId, p, ct)));
            b.MapDelete("/employee-arl-risk-classes/{id:guid}", async (Guid companyId, Guid id, IBenefitsService s, CancellationToken ct) => { await s.DeactivateEmployeeRiskClassAsync(companyId, id, ct); return TypedResults.NoContent(); });
            b.MapPost("/initialize-defaults", async (Guid companyId, IBenefitsService s, CancellationToken ct) => TypedResults.Ok(await s.InitializeDefaultsAsync(companyId, ct)));
            b.MapGet("/allowances", async (Guid companyId, [AsParameters] PageRequest p, IAllowanceService s, CancellationToken ct) => TypedResults.Ok(await s.ListConfigurationsAsync(companyId, p, ct)));
            b.MapPost("/allowances", async (Guid companyId, AllowanceConfigurationRequest r, IAllowanceService s, CancellationToken ct) => TypedResults.Ok(await s.CreateConfigurationAsync(companyId, r, ct)));
            b.MapPut("/allowances/{id:guid}", async (Guid companyId, Guid id, AllowanceConfigurationRequest r, IAllowanceService s, CancellationToken ct) => TypedResults.Ok(await s.UpdateConfigurationAsync(companyId, id, r, ct)));
            b.MapDelete("/allowances/{id:guid}", async (Guid companyId, Guid id, IAllowanceService s, CancellationToken ct) => { await s.DeactivateConfigurationAsync(companyId, id, ct); return TypedResults.NoContent(); });
            b.MapPost("/allowances/initialize-defaults", async (Guid companyId, IAllowanceService s, CancellationToken ct) => TypedResults.Ok(await s.InitializeDefaultsAsync(companyId, ct)));
            b.MapGet("/allowances/eligibility/{employeeId:guid}", async (Guid companyId, Guid employeeId, DateOnly? onDate, IAllowanceService s, CancellationToken ct) =>
                TypedResults.Ok(await s.GetEligibilityAsync(companyId, employeeId, onDate ?? DateOnly.FromDateTime(DateTime.UtcNow), ct)));
    }
}

internal static class PayrollRunEndpoints
{
    public static void MapPayrollRunEndpoints(this RouteGroupBuilder api)
    {
        var runs = api.MapGroup("/companies/{companyId:guid}/payroll-runs").WithTags("Payroll runs");

        runs.MapGet("/", async (Guid companyId, PayrollRunStatus? status, Guid? periodId, [AsParameters] PageRequest page, IPayrollRunService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, status, periodId, page, ct)));
        runs.MapPost("/", async (Guid companyId, CreatePayrollRunRequest request, IPayrollRunService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/payroll-runs/{created.Id}", created);
        });
        runs.MapGet("/{runId:guid}", async (Guid companyId, Guid runId, IPayrollRunService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByIdAsync(companyId, runId, ct)));

        runs.MapPost("/{runId:guid}/calculate", async (Guid companyId, Guid runId, IPayrollRunService s, CancellationToken ct) =>
            TypedResults.Ok(await s.CalculateAsync(companyId, runId, ct)));
        runs.MapPost("/{runId:guid}/submit", async (Guid companyId, Guid runId, IPayrollRunService s, CancellationToken ct) =>
            TypedResults.Ok(await s.SubmitForApprovalAsync(companyId, runId, ct)));
        runs.MapPost("/{runId:guid}/approve", async (Guid companyId, Guid runId, ApprovalCommandRequest request, IApprovalService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ApproveAsync(companyId, runId, request, ct)));
        runs.MapPost("/{runId:guid}/reject", async (Guid companyId, Guid runId, ApprovalCommandRequest request, IApprovalService s, CancellationToken ct) =>
            TypedResults.Ok(await s.RejectAsync(companyId, runId, request, ct)));
        runs.MapPost("/{runId:guid}/close", async (Guid companyId, Guid runId, IPayrollRunService s, CancellationToken ct) =>
            TypedResults.Ok(await s.CloseAsync(companyId, runId, ct)));
        runs.MapPost("/{runId:guid}/cancel", async (Guid companyId, Guid runId, IPayrollRunService s, CancellationToken ct) =>
            TypedResults.Ok(await s.CancelAsync(companyId, runId, ct)));
        runs.MapPost("/{runId:guid}/reopen", async (Guid companyId, Guid runId, IPayrollRunService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ReopenAsync(companyId, runId, ct)));

        runs.MapGet("/{runId:guid}/lines", async (Guid companyId, Guid runId, [AsParameters] PageRequest page, IPayrollRunService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListLinesAsync(companyId, runId, page, ct)));
        runs.MapGet("/{runId:guid}/approvals", async (Guid companyId, Guid runId, IApprovalService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListByRunAsync(companyId, runId, ct)));
    }
}

internal static class OperationsEndpoints
{
    public static void MapOperationsEndpoints(this RouteGroupBuilder api)
    {
        var vacation = api.MapGroup("/companies/{companyId:guid}/employees/{employeeId:guid}").WithTags("Employee vacation");
        vacation.MapGet("/vacation", async (
            Guid companyId, Guid employeeId, DateOnly? asOf, IVacationService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetBalanceAsync(companyId, employeeId, asOf, ct)));
        vacation.MapGet("/vacation/transactions", async (Guid companyId, Guid employeeId, [AsParameters] PageRequest page, IVacationService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListTransactionsAsync(companyId, employeeId, page, ct)));
        vacation.MapPost("/vacation/usage", async (Guid companyId, Guid employeeId, VacationUsageRequest request, IVacationService s, CancellationToken ct) =>
            TypedResults.Ok(await s.RecordUsageAsync(companyId, employeeId, request, ct)));
        vacation.MapPost("/vacation/adjustments", async (Guid companyId, Guid employeeId, VacationAdjustmentRequest request, IVacationService s, CancellationToken ct) =>
            TypedResults.Ok(await s.CreateAdjustmentAsync(companyId, employeeId, request, ct)));
        vacation.MapPost("/vacation/accruals", async (Guid companyId, Guid employeeId, AccrueVacationRequest request, IVacationService s, CancellationToken ct) =>
            TypedResults.Ok(await s.AccrueAsync(companyId, employeeId, request, ct)));

        var entitlements = api.MapGroup("/companies/{companyId:guid}/vacation-entitlements").WithTags("Vacation entitlements");
        entitlements.MapGet("/", async (Guid companyId, [AsParameters] PageRequest page, IVacationEntitlementConfigurationService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, page, ct)));
        entitlements.MapPost("/", async (Guid companyId, CreateVacationEntitlementConfigurationRequest request, IVacationEntitlementConfigurationService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/vacation-entitlements/{created.Id}", created);
        });
        entitlements.MapGet("/{id:guid}", async (Guid companyId, Guid id, IVacationEntitlementConfigurationService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByIdAsync(companyId, id, ct)));
        entitlements.MapPut("/{id:guid}", async (Guid companyId, Guid id, UpdateVacationEntitlementConfigurationRequest request, IVacationEntitlementConfigurationService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateAsync(companyId, id, request, ct)));
        entitlements.MapDelete("/{id:guid}", async (Guid companyId, Guid id, IVacationEntitlementConfigurationService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(companyId, id, ct);
            return TypedResults.NoContent();
        });

        var rates = api.MapGroup("/companies/{companyId:guid}/exchange-rates").WithTags("Exchange rates");
        rates.MapGet("/", async (Guid companyId, [AsParameters] PageRequest page, IExchangeRateService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, page, ct)));
        rates.MapPost("/", async (Guid companyId, ExchangeRateRequest request, IExchangeRateService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/exchange-rates/{created.Id}", created);
        });
        rates.MapGet("/{rateId:guid}", async (Guid companyId, Guid rateId, IExchangeRateService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByIdAsync(companyId, rateId, ct)));
        rates.MapPut("/{rateId:guid}", async (Guid companyId, Guid rateId, ExchangeRateRequest request, IExchangeRateService s, CancellationToken ct) =>
            TypedResults.Ok(await s.UpdateAsync(companyId, rateId, request, ct)));
        rates.MapDelete("/{rateId:guid}", async (Guid companyId, Guid rateId, IExchangeRateService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(companyId, rateId, ct);
            return TypedResults.NoContent();
        });

        var stubs = api.MapGroup("/companies/{companyId:guid}").WithTags("Pay stubs");
        stubs.MapPost("/pay-stubs", async (Guid companyId, GeneratePayStubRequest request, IPayStubService s, CancellationToken ct) =>
        {
            var created = await s.GenerateAsync(companyId, request, ct);
            return TypedResults.Created($"/api/v1/companies/{companyId}/pay-stubs/{created.Id}", created);
        });
        stubs.MapGet("/employees/{employeeId:guid}/pay-stubs", async (Guid companyId, Guid employeeId, [AsParameters] PageRequest page, IPayStubService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListByEmployeeAsync(companyId, employeeId, page, ct)));
        stubs.MapGet("/pay-stubs/{payStubId:guid}", async (Guid companyId, Guid payStubId, IPayStubService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByIdAsync(companyId, payStubId, ct)));
        stubs.MapGet("/pay-stubs/{payStubId:guid}/download", async (Guid companyId, Guid payStubId, IPayStubService s, CancellationToken ct) =>
        {
            var file = await s.DownloadAsync(companyId, payStubId, ct);
            return TypedResults.File(file.Content, file.ContentType, file.FileName);
        });

        var reports = api.MapGroup("/companies/{companyId:guid}/reports").WithTags("Reports");
        reports.MapGet("/payroll-costs", async (Guid companyId, Guid periodId, string? currency, IPayrollReportService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetCostSummaryAsync(companyId, periodId, currency ?? "", ct)));
        reports.MapGet("/by-representative", async (Guid companyId, Guid periodId, string? currency, IPayrollReportService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetByRepresentativeAsync(companyId, periodId, currency ?? "", ct)));
        reports.MapGet("/{reportType}", async (
            Guid companyId, string reportType, Guid periodId, string? currency, Guid? employeeId, Guid? teamId,
            IPayrollReportService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetDetailedAsync(companyId, periodId, reportType, currency ?? "", employeeId, teamId, ct)));
        reports.MapGet("/{reportType}/export", async (
            Guid companyId, string reportType, Guid periodId, string? currency, Guid? employeeId, Guid? teamId, string? format,
            IPayrollReportService s, CancellationToken ct) =>
        {
            var export = await s.ExportDetailedAsync(companyId, periodId, reportType, currency ?? "", employeeId, teamId, format ?? "csv", ct);
            return Results.File(export.Content, export.ContentType, export.FileName);
        });
        reports.MapGet("/payroll-costs/export", async (Guid companyId, Guid periodId, string? currency, string? format, IPayrollReportService s, CancellationToken ct) =>
        {
            if (!string.Equals(format ?? "csv", "csv", StringComparison.OrdinalIgnoreCase))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Unsupported format", detail: "Only 'csv' is supported.");
            }

            var export = await s.ExportCsvAsync(companyId, periodId, currency ?? "", ct);
            return Results.File(export.Content, export.ContentType, export.FileName);
        });

        api.MapGet("/companies/{companyId:guid}/audit-events", async (Guid companyId, DateTime? from, DateTime? to, string? entityType, [AsParameters] PageRequest page, IAuditQueryService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ListAsync(companyId, from, to, entityType, page, ct))).WithTags("Audit");
    }
}
