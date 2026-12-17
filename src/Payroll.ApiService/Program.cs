using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Payroll.ApiService.Endpoints;
using Payroll.ApiService.Infrastructure;
using Payroll.Application;
using Payroll.Application.Abstractions;
using Payroll.Application.Services;
using Payroll.Application.Options;
using Payroll.Infrastructure;
using Payroll.Infrastructure.Security;

var builder = WebApplication.CreateBuilder(args);

// Aspire service defaults: health checks, OpenTelemetry, service discovery, resilient HttpClient.
builder.AddServiceDefaults();

builder.Host.UseDefaultServiceProvider((_, options) =>
{
    options.ValidateScopes = builder.Environment.IsDevelopment();
    options.ValidateOnBuild = builder.Environment.IsDevelopment();
});

// Dependency injection: Application (use cases, calculation) <- Infrastructure (EF Core, security, storage).
builder.Services.AddApplication();
builder.Services.AddOptions<StatutoryPayrollOptions>()
    .Configure(options =>
    {
        options.AllowDevelopmentFallbacks = builder.Environment.IsDevelopment()
            && builder.Configuration.GetValue<bool>("Payroll:Development:AllowStatutoryFallbacks");
    });
builder.Services.AddOptions<ReportingOptions>()
    .Configure(options =>
    {
        options.AllowUnfinalizedRuns = builder.Environment.IsDevelopment()
            && builder.Configuration.GetValue<bool>("Payroll:Development:AllowUnfinalizedReports");
    });
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment.IsDevelopment());
builder.Services.Configure<AuthSettings>(builder.Configuration.GetSection("Auth"));
builder.Services.Configure<Payroll.Application.Countries.HolidayPremiumOptions>(
    builder.Configuration.GetSection(Payroll.Application.Countries.HolidayPremiumOptions.SectionName));
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>, JwtKeyProvider>((options, jwt, keys) =>
    {
        options.MapInboundClaims = false;
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Value.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Value.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = keys.Key,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorization(options =>
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "Payroll API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "JWT access token obtained from /api/v1/auth/login."
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    await DevelopmentBootstrapper.RunAsync(app);
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();

var api = app.MapGroup("/api/v1")
    .AddEndpointFilter<PasswordChangeRequiredFilter>()
    .AddEndpointFilter<ValidationFilter>();
api.MapAuthEndpoints();
api.MapCompanyEndpoints();
api.MapPeopleEndpoints();
api.MapPayrollSetupEndpoints();
api.MapBenefitsEndpoints();
api.MapStatutoryPayrollEndpoints();
api.MapPayrollRunEndpoints();
api.MapOperationsEndpoints();
api.MapWebSessionEndpoints();

app.MapDefaultEndpoints();

app.Run();

