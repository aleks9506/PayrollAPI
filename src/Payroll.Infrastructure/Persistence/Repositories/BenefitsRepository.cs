using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Domain.Entities;

namespace Payroll.Infrastructure.Persistence.Repositories;

internal sealed class BenefitsRepository(PayrollDbContext db) : IBenefitsRepository
{
    public Task<BenefitItem?> GetItemAsync(Guid c, Guid id, CancellationToken ct) => db.BenefitItems.FirstOrDefaultAsync(x => x.CompanyId == c && x.Id == id, ct);
    public Task<BenefitItem?> GetItemByCodeAsync(Guid c, string code, CancellationToken ct) => db.BenefitItems.FirstOrDefaultAsync(x => x.CompanyId == c && x.Code == code, ct);
    public Task<PagedResult<BenefitItem>> ListItemsAsync(Guid c, PageRequest p, CancellationToken ct) => db.BenefitItems.AsNoTracking().Where(x => x.CompanyId == c).OrderBy(x => x.Code).ToPagedAsync(p, ct);
    public async Task AddItemAsync(BenefitItem x, CancellationToken ct) => await db.BenefitItems.AddAsync(x, ct);
    public Task<BenefitConfiguration?> GetConfigurationAsync(Guid c, Guid id, CancellationToken ct) => db.BenefitConfigurations.FirstOrDefaultAsync(x => x.CompanyId == c && x.Id == id, ct);
    public Task<PagedResult<BenefitConfiguration>> ListConfigurationsAsync(Guid c, PageRequest p, CancellationToken ct) => db.BenefitConfigurations.AsNoTracking().Where(x => x.CompanyId == c).OrderBy(x => x.BenefitItemId).ThenByDescending(x => x.EffectiveFrom).ToPagedAsync(p, ct);
    public async Task<IReadOnlyList<BenefitConfiguration>> ListEffectiveConfigurationsAsync(Guid c, DateOnly d, CancellationToken ct) => await db.BenefitConfigurations.AsNoTracking().Where(x => x.CompanyId == c && x.IsActive && x.EffectiveFrom <= d && (x.EffectiveTo == null || x.EffectiveTo >= d)).ToListAsync(ct);
    public Task<bool> ConfigurationOverlapsAsync(Guid c, Guid itemId, DateOnly from, DateOnly? to, Guid? excludeId, CancellationToken ct) => db.BenefitConfigurations.AnyAsync(x => x.CompanyId == c && x.BenefitItemId == itemId && x.IsActive && x.Id != excludeId && x.EffectiveFrom <= (to ?? DateOnly.MaxValue) && (x.EffectiveTo == null || x.EffectiveTo >= from), ct);
    public async Task AddConfigurationAsync(BenefitConfiguration x, CancellationToken ct) => await db.BenefitConfigurations.AddAsync(x, ct);
    public Task<PagedResult<EmployeeBenefitAssociation>> ListAssociationsAsync(Guid c, Guid? employeeId, PageRequest p, CancellationToken ct)
    {
        var q = db.EmployeeBenefitAssociations.AsNoTracking().Where(x => x.CompanyId == c);
        if (employeeId is not null) q = q.Where(x => x.EmployeeId == employeeId);
        return q.OrderBy(x => x.EmployeeId).ThenByDescending(x => x.EffectiveFrom).ToPagedAsync(p, ct);
    }
    public async Task<IReadOnlyList<EmployeeBenefitAssociation>> ListEffectiveAssociationsAsync(Guid c, DateOnly d, CancellationToken ct) => await db.EmployeeBenefitAssociations.AsNoTracking().Where(x => x.CompanyId == c && x.IsActive && x.EffectiveFrom <= d && (x.EffectiveTo == null || x.EffectiveTo >= d)).ToListAsync(ct);
    public async Task AddAssociationAsync(EmployeeBenefitAssociation x, CancellationToken ct) => await db.EmployeeBenefitAssociations.AddAsync(x, ct);
    public Task<EmployeeBenefitAssociation?> GetAssociationAsync(Guid c, Guid id, CancellationToken ct) => db.EmployeeBenefitAssociations.FirstOrDefaultAsync(x => x.CompanyId == c && x.Id == id, ct);
    public Task<PagedResult<ArlRiskClass>> ListRiskClassesAsync(Guid c, PageRequest p, CancellationToken ct) => db.ArlRiskClasses.AsNoTracking().Where(x => x.CompanyId == c).OrderBy(x => x.Code).ToPagedAsync(p, ct);
    public Task<ArlRiskClass?> GetRiskClassAsync(Guid c, Guid id, CancellationToken ct) => db.ArlRiskClasses.FirstOrDefaultAsync(x => x.CompanyId == c && x.Id == id, ct);
    public async Task AddRiskClassAsync(ArlRiskClass x, CancellationToken ct) => await db.ArlRiskClasses.AddAsync(x, ct);
    public async Task<IReadOnlyList<EmployeeArlRiskClass>> ListEffectiveEmployeeRiskClassesAsync(Guid c, DateOnly d, CancellationToken ct) => await db.EmployeeArlRiskClasses.AsNoTracking().Where(x => x.CompanyId == c && x.IsActive && x.EffectiveFrom <= d && (x.EffectiveTo == null || x.EffectiveTo >= d)).ToListAsync(ct);
    public async Task AddEmployeeRiskClassAsync(EmployeeArlRiskClass x, CancellationToken ct) => await db.EmployeeArlRiskClasses.AddAsync(x, ct);
    public Task<EmployeeArlRiskClass?> GetEmployeeRiskClassAsync(Guid c, Guid id, CancellationToken ct) => db.EmployeeArlRiskClasses.FirstOrDefaultAsync(x => x.CompanyId == c && x.Id == id, ct);
    public Task<PagedResult<EmployeeArlRiskClass>> ListEmployeeRiskClassesAsync(Guid c, PageRequest p, CancellationToken ct) => db.EmployeeArlRiskClasses.AsNoTracking().Where(x => x.CompanyId == c).OrderBy(x => x.EmployeeId).ThenByDescending(x => x.EffectiveFrom).ToPagedAsync(p, ct);
    public Task<bool> EmployeeBenefitAssociationExistsAsync(Guid c, Guid employeeId, Guid itemId, DateOnly from, CancellationToken ct) => db.EmployeeBenefitAssociations.AnyAsync(x => x.CompanyId == c && x.EmployeeId == employeeId && x.BenefitItemId == itemId && x.EffectiveFrom == from, ct);
    public Task<bool> EmployeeRiskClassOverlapsAsync(Guid c, Guid employeeId, DateOnly from, DateOnly? to, Guid? excludeId, CancellationToken ct) => db.EmployeeArlRiskClasses.AnyAsync(x => x.CompanyId == c && x.EmployeeId == employeeId && x.IsActive && x.Id != excludeId && x.EffectiveFrom <= (to ?? DateOnly.MaxValue) && (x.EffectiveTo == null || x.EffectiveTo >= from), ct);
}
