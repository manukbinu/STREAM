using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// One item of one version of a proposal, as the customer was sent it. A version that has not been sent has none: its items are read from the cost sheet. It holds nothing the customer may not read. Changes
/// are logged as changes of the proposal.
/// </summary>
[NotAudited]
public sealed class ProposalLine : CompanyEntity
{
    private ProposalLine()
    {
    }

    public long RevisionId { get; private set; }

    /// <summary>The number it has in the comparison and on the cost sheet, the same in every version.</summary>
    public int Number { get; private set; }

    /// <summary>What it is told by there (<see cref="ComparisonKeys"/>). Unique in a version.</summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>What the customer calls the line in its RFQ.</summary>
    public string? CustomerLineReference { get; private set; }

    /// <summary>The customer's own number of the material.</summary>
    public string? MaterialNumber { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public string? Specification { get; private set; }

    public string? ManufacturerName { get; private set; }

    public string? PartNumber { get; private set; }

    public decimal Quantity { get; private set; }

    public string? UnitCode { get; private set; }

    public int? DeliveryDays { get; private set; }

    /// <summary>The price, with <see cref="Amount"/>; null for an item that is shown as Not quoted.</summary>
    public decimal? UnitPrice { get; private set; }

    public decimal? Amount { get; private set; }

    /// <exception cref="DomainException">It is offered and has no price, or the other way round.</exception>
    public static ProposalLine Create(ProposalRevision revision, ProposedItem item)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(item);
        if (item.IsOffered != (item is { UnitPrice: not null, Amount: not null }) || item.Description.Length == 0)
        {
            throw new DomainException("proposal_line.invalid", "An item is offered with its price, or shown as not quoted.");
        }

        return new ProposalLine
        {
            RevisionId = revision.Id,
            Number = item.Number,
            Key = item.Key,
            CustomerLineReference = item.CustomerLineReference,
            MaterialNumber = item.MaterialNumber,
            Description = item.Description,
            Specification = item.Specification,
            ManufacturerName = item.Manufacturer,
            PartNumber = item.PartNumber,
            Quantity = item.Quantity,
            UnitCode = item.UnitCode,
            DeliveryDays = item.DeliveryDays,
            UnitPrice = item.UnitPrice,
            Amount = item.Amount,
        };
    }

    /// <summary>What the customer read.</summary>
    public ProposedItem Proposed() => new(
        Key,
        Number,
        CustomerLineReference,
        MaterialNumber,
        Description,
        Specification,
        ManufacturerName,
        PartNumber,
        Quantity,
        UnitCode,
        DeliveryDays,
        Amount is not null,
        UnitPrice,
        Amount);
}

/// <summary>One set of terms and conditions as it stands in a proposal: its heading and its wording.</summary>
public sealed record ProposalTermText(string Title, string Body);

/// <summary>
/// One set of terms and conditions of one version of a proposal. It starts as a copy of the company's own (<see cref="TermsAndConditions"/>) and can be changed for this customer; a change of the company's own
/// does not reach it. Changes are logged as changes of the proposal.
/// </summary>
[NotAudited]
public sealed class ProposalTerm : CompanyEntity
{
    /// <summary>The most sets of terms one version can have.</summary>
    public const int MaxTerms = 50;

    private ProposalTerm()
    {
    }

    public long RevisionId { get; private set; }

    /// <summary>Its place in the document, from 1.</summary>
    public int Position { get; private set; }

    public string Title { get; private set; } = string.Empty;

    /// <summary>The wording, line breaks kept.</summary>
    public string Body { get; private set; } = string.Empty;

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static ProposalTerm Create(ProposalRevision revision, int position, ProposalTermText text)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentOutOfRangeException.ThrowIfLessThan(position, 1);
        var term = new ProposalTerm { RevisionId = revision.Id, Position = position };
        term.Change(text);
        return term;
    }

    public ProposalTermText Text() => new(Title, Body);

    /// <returns>Whether that changed anything.</returns>
    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public bool Change(ProposalTermText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var tidy = new ProposalTermText(OrgText.CleanRequired(text.Title), OrgText.CleanRequired(text.Body).ReplaceLineEndings("\n"));
        if (tidy.Title.Length is 0 or > TermsAndConditions.MaxTitle || tidy.Body.Length is 0 or > TermsAndConditions.MaxBody)
        {
            throw new DomainException("proposal_term.invalid", "Terms and conditions need a title and a wording.");
        }

        if (tidy == Text())
        {
            return false;
        }

        Title = tidy.Title;
        Body = tidy.Body;
        return true;
    }
}
