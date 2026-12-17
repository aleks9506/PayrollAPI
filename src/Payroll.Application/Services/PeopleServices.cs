using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Mapping;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;

namespace Payroll.Application.Services;

public interface ITeamService
{
    Task<TeamDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<TeamDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<TeamDto> CreateAsync(Guid companyId, TeamRequest request, CancellationToken ct);
    Task<TeamDto> UpdateAsync(Guid companyId, Guid id, TeamRequest request, CancellationToken ct);
    Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct);
}

public sealed class TeamService(ICompanyAccessService access, ITeamRepository teams, IAuditService audit, IUnitOfWork unitOfWork)
    : ITeamService
{
    public async Task<TeamDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await teams.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Team", id)).ToDto();
    }

    public async Task<PagedResult<TeamDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await teams.ListAsync(companyId, page, ct)).Map(t => t.ToDto());
    }

    public async Task<TeamDto> CreateAsync(Guid companyId, TeamRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        var team = new Team { CompanyId = companyId, Name = request.Name.Trim() };
        await teams.AddAsync(team, ct);
        await audit.RecordAsync(companyId, "Team.Created", nameof(Team), team.Id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return team.ToDto();
    }

    public async Task<TeamDto> UpdateAsync(Guid companyId, Guid id, TeamRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        var team = await teams.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Team", id);
        team.Name = request.Name.Trim();
        await audit.RecordAsync(companyId, "Team.Updated", nameof(Team), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return team.ToDto();
    }

    public async Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        var team = await teams.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Team", id);
        team.IsActive = false;
        await audit.RecordAsync(companyId, "Team.Deactivated", nameof(Team), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }
}

public interface IRepresentativeService
{
    Task<RepresentativeDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<RepresentativeDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<RepresentativeDto> CreateAsync(Guid companyId, RepresentativeRequest request, CancellationToken ct);
    Task<RepresentativeDto> UpdateAsync(Guid companyId, Guid id, RepresentativeRequest request, CancellationToken ct);
    Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct);
}

