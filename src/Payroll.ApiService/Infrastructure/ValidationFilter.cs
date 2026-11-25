using System.ComponentModel.DataAnnotations;
using System.Reflection;
using Payroll.Application.Common;

namespace Payroll.ApiService.Infrastructure;

/// <summary>
/// Validates DataAnnotations on request records, including attributes declared on positional (constructor) parameters,
/// which <see cref="Validator"/> alone does not inspect.
/// </summary>
internal sealed class ValidationFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var errors = new Dictionary<string, List<string>>();
        foreach (var argument in context.Arguments)
        {
            if (argument is null || argument.GetType().Namespace?.StartsWith("Payroll.Application.Contracts", StringComparison.Ordinal) != true)
            {
                continue;
            }

            Validate(argument, errors);
        }

        if (errors.Count > 0)
        {
            throw new RequestValidationException(errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
        }

        return await next(context);
    }

    private static void Validate(object instance, Dictionary<string, List<string>> errors)
    {
        var type = instance.GetType();
        var ctor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).FirstOrDefault();
        var parameters = ctor?.GetParameters().ToDictionary(p => p.Name!, p => p) ?? [];

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var attributes = property.GetCustomAttributes<ValidationAttribute>().ToList();
            if (parameters.TryGetValue(property.Name, out var parameter))
            {
                attributes.AddRange(parameter.GetCustomAttributes<ValidationAttribute>());
            }

            if (attributes.Count == 0)
            {
                continue;
            }

            var context = new ValidationContext(instance) { MemberName = property.Name };
            var results = new List<ValidationResult>();
            if (!Validator.TryValidateValue(property.GetValue(instance), context, results, attributes))
            {
                var messages = results.Select(r => r.ErrorMessage ?? "Invalid value.").Distinct().ToList();
                if (!errors.TryAdd(property.Name, [.. messages]))
                {
                    errors[property.Name].AddRange(messages);
                }
            }
        }
    }
}
