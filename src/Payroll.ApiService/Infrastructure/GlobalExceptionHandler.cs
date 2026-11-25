using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Payroll.Application.Common;
using Payroll.Application.Countries;
using Payroll.Domain.Common;

namespace Payroll.ApiService.Infrastructure;

/// <summary>Translates application and domain failures into RFC 7807 responses without leaking internals.</summary>
internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, title, detail) = exception switch
        {
            NotFoundException e => (StatusCodes.Status404NotFound, "Resource not found", e.Message),
            ForbiddenException e => (StatusCodes.Status403Forbidden, "Forbidden", e.Message),
            AuthenticationFailedException => (StatusCodes.Status401Unauthorized, "Authentication failed", "Invalid credentials or token."),
            ConcurrencyConflictException e => (StatusCodes.Status409Conflict, "Concurrency conflict", e.Message),
            ConflictException e => (StatusCodes.Status409Conflict, "Conflict", e.Message),
            InvalidStateTransitionException e => (StatusCodes.Status409Conflict, "Invalid state transition", e.Message),
            MissingConfigurationException e => (StatusCodes.Status422UnprocessableEntity, "Payroll configuration missing", e.Message),
            UnsupportedCountryException e => (StatusCodes.Status422UnprocessableEntity, "Country not supported", e.Message),
            DomainException e => (StatusCodes.Status400BadRequest, "Business rule violated", e.Message),
            BadHttpRequestException e => (e.StatusCode, "Bad request", e.Message),
            FileNotFoundException => (StatusCodes.Status404NotFound, "Resource not found", "The document was not found."),
            _ => (0, "", "")
        };

        if (exception is RequestValidationException validation)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return await problemDetails.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ValidationProblemDetails(validation.Errors) { Status = StatusCodes.Status400BadRequest, Title = "Validation failed" }
            });
        }

        if (status == 0)
        {
            logger.LogError(exception, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
            return false;
        }

        if (status >= 500) logger.LogError(exception, "Server error"); else logger.LogInformation("Request rejected: {Title}", title);

        context.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails { Status = status, Title = title, Detail = detail }
        });
    }
}
