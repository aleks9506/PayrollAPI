var builder = DistributedApplication.CreateBuilder(args);

// Shared secret that lets the web app (and only it) use the API's web-session endpoints. Generated and persisted by Aspire.
var webSessionKey = builder.AddParameter("web-session-key", new GenerateParameterDefault { MinLength = 48, Special = false }, secret: true, persist: true);

var apiService = builder.AddDotnetProject("apiservice", "../Payroll.ApiService/Payroll.ApiService.csproj")
    .WithHttpHealthCheck("/health")
    .WithEnvironment("WebSessions__ServiceKey", webSessionKey);

builder.AddDotnetProject("webfrontend", "../Payroll.Web/Payroll.Web.csproj")
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health")
    .WithReference(apiService)
    .WithEnvironment("WebSessions__ServiceKey", webSessionKey)
    .WaitFor(apiService);

builder.Build().Run();
