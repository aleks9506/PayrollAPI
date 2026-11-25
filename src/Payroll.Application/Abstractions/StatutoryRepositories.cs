using Payroll.Application.Common;
using Payroll.Domain.Entities;

namespace Payroll.Application.Abstractions;

public interface IStatutoryConfigurationRepository
{
    Task<CompanyStatutoryConfiguration?> GetAsync(Guid companyId, string countryCode, CancellationToken ct);
    Task AddAsync(CompanyStatutoryConfiguration configuration, CancellationToken ct);

    Task<PayItemContributionBaseClassification?> GetClassificationAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<PayItemContributionBaseClassification>> ListClassificationsAsync(
        Guid companyId, string countryCode, Guid? itemDefinitionId, PageRequest page, CancellationToken ct);
    Task<IReadOnlyList<PayItemContributionBaseClassification>> ListEffectiveClassificationsAsync(
        Guid companyId, string countryCode, DateOnly date, CancellationToken ct);
    Task<bool> ClassificationOverlapsAsync(
        Guid companyId, Guid itemDefinitionId, string countryCode, string baseCategory, DateOnly from, DateOnly? to, CancellationToken ct);
    Task AddClassificationAsync(PayItemContributionBaseClassification classification, CancellationToken ct);
}
