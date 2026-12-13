using FluentValidation;

namespace CompanyERP.Administration.Application.Operations;

internal sealed class ImportRfqCommandValidator : AbstractValidator<ImportRfqCommand>
{
    private const int MostFiles = 4;

    public ImportRfqCommandValidator()
    {
        RuleFor(command => command.CustomerId).NotNull().GreaterThan(0).WithMessage("Choose the customer the RFQ is from.");
        RuleFor(command => command.FileIds).Cascade(CascadeMode.Stop)
            .Must(files => files is { Count: > 0 }).WithMessage("Choose the file to read: the customer's PDF, their Excel sheet, or both.")
            .Must(files => files!.Count <= MostFiles).WithMessage($"Read at most {MostFiles} files at a time: one PDF and one Excel sheet are read, and the rest are only kept.");
    }
}
