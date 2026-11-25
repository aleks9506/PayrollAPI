using System.Globalization;

namespace Payroll.Web;

/// <summary>Display-only formatting. Amounts are rendered exactly as the API supplied them; nothing is recalculated here.</summary>
public static class Fmt
{
    public static string Money(decimal value) => value.ToString("N2", CultureInfo.InvariantCulture);
    public static string Money(decimal? value) => value is null ? "—" : Money(value.Value);
    public static string Number(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    public static string Date(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string Date(DateOnly? value) => value is null ? "—" : Date(value.Value);
    public static string DateTime(DateTime? value) => value is null ? "—" : value.Value.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
    public static string Short(Guid id) => id.ToString()[..8];

    public static string Badge(Api.PayrollRunStatus status) => status switch
    {
        Api.PayrollRunStatus.Draft => "text-bg-secondary",
        Api.PayrollRunStatus.Calculated => "text-bg-info",
        Api.PayrollRunStatus.Submitted => "text-bg-warning",
        Api.PayrollRunStatus.Approved => "text-bg-primary",
        Api.PayrollRunStatus.Rejected => "text-bg-danger",
        Api.PayrollRunStatus.Closed => "text-bg-success",
        _ => "text-bg-dark"
    };
}

/// <summary>Paging state passed to the shared pager partial.</summary>
public sealed record PagerModel(int Page, int PageSize, int TotalCount)
{
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
}
