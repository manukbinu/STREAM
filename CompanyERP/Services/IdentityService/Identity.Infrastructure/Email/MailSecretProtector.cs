using System.Security.Cryptography;
using CompanyERP.Identity.Application.Abstractions;
using Microsoft.AspNetCore.DataProtection;

namespace CompanyERP.Identity.Infrastructure.Email;

/// <summary>ASP.NET Core data protection, under a purpose of its own. The keys are on the server, not in the database, so a copy of the database alone reads nothing.</summary>
internal sealed class MailSecretProtector(IDataProtectionProvider provider) : IMailSecretProtector
{
    private readonly IDataProtector _protector = provider.CreateProtector("CompanyERP.Mail.Secrets.v1");

    public string Protect(string secret) => _protector.Protect(secret);

    public string? Unprotect(string protectedSecret)
    {
        try
        {
            return _protector.Unprotect(protectedSecret);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
