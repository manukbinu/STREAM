using System.Security.Cryptography;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Takes a file for an RFQ, before the RFQ is saved: it belongs to nobody until a save of an RFQ names it, and is thrown away if none does within a day. Only a PDF or an Excel sheet
/// is kept, and what the file is, is decided by reading its bytes.
/// </summary>
public sealed record UploadRfqFileCommand(string? Purpose, string? FileName, byte[] Content) : ICommand<RfqFileDetail>;

/// <summary>One of an RFQ's files, to be sent to the person as a download.</summary>
public sealed record GetRfqFileQuery(long RfqId, long FileId) : IQuery<RecordFileContent>;

internal sealed class UploadRfqFileHandler(IAdministrationDb db, IPrivateFileStore store, ICallerSecurity caller, TimeProvider time)
    : IHandler<UploadRfqFileCommand, RfqFileDetail>
{
    private static readonly TimeSpan UnusedFor = TimeSpan.FromHours(24);
    private const int ClearedAtOnce = 50;

    public async Task<Result<RfqFileDetail>> HandleAsync(UploadRfqFileCommand command, CancellationToken cancellationToken)
    {
        var rules = RecordFileRules.Rfqs;

        // Whoever may add an RFQ or change one may give it a file. The endpoint can ask for only one permission, so the choice is made here.
        if (!caller.Allows(PermissionCodes.Operations.Activity.Rfqs.Rfq.Create) && !caller.Allows(PermissionCodes.Operations.Activity.Rfqs.Rfq.Edit))
        {
            return rules.NotAllowed;
        }

        var content = command.Content;
        var judged = rules.Judge(command.Purpose, command.FileName, content);
        if (judged.IsFailure)
        {
            return judged.Error;
        }

        var cutoff = time.GetUtcNow() - UnusedFor;
        var unused = await db.RfqFiles.Where(file => file.RfqId == null && file.CreatedAt < cutoff).Take(ClearedAtOnce).ToListAsync(cancellationToken);
        db.RfqFiles.RemoveRange(unused);

        var stored = await store.SaveAsync(content, cancellationToken);
        if (stored.IsFailure)
        {
            return rules.StorageUnavailable;
        }

        var accepted = judged.Value;
        var file = RfqFile.Create(accepted.FileName, accepted.ContentType, content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), stored.Value);
        db.RfqFiles.Add(file);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await store.DeleteAsync(stored.Value, CancellationToken.None);
            throw;
        }

        foreach (var old in unused)
        {
            await store.DeleteAsync(old.StorageName, cancellationToken);
        }

        return new RfqFileDetail(file.Id, file.FileName, file.ContentType, file.SizeBytes);
    }
}

/// <summary>A file is read only through its RFQ, by someone who may see that RFQ.</summary>
internal sealed class GetRfqFileHandler(IAdministrationDb db, IPrivateFileStore store) : IHandler<GetRfqFileQuery, RecordFileContent>
{
    public async Task<Result<RecordFileContent>> HandleAsync(GetRfqFileQuery query, CancellationToken cancellationToken)
    {
        // A deleted RFQ can still be looked at (from the list of deleted records), so its files can be read as well.
        if (!await db.RfqsIncludingDeleted().AnyAsync(rfq => rfq.Id == query.RfqId, cancellationToken))
        {
            return RfqErrorsOf.NotFound;
        }

        var file = await db.RfqFiles.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == query.FileId && candidate.RfqId == query.RfqId, cancellationToken);
        if (file is null)
        {
            return RecordFileRules.Rfqs.NotFound;
        }

        var opened = await store.OpenReadAsync(file.StorageName, cancellationToken);
        return opened.IsFailure ? RecordFileRules.Rfqs.NotFound : new RecordFileContent(file.FileName, file.ContentType, opened.Value);
    }
}
