using Microsoft.Extensions.Options;
using Payroll.Application.Abstractions;

namespace Payroll.Infrastructure.Storage;

public sealed class PayStubStorageOptions
{
    public const string SectionName = "PayStubs";

    public string StoragePath { get; set; } = "paystubs";
}

/// <summary>Stores pay stubs under a per-company directory; references are relative and validated against traversal.</summary>
internal sealed class FilesystemPayStubDocumentStore(IOptions<PayStubStorageOptions> options) : IPayStubDocumentStore
{
    private readonly string _root = Path.GetFullPath(options.Value.StoragePath);

    public async Task<string> SaveAsync(Guid companyId, Guid payStubId, byte[] content, CancellationToken ct)
    {
        var reference = $"{companyId:N}/{payStubId:N}.txt";
        var path = Resolve(companyId, reference);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, content, ct);
        return reference;
    }

    public Task<Stream> OpenReadAsync(Guid companyId, string documentReference, CancellationToken ct)
    {
        var path = Resolve(companyId, documentReference);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("The pay stub document was not found.");
        }

        return Task.FromResult<Stream>(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true));
    }

    private string Resolve(Guid companyId, string reference)
    {
        var companyRoot = Path.GetFullPath(Path.Combine(_root, companyId.ToString("N"))) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(_root, reference));
        if (!full.StartsWith(companyRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("Invalid document reference.");
        }

        return full;
    }
}
