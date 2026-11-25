namespace Payroll.Application.Common;

public sealed class AuthenticationFailedException(string message = "Invalid credentials.") : Exception(message);
