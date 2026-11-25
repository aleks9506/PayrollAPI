namespace Payroll.Domain.Common;

public abstract class Entity
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
}

/// <summary>Entity owned by a company. Every query and write must be scoped by <see cref="CompanyId"/>.</summary>
public abstract class CompanyEntity : Entity
{
    public Guid CompanyId { get; init; }
}
