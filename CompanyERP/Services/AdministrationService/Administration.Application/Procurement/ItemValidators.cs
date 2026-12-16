using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using FluentValidation;

namespace CompanyERP.Administration.Application.Procurement;

internal abstract class ItemInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : ItemInput
{
    private const int MaxCustomerCodes = 200;
    private const int MaxApprovalsPerSupplier = 100;

    protected ItemInputValidator()
    {
        RuleFor(item => item.Code).Cascade(CascadeMode.Stop)
            .Must(code => OrgText.CleanRequired(code).Length > 0).WithMessage("Enter the item ID.")
            .Must(OrgText.IsCode).WithMessage("The item ID is 1 to 30 letters, digits, hyphens or underscores, with no spaces.");

        RuleFor(item => item.ProductGroupCode)
            .Must(value => (ProcurementText.Tidy(value)?.Length ?? 0) <= Item.MaxProductGroupCode)
            .WithMessage($"The product group ID can have at most {Item.MaxProductGroupCode} characters.");

        RuleFor(item => item.AdnocMaterialNumber)
            .Must(value => (ProcurementText.Tidy(value)?.Length ?? 0) <= Item.MaxAdnocMaterialNumber)
            .WithMessage($"The ADNOC material number can have at most {Item.MaxAdnocMaterialNumber} characters.");

        RuleFor(item => item.Name).Cascade(CascadeMode.Stop)
            .Must(name => ProcurementText.TidyRequired(name).Length > 0).WithMessage("Enter the item name.")
            .Must(name => ProcurementText.TidyRequired(name).Length <= Item.MaxName).WithMessage($"The name can have at most {Item.MaxName} characters.");

        RuleFor(item => item.Specification)
            .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= Item.MaxSpecification)
            .WithMessage($"The specification can have at most {Item.MaxSpecification} characters.");

        RuleFor(item => item.CustomerCodes)
            .Must(codes => codes is null || codes.Count <= MaxCustomerCodes)
            .WithMessage($"An item can have at most {MaxCustomerCodes} customer part numbers.");
        RuleForEach(item => item.CustomerCodes).ChildRules(code =>
        {
            code.RuleFor(row => row.CustomerId).NotNull().WithMessage("Choose the customer.");
            code.RuleFor(row => row.MaterialNumber).Cascade(CascadeMode.Stop)
                .Must(number => ProcurementText.TidyRequired(number).Length > 0).WithMessage("Enter the customer's part number.")
                .Must(number => ProcurementText.TidyRequired(number).Length <= ItemCustomerCode.MaxMaterialNumber)
                .WithMessage($"The part number can have at most {ItemCustomerCode.MaxMaterialNumber} characters.");
        });

        RuleFor(item => item.Manufacturers)
            .Must(manufacturers => manufacturers is null || manufacturers.Count <= SupplyLimits.MaxManufacturersPerItem)
            .WithMessage($"An item can have at most {SupplyLimits.MaxManufacturersPerItem} manufacturers.");
        RuleForEach(item => item.Manufacturers).ChildRules(manufacturer =>
        {
            manufacturer.RuleFor(row => row.ManufacturerId).NotNull().WithMessage("Choose the manufacturer.");
            NumberRule(manufacturer, row => row.PartNumber, "part number");
            NumberRule(manufacturer, row => row.ModelNumber, "model number");
            NumberRule(manufacturer, row => row.SerialNumber, "serial number");
            NumberRule(manufacturer, row => row.DrawingNumber, "drawing number");
            NumberRule(manufacturer, row => row.PositionNumber, "position number");
            NumberRule(manufacturer, row => row.TagNumber, "tag number");
            NumberRule(manufacturer, row => row.AssemblyNumber, "assembly number");
        });

        RuleFor(item => item.SupplierIds)
            .Must(suppliers => suppliers is null || suppliers.Count <= SupplyLimits.MaxSuppliersPerItem)
            .WithMessage($"An item can have at most {SupplyLimits.MaxSuppliersPerItem} suppliers.");

        RuleFor(item => item.Suppliers)
            .Must(suppliers => suppliers is null || suppliers.Count <= SupplyLimits.MaxSuppliersPerItem)
            .WithMessage($"An item can have at most {SupplyLimits.MaxSuppliersPerItem} suppliers.");
        RuleForEach(item => item.Suppliers).ChildRules(supplier =>
        {
            supplier.RuleFor(row => row.SupplierId).NotNull().WithMessage("Choose the supplier.");
            supplier.RuleFor(row => row.Approvals)
                .Must(approvals => approvals is null || approvals.Count <= MaxApprovalsPerSupplier)
                .WithMessage($"A supplier can be approved for at most {MaxApprovalsPerSupplier} things on one item.");
            supplier.RuleForEach(row => row.Approvals).ChildRules(approval =>
                approval.RuleFor(row => row.Remarks)
                    .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= ItemSupplierApproval.MaxRemarks)
                    .WithMessage($"The remarks can have at most {ItemSupplierApproval.MaxRemarks} characters."));
        });
    }

    /// <summary>One of the numbers of a manufacturer line: at most <see cref="ItemNumbers.Max"/> characters once tidied.</summary>
    private static void NumberRule(InlineValidator<ItemManufacturerInput> validator, System.Linq.Expressions.Expression<Func<ItemManufacturerInput, string?>> number, string name) =>
        validator.RuleFor(number)
            .Must(value => (ProcurementText.Tidy(value)?.Length ?? 0) <= ItemNumbers.Max)
            .WithMessage($"The {name} can have at most {ItemNumbers.Max} characters.");
}

internal sealed class CreateItemCommandValidator : ItemInputValidator<CreateItemCommand>;

internal sealed class UpdateItemCommandValidator : ItemInputValidator<UpdateItemCommand>
{
    public UpdateItemCommandValidator() =>
        RuleFor(item => item.Version).NotNull().WithMessage("Send the version of the item you are changing.");
}

internal sealed class ListItemsQueryValidator : AbstractValidator<ListItemsQuery>
{
    public ListItemsQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
