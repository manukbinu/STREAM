namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// The words on the sheet a supplier is sent, in one place: the one that writes the sheet and the one that reads it when it comes back filled in cannot disagree about them. A heading that is changed here is
/// changed for both; a sheet that is already with a supplier then no longer reads, so change one only for a good reason.
/// </summary>
public static class EnquirySheetNames
{
    // What stands above the table: the words in the first column, what they say in the third.
    public const string RfqNumber = "RFQ number";
    public const string Revision = "Revision";
    public const string SupplierId = "Supplier ID";
    public const string QuotePricesIn = "Quote prices in";

    // What the company asks.
    public const string Number = "#";
    public const string ItemId = "Our item ID";
    public const string Description = "Description";
    public const string Specification = "Specification";
    public const string Certificates = "Certificates required";
    public const string Manufacturer = "Manufacturer";
    public const string PartNumber = "Part number";
    public const string Quantity = "Quantity";
    public const string Unit = "Unit";
    public const string NeededBy = "Needed by";

    /// <summary>On the sheet of a revision only: what is asked differently from the version before.</summary>
    public const string Changed = "Changed";

    // What the supplier answers.
    public const string UnitPrice = "Unit price";
    public const string Currency = "Currency";
    public const string DeliveryDays = "Delivery time (days)";
    public const string CountryOfOrigin = "Country of origin";
    public const string OfferedManufacturer = "Manufacturer offered";
    public const string OfferedPartNumber = "Part number offered";
    public const string Remarks = "Deviation / remarks";
}