public sealed class RepresentativeService(
    ICompanyAccessService access,
    IRepresentativeRepository representatives,
    ITeamRepository teams,
    IAuditService audit,
    IUnitOfWork unitOfWork) : IRepresentativeService
{
    public async Task<RepresentativeDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await representatives.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Representative", id)).ToDto();
    }

    public async Task<PagedResult<RepresentativeDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await representatives.ListAsync(companyId, page, ct)).Map(r => r.ToDto());
    }

    public async Task<RepresentativeDto> CreateAsync(Guid companyId, RepresentativeRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        await EnsureTeamAsync(companyId, request.TeamId, ct);

        var rep = new Representative { CompanyId = companyId, TeamId = request.TeamId, Name = request.Name.Trim(), Code = request.Code?.Trim() };
        await representatives.AddAsync(rep, ct);
        await audit.RecordAsync(companyId, "Representative.Created", nameof(Representative), rep.Id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return rep.ToDto();
    }

    public async Task<RepresentativeDto> UpdateAsync(Guid companyId, Guid id, RepresentativeRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        var rep = await representatives.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Representative", id);
        await EnsureTeamAsync(companyId, request.TeamId, ct);

        rep.TeamId = request.TeamId;
        rep.Name = request.Name.Trim();
        rep.Code = request.Code?.Trim();
        await audit.RecordAsync(companyId, "Representative.Updated", nameof(Representative), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return rep.ToDto();
    }

    public async Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        var rep = await representatives.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Representative", id);
        rep.IsActive = false;
        await audit.RecordAsync(companyId, "Representative.Deactivated", nameof(Representative), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task EnsureTeamAsync(Guid companyId, Guid? teamId, CancellationToken ct)
    {
        if (teamId is not null && await teams.GetByIdAsync(companyId, teamId.Value, ct) is null)
        {
            throw new RequestValidationException(nameof(RepresentativeRequest.TeamId), "The team does not exist in this company.");
        }
    }
}

public interface IDepartmentService
{
    Task<DepartmentDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<DepartmentDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<DepartmentDto> CreateAsync(Guid companyId, DepartmentRequest request, CancellationToken ct);
    Task<DepartmentDto> UpdateAsync(Guid companyId, Guid id, DepartmentRequest request, CancellationToken ct);
    Task ActivateAsync(Guid companyId, Guid id, CancellationToken ct);
    Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct);
}

public sealed class DepartmentService(
    ICompanyAccessService access,
    IDepartmentRepository departments,
    IAuditService audit,
    IUnitOfWork unitOfWork) : IDepartmentService
{
    public async Task<DepartmentDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await departments.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Department", id)).ToDto();
    }

    public async Task<PagedResult<DepartmentDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await departments.ListAsync(companyId, page, ct)).Map(d => d.ToDto());
    }

    public async Task<DepartmentDto> CreateAsync(Guid companyId, DepartmentRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        var name = request.Name.Trim();
        if (await departments.NameExistsAsync(companyId, name, null, ct))
        {
            throw new ConflictException("A department with this name already exists in the company.");
        }

        var department = new Department { CompanyId = companyId, Name = name, NameNormalized = name.ToUpperInvariant(), Description = request.Description?.Trim() };
        await departments.AddAsync(department, ct);
        await audit.RecordAsync(companyId, "Department.Created", nameof(Department), department.Id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return department.ToDto();
    }

    public async Task<DepartmentDto> UpdateAsync(Guid companyId, Guid id, DepartmentRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        var department = await departments.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Department", id);
        var name = request.Name.Trim();
        if (await departments.NameExistsAsync(companyId, name, id, ct))
        {
            throw new ConflictException("A department with this name already exists in the company.");
        }

        department.Name = name;
        department.NameNormalized = name.ToUpperInvariant();
        department.Description = request.Description?.Trim();
        await audit.RecordAsync(companyId, "Department.Updated", nameof(Department), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return department.ToDto();
    }

    public async Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        var department = await departments.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Department", id);
        department.IsActive = false;
        await audit.RecordAsync(companyId, "Department.Deactivated", nameof(Department), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task ActivateAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        var department = await departments.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Department", id);
        department.IsActive = true;
        await audit.RecordAsync(companyId, "Department.Activated", nameof(Department), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }
}

public interface IPayScheduleService
{
    Task<PayScheduleDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<PayScheduleDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct);
    Task<PayScheduleDto> CreateAsync(Guid companyId, PayScheduleRequest request, CancellationToken ct);
    Task<PayScheduleDto> UpdateAsync(Guid companyId, Guid id, PayScheduleRequest request, CancellationToken ct);
    Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct);
}

public sealed class PayScheduleService(ICompanyAccessService access, IPayScheduleRepository schedules, IAuditService audit, IUnitOfWork unitOfWork)
    : IPayScheduleService
{
    public async Task<PayScheduleDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await schedules.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PaySchedule", id)).ToDto();
    }

    public async Task<PagedResult<PayScheduleDto>> ListAsync(Guid companyId, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await schedules.ListAsync(companyId, page, ct)).Map(s => s.ToDto());
    }

    public async Task<PayScheduleDto> CreateAsync(Guid companyId, PayScheduleRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var schedule = new PaySchedule { CompanyId = companyId, Name = request.Name.Trim(), Frequency = request.Frequency, PayDayRule = request.PayDayRule };
        await schedules.AddAsync(schedule, ct);
        await audit.RecordAsync(companyId, "PaySchedule.Created", nameof(PaySchedule), schedule.Id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return schedule.ToDto();
    }

    public async Task<PayScheduleDto> UpdateAsync(Guid companyId, Guid id, PayScheduleRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var schedule = await schedules.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PaySchedule", id);
        schedule.Name = request.Name.Trim();
        schedule.Frequency = request.Frequency;
        schedule.PayDayRule = request.PayDayRule;
        await audit.RecordAsync(companyId, "PaySchedule.Updated", nameof(PaySchedule), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return schedule.ToDto();
    }

    public async Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PayrollOperations, ct);
        var schedule = await schedules.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("PaySchedule", id);
        schedule.IsActive = false;
        await audit.RecordAsync(companyId, "PaySchedule.Deactivated", nameof(PaySchedule), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }
}

