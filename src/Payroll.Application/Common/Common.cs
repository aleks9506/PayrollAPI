using Payroll.Domain.Enums;

namespace Payroll.Application.Common;

public class NotFoundException(string resource, object? key = null)
    : Exception(key is null ? $"{resource} was not found." : $"{resource} '{key}' was not found.");

public class ForbiddenException(string message = "You do not have access to this resource.") : Exception(message);

public class ConflictException(string message) : Exception(message);

public sealed class ConcurrencyConflictException()
    : ConflictException("The record was modified by another request. Reload it and retry.");

public sealed class RequestValidationException(IDictionary<string, string[]> errors)
    : Exception("One or more validation errors occurred.")
{
    public RequestValidationException(string field, string message)
        : this(new Dictionary<string, string[]> { [field] = [message] })
    {
    }

    public IDictionary<string, string[]> Errors { get; } = errors;
}

public sealed record PageRequest(int Page = 1, int PageSize = 50)
{
    public const int MaxPageSize = 200;

    public int SafePage => Math.Max(Page, 1);
    public int SafePageSize => Math.Clamp(PageSize, 1, MaxPageSize);
    public int Skip => (SafePage - 1) * SafePageSize;
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public PagedResult<TOut> Map<TOut>(Func<T, TOut> map) =>
        new([.. Items.Select(map)], Page, PageSize, TotalCount);
}

/// <summary>Role sets per operation; the backend is the authorization boundary.</summary>
public static class CompanyRoles
{
    public static readonly CompanyRole[] Administrators = [CompanyRole.Administrator];

    public static readonly CompanyRole[] Staff =
        [CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver];

    public static readonly CompanyRole[] PeopleManagement = [CompanyRole.Administrator, CompanyRole.HumanResources];

    public static readonly CompanyRole[] PayrollOperations = [CompanyRole.Administrator, CompanyRole.Payroll];

    public static readonly CompanyRole[] Approvers = [CompanyRole.Administrator, CompanyRole.Approver];

    public static readonly CompanyRole[] Everyone =
        [CompanyRole.Administrator, CompanyRole.HumanResources, CompanyRole.Payroll, CompanyRole.Approver, CompanyRole.Employee];
}
