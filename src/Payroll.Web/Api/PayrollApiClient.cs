using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.WebUtilities;

namespace Payroll.Web.Api;

public sealed class ApiFile(HttpResponseMessage response, Stream content, string contentType, string fileName) : IDisposable
{
    public Stream Content { get; } = content;
    public string ContentType { get; } = contentType;
    public string FileName { get; } = fileName;

    public void Dispose()
    {
        Content.Dispose();
        response.Dispose();
    }
}

/// <summary>
/// Low-level typed HTTP client for the Minimal API. Feature services build on it; pages never use it directly.
/// Authentication is added by <see cref="ApiAuthorizationHandler"/> from the server-side session, never here.
/// </summary>
public sealed class PayrollApiClient(HttpClient http)
{
    public const string AnonymousClientName = "payroll-api-anonymous";
    public const string BasePath = "api/v1/";

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Url(string path, params (string Key, object? Value)[] query)
    {
        var values = new Dictionary<string, string?>();
        foreach (var (key, value) in query)
        {
            var text = value switch
            {
                null => null,
                string s => string.IsNullOrWhiteSpace(s) ? null : s,
                DateOnly d => d.ToString("yyyy-MM-dd"),
                DateTime t => t.ToString("O"),
                IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
                _ => value.ToString()
            };

            if (text is not null)
            {
                values[key] = text;
            }
        }

        return QueryHelpers.AddQueryString(BasePath + path, values);
    }

    public async Task<T> GetAsync<T>(string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, ct);
        return await ReadAsync<T>(response, ct);
    }

    public async Task<T?> GetOptionalAsync<T>(string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, ct);
        await EnsureSuccessAsync(response, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
        {
            return default;
        }

        var content = await response.Content.ReadAsStringAsync(ct);
        return string.IsNullOrWhiteSpace(content)
            ? default
            : JsonSerializer.Deserialize<T>(content, JsonOptions);
    }

    public async Task<T> PostAsync<T>(string url, object? body, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(url, body ?? new { }, JsonOptions, ct);
        return await ReadAsync<T>(response, ct);
    }

    public async Task PostAsync(string url, object? body, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(url, body ?? new { }, JsonOptions, ct);
        await EnsureSuccessAsync(response, ct);
    }

    public async Task<T> PutAsync<T>(string url, object body, CancellationToken ct)
    {
        using var response = await http.PutAsJsonAsync(url, body, JsonOptions, ct);
        return await ReadAsync<T>(response, ct);
    }

    public async Task DeleteAsync(string url, CancellationToken ct)
    {
        using var response = await http.DeleteAsync(url, ct);
        await EnsureSuccessAsync(response, ct);
    }

    /// <summary>Streams a file without buffering it; the caller owns and must dispose the result.</summary>
    public async Task<ApiFile> GetFileAsync(string url, CancellationToken ct)
    {
        var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        try
        {
            await EnsureSuccessAsync(response, ct);
            var content = await response.Content.ReadAsStreamAsync(ct);
            var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/octet-stream";
            var disposition = response.Content.Headers.ContentDisposition;
            var fileName = disposition?.FileNameStar ?? disposition?.FileName?.Trim('"') ?? "download";
            return new ApiFile(response, content, contentType, fileName);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct)
            ?? throw new ApiException((int)response.StatusCode, "Empty response", "The API returned an empty response.", null);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string title = response.ReasonPhrase ?? "Request failed";
        string? detail = null;
        Dictionary<string, string[]>? errors = null;

        if (response.Content.Headers.ContentType?.MediaType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true)
        {
            try
            {
                using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                var root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    title = root.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? title : title;
                    detail = root.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
                    if (root.TryGetProperty("errors", out var e) && e.ValueKind == JsonValueKind.Object)
                    {
                        errors = e.EnumerateObject().ToDictionary(
                            p => p.Name,
                            p => p.Value.ValueKind == JsonValueKind.Array
                                ? p.Value.EnumerateArray().Select(x => x.GetString() ?? string.Empty).ToArray()
                                : []);
                    }
                }
            }
            catch (JsonException)
            {
                // Non-conforming error body: fall back to the status text.
            }
        }

        throw new ApiException((int)response.StatusCode, title, detail, errors);
    }
}
