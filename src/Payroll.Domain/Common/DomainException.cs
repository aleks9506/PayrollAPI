namespace Payroll.Domain.Common;

public class DomainException(string message) : Exception(message);

public sealed class InvalidStateTransitionException(string entity, string from, string action)
    : DomainException($"{entity} cannot perform '{action}' while in state '{from}'.")
{
    public string From { get; } = from;
    public string Action { get; } = action;
}

/// <summary>A required rule, rate, or configuration is not available; the requirement must be supplied, not guessed.</summary>
public sealed class MissingConfigurationException(string message) : DomainException(message);
