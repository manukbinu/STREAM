using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>When a customer pays: a name, a short name and the number of days after which payment is due.</summary>
[ActivityScope("Operations", "Basic")]
public sealed class PaymentSchedule : OperationsListEntry
{
    public const int MaxName = 100;
    public const int MaxShortName = 20;
    public const int MaxDays = 365;

    private PaymentSchedule()
    {
    }

    public string Name { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedName { get; private set; } = string.Empty;

    public string ShortName { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedShortName { get; private set; } = string.Empty;

    /// <summary>Days until payment is due; 0 is payment in advance.</summary>
    public int Days { get; private set; }

    public override string AuditLabel => Name;

    protected override string Noun => "Payment schedule";

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static PaymentSchedule Create(string name, string shortName, int days, bool isActive = true)
    {
        var schedule = new PaymentSchedule { IsActive = isActive };
        schedule.Update(name, shortName, days);
        return schedule;
    }

    /// <exception cref="DomainException">A part is not acceptable.</exception>
    public void Update(string name, string shortName, int days)
    {
        var cleanName = OrgText.CleanRequired(name);
        var cleanShortName = OrgText.CleanRequired(shortName);

        if (cleanName.Length is 0 or > MaxName)
        {
            throw new DomainException("payment_schedule.invalid_name", $"A payment schedule needs a name of at most {MaxName} characters.");
        }

        if (cleanShortName.Length is 0 or > MaxShortName)
        {
            throw new DomainException("payment_schedule.invalid_short_name", $"A payment schedule needs a short name of at most {MaxShortName} characters.");
        }

        if (days is < 0 or > MaxDays)
        {
            throw new DomainException("payment_schedule.invalid_days", $"The days of a payment schedule are between 0 and {MaxDays}.");
        }

        Name = cleanName;
        NormalizedName = OrgText.NormalizeCode(cleanName);
        ShortName = cleanShortName;
        NormalizedShortName = OrgText.NormalizeCode(cleanShortName);
        Days = days;
    }
}
