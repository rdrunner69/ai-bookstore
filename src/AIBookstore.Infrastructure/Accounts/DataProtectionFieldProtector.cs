using AIBookstore.Application.Accounts;
using Microsoft.AspNetCore.DataProtection;

namespace AIBookstore.Infrastructure.Accounts;

/// <summary>ASP.NET Data Protection with one purpose per field. Losing the key ring loses the data.</summary>
public sealed class DataProtectionFieldProtector(IDataProtectionProvider provider) : ISensitiveDataProtector
{
    public string Protect(string purpose, string value) => For(purpose).Protect(value);

    public string Unprotect(string purpose, string value) => For(purpose).Unprotect(value);

    private IDataProtector For(string purpose) => provider.CreateProtector("AIBookstore.Field", purpose);
}
