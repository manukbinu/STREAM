using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// A certificate a line of an RFQ asks its suppliers for (docs/adr/0065). It points at one of the company's product certificates, which are read when the line is shown and when the
/// enquiry is written. Changes are logged as changes of the RFQ, and the rows go with their line.
/// </summary>
[NotAudited]
public sealed class RfqLineCertificate : CompanyEntity
{
    /// <summary>The most certificates one line can ask for.</summary>
    public const int MaxPerLine = 30;

    private RfqLineCertificate()
    {
    }

    public long RfqLineId { get; private set; }

    public long CertificateId { get; private set; }

    public static RfqLineCertificate Create(RfqLine line, long certificateId) =>
        new() { RfqLineId = line.Id, CompanyId = line.CompanyId, CertificateId = certificateId };
}
