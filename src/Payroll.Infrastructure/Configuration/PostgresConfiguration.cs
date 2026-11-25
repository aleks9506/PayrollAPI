using System.Text.Json;
using Npgsql;

namespace Payroll.Infrastructure.Configuration;

/// <summary>
/// Process-wide PostgreSQL settings loaded once from <c>postgres.settings.json</c> (Singleton).
/// Environment variables <c>PAYROLL_PG_HOST|PORT|DATABASE|USERNAME|PASSWORD</c> override the file so
/// non-development environments never need the committed credentials.
/// </summary>
public sealed class PostgresConfiguration
{
    public const string FileName = "postgres.settings.json";

    private static readonly Lazy<PostgresConfiguration> LazyInstance = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    private PostgresConfiguration(string host, int port, string database, string username, string password)
    {
        Host = host;
        Port = port;
        Database = database;
        Username = username;
        Password = password;
    }

    public static PostgresConfiguration Instance => LazyInstance.Value;

    public string Host { get; }
    public int Port { get; }
    public string Database { get; }
    public string Username { get; }
    public string Password { get; }

    public string BuildConnectionString() => new NpgsqlConnectionStringBuilder
    {
        Host = Host,
        Port = Port,
        Database = Database,
        Username = Username,
        Password = Password
    }.ConnectionString;

    private static PostgresConfiguration Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, FileName);
        var file = File.Exists(path)
            ? JsonSerializer.Deserialize<FileModel>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            : null;

        static string? Env(string name) => Environment.GetEnvironmentVariable($"PAYROLL_PG_{name}");

        var port = int.TryParse(Env("PORT"), out var envPort) ? envPort : file?.Port ?? 5432;
        return new PostgresConfiguration(
            Env("HOST") ?? file?.Host ?? "localhost",
            port,
            Env("DATABASE") ?? file?.Database ?? "payroll",
            Env("USERNAME") ?? file?.Username ?? throw new InvalidOperationException($"PostgreSQL username is not configured ({FileName})."),
            Env("PASSWORD") ?? file?.Password ?? throw new InvalidOperationException($"PostgreSQL password is not configured ({FileName})."));
    }

    private sealed record FileModel(string? Host, int? Port, string? Database, string? Username, string? Password);
}
