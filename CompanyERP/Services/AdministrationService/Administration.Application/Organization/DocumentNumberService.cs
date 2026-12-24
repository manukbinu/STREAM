using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.WorkingContexts;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Organization;

/// <summary>
/// Gives the working company's documents their numbers. A number is taken inside the transaction that saves the document: the lock of the kind and year is held to its end, so two
/// documents saved at the same moment get two numbers, and one that is not saved takes none (the sequence's change is rolled back with it). The year is the one it is in the
/// company's own time zone, so a document made after midnight on New Year's Day there carries the new year.
/// </summary>
internal sealed class DocumentNumberService(IAdministrationDb db, IOrgContext org, TimeProvider time)
{
    /// <summary>The next number of an RFQ (<c>RFQ-26-00001</c>). The sequence's change is saved with whatever the caller saves next.</summary>
    public Task<string> NextRfqNumberAsync(CancellationToken cancellationToken) => NextAsync(DocumentKinds.Rfq, DocumentNumbers.Rfq, cancellationToken);

    /// <summary>The next number of a supplier's quotation (<c>SQ-26-00001</c>), given the same way.</summary>
    public Task<string> NextSupplierQuotationNumberAsync(CancellationToken cancellationToken) => NextAsync(DocumentKinds.SupplierQuotation, DocumentNumbers.SupplierQuotation, cancellationToken);

    /// <summary>The next number of a price comparison (<c>PC-26-00001</c>), given the same way.</summary>
    public Task<string> NextPriceComparisonNumberAsync(CancellationToken cancellationToken) => NextAsync(DocumentKinds.PriceComparison, DocumentNumbers.PriceComparison, cancellationToken);

    /// <summary>The next number of a cost sheet (<c>CS-26-00001</c>), given the same way.</summary>
    public Task<string> NextCostSheetNumberAsync(CancellationToken cancellationToken) => NextAsync(DocumentKinds.CostSheet, DocumentNumbers.CostSheet, cancellationToken);

    /// <summary>The next number of a proposal (<c>PRP-26-00001</c>), given the same way.</summary>
    public Task<string> NextProposalNumberAsync(CancellationToken cancellationToken) => NextAsync(DocumentKinds.Proposal, DocumentNumbers.Proposal, cancellationToken);

    private async Task<string> NextAsync(string kind, Func<int, int, string> write, CancellationToken cancellationToken)
    {
        var company = org.CompanyId ?? throw new OrgContextNotSetException("A document number is taken in a company.");
        var year = (await WorkingContextSupport.TodayAsync(db, company, time, cancellationToken)).Year;

        await db.LockDocumentNumberAsync(kind, year, cancellationToken);

        // The first number of a year starts a sequence that is not in the database until the caller saves; a second number taken before that has to find it.
        var sequence = db.DocumentSequences.Local.FirstOrDefault(candidate => candidate.Kind == kind && candidate.Year == year && (candidate.CompanyId == company || candidate.CompanyId == 0))
            ?? await db.DocumentSequences.FirstOrDefaultAsync(candidate => candidate.Kind == kind && candidate.Year == year, cancellationToken);
        if (sequence is null)
        {
            sequence = DocumentSequence.Start(kind, year);
            db.DocumentSequences.Add(sequence);
        }

        return write(year, sequence.TakeNext());
    }
}
