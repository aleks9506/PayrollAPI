using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Services;

namespace Payroll.ApiService.Endpoints;

internal static class StatutoryPayrollEndpoints
{
    public static void MapStatutoryPayrollEndpoints(this RouteGroupBuilder api)
    {
        var statutory = api.MapGroup("/companies/{companyId:guid}/statutory-payroll")
            .WithTags("Statutory payroll");

        statutory.MapGet("/", async (
            Guid companyId, IStatutoryConfigurationService service, CancellationToken ct) =>
            TypedResults.Ok(await service.GetAsync(companyId, ct)));

        statutory.MapGet("/readiness", async (
            Guid companyId, DateOnly? asOf, IStatutoryConfigurationService service, CancellationToken ct) =>
            TypedResults.Ok(await service.GetReadinessAsync(companyId, asOf, ct)));

        statutory.MapPost("/enable", async (
            Guid companyId, EnableStatutoryPayrollRequest request,
            IStatutoryConfigurationService service, CancellationToken ct) =>
            TypedResults.Ok(await service.EnableAsync(companyId, request, ct)));

        statutory.MapPost("/disable", async (
            Guid companyId, IStatutoryConfigurationService service, CancellationToken ct) =>
            TypedResults.Ok(await service.DisableAsync(companyId, ct)));

        var classifications = statutory.MapGroup("/contribution-base-classifications");
        classifications.MapGet("/", async (
            Guid companyId, Guid? itemDefinitionId, [AsParameters] PageRequest page,
            IStatutoryConfigurationService service, CancellationToken ct) =>
            TypedResults.Ok(await service.ListClassificationsAsync(companyId, itemDefinitionId, page, ct)));

        classifications.MapPost("/", async (
            Guid companyId, ContributionBaseClassificationRequest request,
            IStatutoryConfigurationService service, CancellationToken ct) =>
        {
            var created = await service.CreateClassificationAsync(companyId, request, ct);
            return TypedResults.Created(
                $"/api/v1/companies/{companyId}/statutory-payroll/contribution-base-classifications/{created.Id}",
                created);
        });

        classifications.MapDelete("/{classificationId:guid}", async (
            Guid companyId, Guid classificationId,
            IStatutoryConfigurationService service, CancellationToken ct) =>
        {
            await service.DeactivateClassificationAsync(companyId, classificationId, ct);
            return TypedResults.NoContent();
        });
    }
}
