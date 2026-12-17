using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Http.Resilience;
using Payroll.Web.Api;

#pragma warning disable EXTEXP0001 // RemoveAllResilienceHandlers is experimental but needed to override the ServiceDefaults handler.

namespace Payroll.Web.Security;

public static class WebSecurityExtensions
{
    /// <summary>Cookie holds only a session id claim; access/refresh tokens stay in <see cref="IWebSessionManager"/>.</summary>
    public static IServiceCollection AddPayrollWebSecurity(this IServiceCollection services, IWebHostEnvironment env)
    {
        services.AddHttpContextAccessor();
        services.AddTransient<IWebSessionManager, WebSessionManager>();
        services.AddScoped<IUserContext, UserContext>();

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = env.IsDevelopment() ? "payroll.auth" : "__Host-payroll.auth";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = env.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                options.Cookie.Path = "/";
                options.LoginPath = "/Account/Login";
                options.AccessDeniedPath = "/Account/AccessDenied";
                options.SlidingExpiration = true;
                // The database-backed session (web_sessions.LifetimeMinutes) is authoritative; the cookie only has to outlive it.
                options.ExpireTimeSpan = TimeSpan.FromDays(7);
                options.Events.OnValidatePrincipal = async context =>
                {
                    var sessions = context.HttpContext.RequestServices.GetRequiredService<IWebSessionManager>();
                    var sid = context.Principal?.FindFirst(ApiAuthorizationHandler.SessionClaim)?.Value;
                    if (await sessions.GetAsync(sid, context.HttpContext.RequestAborted) is null)
                    {
                        context.RejectPrincipal();
                        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    }
                };
            });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddAntiforgery(options =>
        {
            options.Cookie.Name = env.IsDevelopment() ? "payroll.af" : "__Host-payroll.af";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = env.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        });

        return services;
    }

    public static IServiceCollection AddPayrollApiClients(this IServiceCollection services, IConfiguration configuration)
    {
        // The configured address wins; otherwise Aspire service discovery resolves the "apiservice" reference.
        var baseAddress = configuration["Api:BaseAddress"] is { Length: > 0 } configured ? configured : "https+http://apiservice";

        services.AddTransient<ApiAuthorizationHandler>();

        services.AddHttpClient<PayrollApiClient>(client =>
            {
                client.BaseAddress = new Uri(baseAddress);
                client.Timeout = TimeSpan.FromSeconds(100);
            })
            .AddHttpMessageHandler<ApiAuthorizationHandler>()
            .RemoveAllResilienceHandlers()
            // Retrying unsafe methods could double-submit payroll commands and replay rotating refresh tokens.
            .AddStandardResilienceHandler(o =>
            {
                o.Retry.DisableForUnsafeHttpMethods();
                o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(45);
                o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(60);
                o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(120);
            });

        services.AddHttpClient(PayrollApiClient.AnonymousClientName, client => client.BaseAddress = new Uri(baseAddress))
            .RemoveAllResilienceHandlers()
            .AddStandardResilienceHandler(o => o.Retry.DisableForUnsafeHttpMethods());

        var serviceKey = configuration["WebSessions:ServiceKey"];
        if (string.IsNullOrWhiteSpace(serviceKey))
        {
            throw new InvalidOperationException("WebSessions:ServiceKey is not configured. It must match the same setting on Payroll.ApiService.");
        }

        // Session-store calls carry the service key and are never retried when unsafe (token rotation must not replay).
        services.AddHttpClient<IWebSessionStoreClient, WebSessionStoreClient>(WebSessionStoreClient.ClientName, client =>
            {
                client.BaseAddress = new Uri(baseAddress);
                client.DefaultRequestHeaders.Add(WebSessionStoreClient.ServiceKeyHeader, serviceKey);
            })
            .RemoveAllResilienceHandlers()
            .AddStandardResilienceHandler(o => o.Retry.DisableForUnsafeHttpMethods());

        services.AddScoped<IAuthApi, AuthApi>();
        services.AddScoped<CompanyDirectory>();
        services.AddScoped<ICompanyApi, CompanyApi>();
        services.AddScoped<IPeopleApi, PeopleApi>();
        services.AddScoped<IPayrollSetupApi, PayrollSetupApi>();
        services.AddScoped<IBenefitsApi, BenefitsApi>();
        services.AddScoped<IStatutoryPayrollApi, StatutoryPayrollApi>();
        services.AddScoped<IPayrollRunApi, PayrollRunApi>();
        services.AddScoped<IOperationsApi, OperationsApi>();
        return services;
    }

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        var headers = context.Response.Headers;
        headers["Content-Security-Policy"] =
            "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; frame-ancestors 'none'; form-action 'self'; base-uri 'self'";
        headers["X-Content-Type-Options"] = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Cache-Control"] = "no-store";
        await next();
    });
}
