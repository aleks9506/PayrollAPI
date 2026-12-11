using Moq;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;
using Payroll.Application.Contracts;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Xunit;

namespace Payroll.Application.Tests.People;

public sealed class DepartmentServiceTests
{
    private static readonly Guid CompanyId = Guid.NewGuid();

    [Fact]
    public async Task Create_normalizes_name_for_case_insensitive_company_uniqueness()
    {
        var access = AuthorizedAccess();
        var repository = new Mock<IDepartmentRepository>();
        var audit = new Mock<IAuditService>();
        var unitOfWork = new Mock<IUnitOfWork>();
        repository.Setup(r => r.NameExistsAsync(CompanyId, "Finance", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var service = new DepartmentService(access.Object, repository.Object, audit.Object, unitOfWork.Object);

        var result = await service.CreateAsync(CompanyId, new DepartmentRequest("  Finance  ", " Accounting "), CancellationToken.None);

        Assert.Equal("Finance", result.Name);
        repository.Verify(r => r.AddAsync(
            It.Is<Department>(d => d.Name == "Finance" && d.NameNormalized == "FINANCE" && d.Description == "Accounting"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_rejects_duplicate_name()
    {
        var access = AuthorizedAccess();
        var repository = new Mock<IDepartmentRepository>();
        repository.Setup(r => r.NameExistsAsync(CompanyId, "finance", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var service = new DepartmentService(access.Object, repository.Object, Mock.Of<IAuditService>(), Mock.Of<IUnitOfWork>());

        await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(CompanyId, new DepartmentRequest("finance", null), CancellationToken.None));
    }

    [Fact]
    public async Task Deactivate_keeps_department_record_and_marks_it_inactive()
    {
        var department = new Department
        {
            CompanyId = CompanyId,
            Name = "Finance",
            NameNormalized = "FINANCE"
        };
        var repository = new Mock<IDepartmentRepository>();
        repository.Setup(r => r.GetByIdAsync(CompanyId, department.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(department);

        var service = new DepartmentService(
            AuthorizedAccess().Object,
            repository.Object,
            Mock.Of<IAuditService>(),
            Mock.Of<IUnitOfWork>());

        await service.DeactivateAsync(CompanyId, department.Id, CancellationToken.None);

        Assert.False(department.IsActive);
    }

    private static Mock<ICompanyAccessService> AuthorizedAccess()
    {
        var access = new Mock<ICompanyAccessService>();
        access.Setup(a => a.RequireAsync(
                CompanyId, It.IsAny<IReadOnlyCollection<CompanyRole>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CompanyMembership { CompanyId = CompanyId, Role = CompanyRole.Administrator });
        return access;
    }
}
