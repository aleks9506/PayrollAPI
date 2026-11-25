using System.Globalization;
using Microsoft.AspNetCore.Localization;
using Payroll.Web.Security;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddPayrollWebSecurity(builder.Environment);
builder.Services.AddPayrollApiClients(builder.Configuration);

// Every page requires sign-in through the fallback authorization policy; Login, AccessDenied and Error opt out.
builder.Services.AddRazorPages()
    .AddMvcOptions(options => options.Filters.Add<PayrollPageFilter>());

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

// Money and dates are rendered and parsed with one fixed culture so users never get locale-dependent decimals.
var culture = new CultureInfo("en-US");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(culture),
    SupportedCultures = [culture],
    SupportedUICultures = [culture],
    RequestCultureProviders = []
});

app.UseStaticFiles();
app.UseSecurityHeaders();

app.UseAuthentication();
app.UseAuthorization();

app.MapRazorPages();
app.MapDefaultEndpoints();

app.Run();
