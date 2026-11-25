using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Persistence;

namespace Payroll.ApiService.Infrastructure;

/// <summary>
/// Development-only bootstrap: applies migrations and, when 'Seed:AdminEmail' and 'Seed:AdminPassword' are configured
/// (user secrets or environment), creates a first administrator and company. Never runs outside Development.
/// </summary>
internal static class DevelopmentBootstrapper
{
    public static async Task RunAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DevelopmentBootstrapper");
        try
        {
            var db = scope.ServiceProvider.GetRequiredService<PayrollDbContext>();
            await db.Database.MigrateAsync();

            var email = app.Configuration["Seed:AdminEmail"]?.Trim().ToLowerInvariant();
            var password = app.Configuration["Seed:AdminPassword"];
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                return;
            }

            if (await db.Users.AnyAsync(u => u.Email == email))
            {
                return;
            }

            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHashService>();
            var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();

            var user = new UserAccount { Email = email, DisplayName = app.Configuration["Seed:AdminName"] ?? "Administrator" };
            user.PasswordHash = hasher.Hash(user, password);
            var company = new Company
            {
                LegalName = app.Configuration["Seed:CompanyName"] ?? "Sample Company",
                TaxId = app.Configuration["Seed:CompanyTaxId"] ?? "000000000",
                CreatedAtUtc = clock.GetUtcNow().UtcDateTime
            };

            db.Users.Add(user);
            db.Companies.Add(company);
            db.Memberships.Add(new CompanyMembership { CompanyId = company.Id, UserId = user.Id, Role = CompanyRole.Administrator });
            await db.SaveChangesAsync();
            logger.LogInformation("Seeded development administrator {Email}", email);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Development database bootstrap failed; check postgres.settings.json and that migrations exist.");
        }
    }
}
