using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Payroll.Web.Api;

/// <summary>A non-success response from the API, reduced to the RFC 7807 fields the web app may show.</summary>
public sealed class ApiException(int statusCode, string title, string? detail, IReadOnlyDictionary<string, string[]>? errors)
    : Exception(detail ?? title)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
    public string? Detail { get; } = detail;
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors ?? new Dictionary<string, string[]>();

    public bool IsUnauthorized => StatusCode == 401;
    public bool IsForbidden => StatusCode == 403;
    public bool IsNotFound => StatusCode == 404;

    /// <summary>The user can correct and resubmit: validation, conflict, or missing configuration.</summary>
    public bool IsUserCorrectable => StatusCode is 400 or 409 or 422;

    public string Display => Detail ?? Title;

    /// <summary>Preserves per-field validation errors so the form can show them next to the inputs.</summary>
    public void AddTo(ModelStateDictionary modelState, string prefix)
    {
        if (Errors.Count == 0)
        {
            modelState.AddModelError(string.Empty, Display);
            return;
        }

        foreach (var (field, messages) in Errors)
        {
            foreach (var message in messages)
            {
                modelState.AddModelError(string.IsNullOrEmpty(field) ? string.Empty : $"{prefix}.{field}", message);
            }
        }
    }
}
