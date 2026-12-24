using CompanyERP.Administration.Domain.Operations;

namespace CompanyERP.Administration.Application.Abstractions;

/// <summary>One item of a proposal, as its document shows it.</summary>
/// <param name="CustomerLine">What the customer calls the line in its RFQ.</param>
/// <param name="UnitPrice">Null, like <paramref name="Amount"/>, for an item that is not quoted: the document says so.</param>
/// <param name="PriceDecimals">How many decimals the unit price is written with.</param>
public sealed record ProposalDocumentItem(
    int Number,
    string? CustomerLine,
    string? MaterialNumber,
    string Description,
    string? Specification,
    string? Manufacturer,
    string? PartNumber,
    decimal Quantity,
    string? Unit,
    int? DeliveryDays,
    decimal? UnitPrice,
    int PriceDecimals,
    decimal? Amount);

/// <summary>
/// What a customer receives (docs/adr/0071): the company's letterhead, the proposal's number and version, the customer's own number of its RFQ, the items with the prices the company asks, the VAT, and the terms.
/// There is no field for anything else: not for a supplier, a cost, a charge or a profit, and not for the company's own number of the RFQ. What is not here cannot reach a customer by mistake.
/// </summary>
/// <param name="Revision">0 for the original, else the number of the revision, which the document then says.</param>
/// <param name="IsDraft">It has not been sent: the document says so, so that nobody takes it for one that was.</param>
/// <param name="CustomerLines">Where the customer is.</param>
/// <param name="Attention">Whom it is for, at the customer.</param>
/// <param name="Decimals">How many decimals an amount of the currency is written with.</param>
/// <param name="VatPercent">Null for a proposal without a VAT line.</param>
public sealed record ProposalDocument(
    string CompanyName,
    IReadOnlyList<string> CompanyLines,
    string Number,
    int Revision,
    bool IsDraft,
    string CustomerName,
    IReadOnlyList<string> CustomerLines,
    string? Attention,
    string? CustomerRfqNumber,
    DateOnly Date,
    DateOnly? ValidUntil,
    string Currency,
    int Decimals,
    IReadOnlyList<ProposalDocumentItem> Items,
    decimal Total,
    decimal? VatPercent,
    decimal? VatAmount,
    decimal TotalWithVat,
    string? PaymentTerms,
    string? DeliveryTerms,
    IReadOnlyList<ProposalTermText> Terms);

/// <summary>Makes the document of a proposal as the two files a customer gets, from the same content: a PDF to read and to print, and an Excel workbook to work with.</summary>
public interface IProposalDocumentWriter
{
    byte[] Pdf(ProposalDocument document);

    byte[] Xlsx(ProposalDocument document);
}
