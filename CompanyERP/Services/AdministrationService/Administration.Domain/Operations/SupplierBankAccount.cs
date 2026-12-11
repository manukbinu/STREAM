using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>What one of a supplier's bank accounts holds. <see cref="Tidied"/> is the form it is stored, compared and logged in.</summary>
public sealed record BankAccountDetails(
    string AccountName,
    string BankName,
    string? AccountNumber = null,
    string? Iban = null,
    string? BankBranch = null,
    string? SwiftCode = null,
    string? CurrencyCode = null,
    string? CountryCode = null,
    string? EmirateCode = null,
    string? BankAddress = null,
    bool IsDefault = false)
{
    public BankAccountDetails Tidied()
    {
        var country = OrgText.CleanCountryCode(CountryCode);
        return new BankAccountDetails(
            OrgText.CleanRequired(AccountName),
            OrgText.CleanRequired(BankName),
            OrgText.Clean(AccountNumber),
            IbanFormat.Normalize(Iban),
            OrgText.Clean(BankBranch),
            SwiftFormat.Normalize(SwiftCode),
            OrgText.Clean(CurrencyCode)?.ToUpperInvariant(),
            country,
            Emirate.CodeFor(country, EmirateCode),
            OrgText.Clean(BankAddress),
            IsDefault);
    }
}

/// <summary>
/// A bank account money is paid to a supplier on. While a supplier has any, exactly one is its default. Changes are logged as changes of the
/// supplier, with what the account held before and what it holds now, so that a wrong change can be traced.
/// </summary>
[NotAudited]
public sealed class SupplierBankAccount : CompanyEntity
{
    public const int MaxAccountName = 200;
    public const int MaxAccountNumber = 50;
    public const int MaxBankName = 200;
    public const int MaxBankBranch = 200;
    public const int CurrencyCodeLength = 3;
    public const int MaxBankAddress = 500;

    private SupplierBankAccount()
    {
    }

    public long SupplierId { get; private set; }

    public string AccountName { get; private set; } = string.Empty;

    public string? AccountNumber { get; private set; }

    /// <summary>Without spaces and in capitals.</summary>
    public string? Iban { get; private set; }

    public string BankName { get; private set; } = string.Empty;

    public string? BankBranch { get; private set; }

    public string? SwiftCode { get; private set; }

    public string? CurrencyCode { get; private set; }

    public string? CountryCode { get; private set; }

    /// <summary>Only for a bank in the United Arab Emirates.</summary>
    public string? EmirateCode { get; private set; }

    public string? BankAddress { get; private set; }

    public bool IsDefault { get; private set; }

    public int SortOrder { get; private set; }

    public static SupplierBankAccount Create(Supplier supplier, BankAccountDetails details, int sortOrder)
    {
        var account = new SupplierBankAccount { SupplierId = supplier.Id, CompanyId = supplier.CompanyId };
        account.Update(details, sortOrder);
        return account;
    }

    public void Update(BankAccountDetails details, int sortOrder)
    {
        var tidy = details.Tidied();
        AccountName = tidy.AccountName;
        AccountNumber = tidy.AccountNumber;
        Iban = tidy.Iban;
        BankName = tidy.BankName;
        BankBranch = tidy.BankBranch;
        SwiftCode = tidy.SwiftCode;
        CurrencyCode = tidy.CurrencyCode;
        CountryCode = tidy.CountryCode;
        EmirateCode = tidy.EmirateCode;
        BankAddress = tidy.BankAddress;
        IsDefault = tidy.IsDefault;
        SortOrder = sortOrder;
    }

    /// <summary>What the account holds now, as the log writes it.</summary>
    public BankAccountDetails Details() => new(AccountName, BankName, AccountNumber, Iban, BankBranch, SwiftCode, CurrencyCode, CountryCode, EmirateCode, BankAddress, IsDefault);

    /// <summary>Which of a supplier's accounts is its default: the one marked, or the first when none is.</summary>
    /// <returns>The position of the default, or null when more than one is marked.</returns>
    public static int? DefaultAmong(IReadOnlyList<bool> marked)
    {
        ArgumentNullException.ThrowIfNull(marked);

        var chosen = Enumerable.Range(0, marked.Count).Where(position => marked[position]).Take(2).ToList();
        return chosen.Count switch
        {
            0 => 0,
            1 => chosen[0],
            _ => null,
        };
    }
}