public interface IEmployeeService
{
    Task<EmployeeDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<PagedResult<EmployeeDto>> ListAsync(Guid companyId, EmployeeFilter filter, PageRequest page, CancellationToken ct);
    Task<EmployeeDto> CreateAsync(Guid companyId, EmployeeRequest request, CancellationToken ct);
    Task<EmployeeDto> UpdateAsync(Guid companyId, Guid id, EmployeeRequest request, CancellationToken ct);
    Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<EmployeePayScheduleDto?> GetCurrentPayScheduleAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<EmployeePayScheduleDto> AssignPayScheduleAsync(Guid companyId, Guid id, AssignPayScheduleRequest request, CancellationToken ct);
}

public sealed class EmployeeService(
    ICompanyAccessService access,
    IEmployeeRepository employees,
    ITeamRepository teams,
    IRepresentativeRepository representatives,
    IDepartmentRepository departments,
    IPayScheduleRepository schedules,
    IMembershipRepository memberships,
    IAuditService audit,
    IUnitOfWork unitOfWork) : IEmployeeService
{
    public async Task<EmployeeDto> GetByIdAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        var membership = await access.RequireAsync(companyId, CompanyRoles.Everyone, ct);
        var employee = await employees.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Employee", id);

        if (membership.Role == CompanyRole.Employee && employee.UserId != membership.UserId)
        {
            throw new ForbiddenException();
        }

        return employee.ToDto();
    }

    public async Task<EmployeePayScheduleDto?> GetCurrentPayScheduleAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        var membership = await access.RequireAsync(companyId, CompanyRoles.Everyone, ct);
        var employee = await employees.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Employee", id);

        if (membership.Role == CompanyRole.Employee && employee.UserId != membership.UserId)
        {
            throw new ForbiddenException();
        }

        return (await employees.GetCurrentAssignmentAsync(companyId, id, ct))?.ToDto();
    }

    public async Task<PagedResult<EmployeeDto>> ListAsync(Guid companyId, EmployeeFilter filter, PageRequest page, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.Staff, ct);
        return (await employees.ListAsync(companyId, filter, page, ct)).Map(e => e.ToDto());
    }

    public async Task<EmployeeDto> CreateAsync(Guid companyId, EmployeeRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        await ValidateAsync(companyId, request, null, ct: ct);

        var employee = new Employee
        {
            CompanyId = companyId,
            EmployeeNumber = request.EmployeeNumber.Trim(),
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            JobTitle = request.JobTitle.Trim()
        };
        Apply(employee, request);

        await employees.AddAsync(employee, ct);
        await audit.RecordAsync(companyId, "Employee.Created", nameof(Employee), employee.Id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return employee.ToDto();
    }

    public async Task<EmployeeDto> UpdateAsync(Guid companyId, Guid id, EmployeeRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        var employee = await employees.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Employee", id);
        await ValidateAsync(companyId, request, id, employee.DepartmentId, ct);

        var salaryChanged = employee.BaseSalary != request.BaseSalary || employee.Currency != request.Currency.ToUpperInvariant();
        employee.EmployeeNumber = request.EmployeeNumber.Trim();
        employee.FirstName = request.FirstName.Trim();
        employee.LastName = request.LastName.Trim();
        employee.JobTitle = request.JobTitle.Trim();
        Apply(employee, request);

        // Audit records which kind of change happened, never the salary values themselves.
        await audit.RecordAsync(companyId, "Employee.Updated", nameof(Employee), id, new { salaryChanged }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return employee.ToDto();
    }

    public async Task DeactivateAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        var employee = await employees.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Employee", id);

        employee.Deactivate();
        await audit.RecordAsync(companyId, "Employee.Deactivated", nameof(Employee), id, null, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<EmployeePayScheduleDto> AssignPayScheduleAsync(
        Guid companyId, Guid id, AssignPayScheduleRequest request, CancellationToken ct)
    {
        await access.RequireAsync(companyId, CompanyRoles.PeopleManagement, ct);
        _ = await employees.GetByIdAsync(companyId, id, ct) ?? throw new NotFoundException("Employee", id);
        var schedule = await schedules.GetByIdAsync(companyId, request.PayScheduleId, ct)
            ?? throw new RequestValidationException(nameof(request.PayScheduleId), "The pay schedule does not exist in this company.");
        if (!schedule.IsActive)
        {
            throw new ConflictException("The pay schedule is inactive.");
        }

        var current = await employees.GetCurrentAssignmentAsync(companyId, id, ct);
        if (current is not null)
        {
            if (request.EffectiveFrom <= current.EffectiveFrom)
            {
                throw new RequestValidationException(nameof(request.EffectiveFrom), "The new assignment must start after the current one.");
            }

            current.EffectiveTo = request.EffectiveFrom.AddDays(-1);
        }

        var assignment = new EmployeePaySchedule
        {
            CompanyId = companyId,
            EmployeeId = id,
            PayScheduleId = request.PayScheduleId,
            EffectiveFrom = request.EffectiveFrom
        };
        await employees.AddAssignmentAsync(assignment, ct);
        await audit.RecordAsync(companyId, "Employee.PayScheduleAssigned", nameof(Employee), id, new { request.PayScheduleId }, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return assignment.ToDto();
    }

    private static void Apply(Employee employee, EmployeeRequest request)
    {
        employee.Email = request.Email?.Trim();
        employee.DepartmentId = request.DepartmentId;
        employee.TeamId = request.TeamId;
        employee.RepresentativeId = request.RepresentativeId;
        employee.UserId = request.UserId;
        employee.HireDate = request.HireDate;
        employee.EndDate = request.EndDate;
        employee.PayType = request.PayType;
        employee.BaseSalary = request.BaseSalary;
        employee.Currency = request.Currency.ToUpperInvariant();
        employee.PaymentDetailsReference = request.PaymentDetailsReference;
        employee.WorkModality = request.WorkModality;
        employee.EmployerProvidesTransport = request.EmployerProvidesTransport;
    }

    private async Task ValidateAsync(Guid companyId, EmployeeRequest request, Guid? employeeId, Guid? existingDepartmentId = null, CancellationToken ct = default)
    {
        if (request.EndDate is not null && request.EndDate < request.HireDate)
        {
            throw new RequestValidationException(nameof(request.EndDate), "The end date cannot precede the hire date.");
        }

        if (await employees.NumberExistsAsync(companyId, request.EmployeeNumber.Trim(), employeeId, ct))
        {
            throw new ConflictException("An employee with this number already exists in the company.");
        }

        if (request.TeamId is not null && await teams.GetByIdAsync(companyId, request.TeamId.Value, ct) is null)
        {
            throw new RequestValidationException(nameof(request.TeamId), "The team does not exist in this company.");
        }

        if (request.RepresentativeId is not null && await representatives.GetByIdAsync(companyId, request.RepresentativeId.Value, ct) is null)
        {
            throw new RequestValidationException(nameof(request.RepresentativeId), "The representative does not exist in this company.");
        }

        if (request.DepartmentId is not null)
        {
            var department = await departments.GetByIdAsync(companyId, request.DepartmentId.Value, ct);
            if (department is null)
            {
                throw new RequestValidationException(nameof(request.DepartmentId), "The department does not exist in this company.");
            }

            if (!department.IsActive && department.Id != existingDepartmentId)
            {
                throw new RequestValidationException(nameof(request.DepartmentId), "The department is inactive.");
            }
        }

        if (request.UserId is not null && await memberships.GetActiveAsync(companyId, request.UserId.Value, ct) is null)
        {
            throw new RequestValidationException(nameof(request.UserId), "The user is not an active member of this company.");
        }
    }
}
