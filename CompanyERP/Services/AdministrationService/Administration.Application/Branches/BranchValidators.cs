using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Organization;
using FluentValidation;

namespace CompanyERP.Administration.Application.Branches;

/// <summary>
/// Every rule on what the form of a branch sends. The commands derive from <see cref="BranchInput"/>, so a failure is reported against the field
/// (<c>code</c>, <c>email</c>), which is the name of the form control.
/// </summary>
internal abstract class BranchInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : BranchInput
{
    protected BranchInputValidator()
    {
        RuleFor(branch => branch.Code).CodeRule("branch");
        RuleFor(branch => branch.Name).NameRule("branch");
        RuleFor(branch => branch.Email).OptionalEmail();
        RuleFor(branch => branch.Phone).OptionalText("phone number", OrgText.MaxPhone);
        RuleFor(branch => branch.AddressLine1).OptionalText("address line", OrgText.MaxAddressLine);
        RuleFor(branch => branch.AddressLine2).OptionalText("address line", OrgText.MaxAddressLine);
        RuleFor(branch => branch.City).OptionalText("city", OrgText.MaxCity);
        RuleFor(branch => branch.State).OptionalText("state", OrgText.MaxState);
        RuleFor(branch => branch.PostalCode).OptionalText("postal code", OrgText.MaxPostalCode);
        RuleFor(branch => branch.CountryCode).OptionalCountryCode();
    }
}

internal sealed class CreateBranchCommandValidator : BranchInputValidator<CreateBranchCommand>;

internal sealed class UpdateBranchCommandValidator : BranchInputValidator<UpdateBranchCommand>
{
    public UpdateBranchCommandValidator() =>
        RuleFor(branch => branch.Version).NotNull().WithMessage("Send the version of the branch you are changing.");
}

internal sealed class ListBranchesQueryValidator : AbstractValidator<ListBranchesQuery>
{
    public ListBranchesQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
