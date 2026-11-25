using Microsoft.EntityFrameworkCore;
using Npgsql;
using Payroll.Application.Abstractions;
using Payroll.Application.Common;

namespace Payroll.Infrastructure.Persistence;

internal sealed class UnitOfWork(PayrollDbContext db) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyConflictException();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException("A record with the same unique values already exists.");
        }
    }
}

/// <summary>Request-scoped holder of the company the caller was authorized for.</summary>
internal sealed class CompanyContext : ICompanyContext
{
    public Guid? CompanyId { get; private set; }

    public void Set(Guid companyId) => CompanyId = companyId;
}
