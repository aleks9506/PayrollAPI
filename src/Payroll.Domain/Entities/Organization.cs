using Payroll.Domain.Common;
using Payroll.Domain.Enums;

namespace Payroll.Domain.Entities;

public sealed class Team : CompanyEntity
{
    public required string Name { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Representative : CompanyEntity
{
    public Guid? TeamId { get; set; }
    public required string Name { get; set; }
    public string? Code { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Department : CompanyEntity
{
    public required string Name { get; set; }
    public required string NameNormalized { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Employee : CompanyEntity
{
    public required string EmployeeNumber { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public string? Email { get; set; }
    public required string JobTitle { get; set; }
    public Guid? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public Guid? TeamId { get; set; }
    public Guid? RepresentativeId { get; set; }
    /// <summary>Optional link to the user account so an Employee-role user can see only their own records.</summary>
    public Guid? UserId { get; set; }
    public DateOnly HireDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public EmploymentStatus EmploymentStatus { get; private set; } = EmploymentStatus.Active;
    public PayType PayType { get; set; }
    public WorkModality WorkModality { get; set; } = WorkModality.OnSite;
    public bool EmployerProvidesTransport { get; set; }
    public decimal BaseSalary { get; set; }
    public string Currency { get; set; } = "COP";
    /// <summary>Opaque reference to a secured payment provider; never raw bank details.</summary>
    public string? PaymentDetailsReference { get; set; }
    public uint RowVersion { get; set; }

    public void SetStatus(EmploymentStatus status) => EmploymentStatus = status;

    public void Deactivate() => EmploymentStatus = EmploymentStatus.Inactive;

    public bool IsPayableDuring(DateOnly start, DateOnly end) =>
        EmploymentStatus == EmploymentStatus.Active && HireDate <= end && (EndDate is null || EndDate >= start);
}

public sealed class PaySchedule : CompanyEntity
{
    public required string Name { get; set; }
    public PayFrequency Frequency { get; set; }
    public string? PayDayRule { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class EmployeePaySchedule : CompanyEntity
{
    public Guid EmployeeId { get; init; }
    public Guid PayScheduleId { get; init; }
    public DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; set; }
}
