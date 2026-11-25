using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Domain.Entities;

namespace Payroll.Infrastructure.Persistence.Repositories;

internal sealed class StatutoryConfigurationRepository(PayrollDbContext db) : IStatutoryConfigurationRepository
{
    public Task<CompanyStatutoryConfiguration?> GetAsync(Guid companyId, string countryCode, CancellationToken ct) =>
        db.CompanyStatutoryConfigurations.FirstOrDefaultAsync(
            c => c.CompanyId == companyId && c.CountryCode == countryCode, ct);

    public async Task AddAsync(CompanyStatutoryConfiguration configuration, CancellationToken ct) =>
        await db.CompanyStatutoryConfigurations.AddAsync(configuration, ct);

    public Task<PayItemContributionBaseClassification?> GetClassificationAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.PayItemContributionBaseClassifications.FirstOrDefaultAsync(
            c => c.CompanyId == companyId && c.Id == id, ct);

    public Task<PagedResult<PayItemContributionBaseClassification>> ListClassificationsAsync(
        Guid companyId, string countryCode, Guid? itemDefinitionId, PageRequest page, CancellationToken ct)
    {
        var query = db.PayItemContributionBaseClassifications.AsNoTracking()
            .Where(c => c.CompanyId == companyId && c.CountryCode == countryCode);
        if (itemDefinitionId is not null)
        {
            query = query.Where(c => c.ItemDefinitionId == itemDefinitionId);
        }

        return query.OrderBy(c => c.ItemDefinitionId).ThenBy(c => c.BaseCategory)
            .ThenByDescending(c => c.EffectiveFrom).ToPagedAsync(page, ct);
    }

    public async Task<IReadOnlyList<PayItemContributionBaseClassification>> ListEffectiveClassificationsAsync(
        Guid companyId, string countryCode, DateOnly date, CancellationToken ct) =>
        await db.PayItemContributionBaseClassifications.AsNoTracking()
            .Where(c => c.CompanyId == companyId && c.CountryCode == countryCode
                && c.IsActive && c.EffectiveFrom <= date
                && (c.EffectiveTo == null || c.EffectiveTo >= date))
            .ToListAsync(ct);

    public Task<bool> ClassificationOverlapsAsync(
        Guid companyId, Guid itemDefinitionId, string countryCode, string baseCategory,
        DateOnly from, DateOnly? to, CancellationToken ct) =>
        db.PayItemContributionBaseClassifications.AnyAsync(c =>
            c.CompanyId == companyId && c.ItemDefinitionId == itemDefinitionId
            && c.CountryCode == countryCode && c.BaseCategory == baseCategory && c.IsActive
            && c.EffectiveFrom <= (to ?? DateOnly.MaxValue)
            && (c.EffectiveTo == null || c.EffectiveTo >= from), ct);

    public async Task AddClassificationAsync(PayItemContributionBaseClassification classification, CancellationToken ct) =>
        await db.PayItemContributionBaseClassifications.AddAsync(classification, ct);
}
