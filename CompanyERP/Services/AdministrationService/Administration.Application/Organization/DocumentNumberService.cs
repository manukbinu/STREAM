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
    public async Task<string> NextRfqNumberAsync(CancellationToken cancellationToken)
    {
        var company = org.CompanyId ?? throw new OrgContextNotSetException("A document number is taken in a company.");
        var year = (await WorkingContextSupport.TodayAsync(db, company, time, cancellationToken)).Year;

        await db.LockDocumentNumberAsync(DocumentKinds.Rfq, year, cancellationToken);

        var sequence = await db.DocumentSequences.FirstOrDefaultAsync(candidate => candidate.Kind == DocumentKinds.Rfq && candidate.Year == year, cancellationToken);
        if (sequence is null)
        {
            sequence = DocumentSequence.Start(DocumentKinds.Rfq, year);
            db.DocumentSequences.Add(sequence);
        }

        return DocumentNumbers.Rfq(year, sequence.TakeNext());
    }
}
