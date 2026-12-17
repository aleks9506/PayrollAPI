using Payroll.Application.Common;
using Payroll.Domain.Entities;

namespace Payroll.Application.Abstractions;

public interface IBenefitsRepository
{
    Task<BenefitItem?> GetItemAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<BenefitItem?> GetItemByCodeAsync(Guid companyId, string code, CancellationToken ct);
    Task<PagedResult<BenefitItem>> ListItemsAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task AddItemAsync(BenefitItem item, CancellationToken ct);
    Task<BenefitConfiguration?> GetConfigurationAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<BenefitConfiguration>> ListConfigurationsAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<IReadOnlyList<BenefitConfiguration>> ListEffectiveConfigurationsAsync(Guid companyId, DateOnly date, CancellationToken ct);
    Task<bool> ConfigurationOverlapsAsync(Guid companyId, Guid benefitItemId, DateOnly from, DateOnly? to, Guid? excludeId, CancellationToken ct);
    Task AddConfigurationAsync(BenefitConfiguration configuration, CancellationToken ct);
    Task<PagedResult<EmployeeBenefitAssociation>> ListAssociationsAsync(Guid companyId, Guid? employeeId, PageRequest page, CancellationToken ct);
    Task<IReadOnlyList<EmployeeBenefitAssociation>> ListEffectiveAssociationsAsync(Guid companyId, DateOnly date, CancellationToken ct);
    Task AddAssociationAsync(EmployeeBenefitAssociation association, CancellationToken ct);
    Task<EmployeeBenefitAssociation?> GetAssociationAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<ArlRiskClass>> ListRiskClassesAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<ArlRiskClass?> GetRiskClassAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<bool> EmployeeRiskClassOverlapsAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly? to, Guid? excludeId, CancellationToken ct);
    Task AddRiskClassAsync(ArlRiskClass riskClass, CancellationToken ct);
    Task<IReadOnlyList<EmployeeArlRiskClass>> ListEffectiveEmployeeRiskClassesAsync(Guid companyId, DateOnly date, CancellationToken ct);
    Task AddEmployeeRiskClassAsync(EmployeeArlRiskClass association, CancellationToken ct);
    Task<EmployeeArlRiskClass?> GetEmployeeRiskClassAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<EmployeeArlRiskClass>> ListEmployeeRiskClassesAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<bool> EmployeeBenefitAssociationExistsAsync(Guid companyId, Guid employeeId, Guid benefitItemId, DateOnly effectiveFrom, CancellationToken ct);
}

public sealed record BenefitCalculationInput(
    Guid EmployeeId, decimal BaseSalary, decimal GrossEarnings, decimal Rate, decimal FixedAmount,
    BenefitCalculationMethod Method, BenefitCalculationBase Base);

public interface IBenefitAccrualCalculator
{
    decimal Calculate(BenefitCalculationInput input);
}
