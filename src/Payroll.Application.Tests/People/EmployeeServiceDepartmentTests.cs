using Moq;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Xunit;

namespace Payroll.Application.Tests.People;

public sealed class EmployeeServiceDepartmentTests
{
    private static readonly Guid CompanyId = Guid.NewGuid();

    [Fact]
    public async Task Create_rejects_department_from_another_company_or_missing_catalog_entry()
    {
        var departmentId = Guid.NewGuid();
        var departments = new Mock<IDepartmentRepository>();
        departments.Setup(d => d.GetByIdAsync(CompanyId, departmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Department?)null);
        var service = CreateService(departments);

        await Assert.ThrowsAsync<Payroll.Application.Common.RequestValidationException>(() =>
            service.CreateAsync(CompanyId, Request(departmentId), CancellationToken.None));
    }

    [Fact]
    public async Task Create_persists_selected_active_department_id()
    {
        var department = new Department
        {
            CompanyId = CompanyId,
            Name = "Finance",
            NameNormalized = "FINANCE"
        };
        var departments = new Mock<IDepartmentRepository>();
        departments.Setup(d => d.GetByIdAsync(CompanyId, department.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(department);
        var employees = new Mock<IEmployeeRepository>();
        var service = CreateService(departments, employees);

        await service.CreateAsync(CompanyId, Request(department.Id), CancellationToken.None);

        employees.Verify(e => e.AddAsync(
            It.Is<Employee>(employee => employee.DepartmentId == department.Id),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_rejects_duplicate_employee_number_in_the_same_company()
    {
        var employees = new Mock<IEmployeeRepository>();
        employees.Setup(e => e.NumberExistsAsync(
                CompanyId, "EMP-1", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var service = CreateService(new Mock<IDepartmentRepository>(), employees);

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(CompanyId, RequestWithoutDepartment(), CancellationToken.None));

        Assert.Equal("An employee with this number already exists in the company.", exception.Message);
        employees.Verify(e => e.AddAsync(It.IsAny<Employee>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static EmployeeService CreateService(
        Mock<IDepartmentRepository> departments,
        Mock<IEmployeeRepository>? employees = null)
    {
        var access = new Mock<ICompanyAccessService>();
        access.Setup(a => a.RequireAsync(
                CompanyId, It.IsAny<IReadOnlyCollection<CompanyRole>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CompanyMembership { CompanyId = CompanyId, Role = CompanyRole.Administrator });

        var employeeRepository = employees ?? new Mock<IEmployeeRepository>();
        if (employees is null)
        {
            employeeRepository.Setup(e => e.NumberExistsAsync(
                    CompanyId, It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
        }

        return new EmployeeService(
            access.Object,
            employeeRepository.Object,
            Mock.Of<ITeamRepository>(),
            Mock.Of<IRepresentativeRepository>(),
            departments.Object,
            Mock.Of<IPayScheduleRepository>(),
            Mock.Of<IMembershipRepository>(),
            Mock.Of<IAuditService>(),
            Mock.Of<IUnitOfWork>());
    }

    private static EmployeeRequest Request(Guid departmentId) =>
        new("EMP-1", "First", "Last", null, "Analyst", departmentId, null, null, null,
            new DateOnly(2026, 1, 1), null, PayType.Salaried, 100m, "COP", null);

    private static EmployeeRequest RequestWithoutDepartment() =>
        new("EMP-1", "First", "Last", null, "Analyst", null, null, null, null,
            new DateOnly(2026, 1, 1), null, PayType.Salaried, 100m, "COP", null);
}
