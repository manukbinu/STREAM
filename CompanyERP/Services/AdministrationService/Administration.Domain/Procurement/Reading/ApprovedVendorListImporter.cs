using CompanyERP.Administration.Domain.Countries;
using CompanyERP.Administration.Domain.Operations.Reading;

namespace CompanyERP.Administration.Domain.Procurement.Reading;

/// <summary>An item the company holds (not deleted). <paramref name="Key"/> is its ID in key form (<see cref="VendorListNumbers.Key"/>).</summary>
public sealed record ExistingVendorItem(long Id, string Key, bool IsActive);

/// <summary>
/// A supplier the company holds (not deleted). <paramref name="Reachable"/> is whether the person may see and change it: a supplier that is kept branch-wise and belongs to another branch is not.
/// A manufacturer is a supplier of the company's Manufacturer category (docs/adr/0063): <paramref name="IsManufacturer"/> says this is one, and then <paramref name="NormalizedAliases"/> are the other
/// names it goes by, in the form <see cref="ProcurementText.Normalize"/> gives. Suppliers and manufacturers are one list of IDs: a number is the ID of one record, whichever role the file gives it.
/// A manufacturer is found whichever branch keeps its record, so whether it is reachable matters only to a row that names it as a vendor.
/// </summary>
public sealed record ExistingVendorSupplier(
    long Id,
    string Key,
    string NormalizedName,
    bool IsActive,
    bool Reachable,
    bool IsManufacturer = false,
    IReadOnlyList<string>? NormalizedAliases = null);

/// <summary>
/// A main group or a sub group the company holds (not deleted), which an item that the list adds is placed under, and which a supplier is linked to. <paramref name="ParentId"/> is the main
/// group a sub group sits under (none for a main group); when it is not given the main group is found by the sub group's number.
/// </summary>
public sealed record ExistingVendorGroup(long Id, string Key, ProductGroupLevel Level, long? ParentId = null);

/// <summary>
/// What is linked already, by the ids of the records. An approval whose manufacturer is null is one for local manufacture. <paramref name="ItemManufacturers"/> are the manufacturers an item is
/// of, and <paramref name="SupplierGroups"/> the main groups and sub groups a supplier deals in; left out they are taken to be none.
/// </summary>
public sealed record ExistingVendorLinks(
    IReadOnlySet<(long ItemId, long SupplierId)> ItemSuppliers,
    IReadOnlySet<(long SupplierId, long ManufacturerId)> SupplierManufacturers,
    IReadOnlySet<(long ItemId, long SupplierId, long? ManufacturerId)> Approvals,
    IReadOnlySet<(long ItemId, long ManufacturerId)>? ItemManufacturers = null,
    IReadOnlySet<(long SupplierId, long GroupId)>? SupplierGroups = null);

/// <summary>
/// Everything the plan needs to know of the company: what it holds already (live records only, every key in key form; the manufacturers are among the suppliers), the countries of its list, and the
/// vendors the person left out.
/// </summary>
public sealed record VendorListContext(
    IReadOnlyList<ExistingVendorItem> Items,
    IReadOnlyList<ExistingVendorSupplier> Suppliers,
    IReadOnlyList<ExistingVendorGroup> Groups,
    IReadOnlyList<CountryName> Countries,
    ExistingVendorLinks Links,
    IReadOnlySet<string> LeftOut);

/// <summary>
/// A record the plan refers to: one the company has already (<paramref name="ExistingId"/>), or one the import makes (null; it is found among the new ones by <paramref name="Key"/>). The key
/// is the record's ID: a manufacturer is a supplier (docs/adr/0063), so a vendor and a manufacturer with one key are one record.
/// </summary>
public readonly record struct VendorRef(string Key, long? ExistingId);

/// <summary>An item the list adds: its ID is the key, its name the description the file gives, and its group the main group or sub group its number starts with (none when no group's number is).</summary>
public sealed record PlannedVendorItem(string Key, string Name, long? GroupId, string? GroupKey, int Row);

/// <summary>
/// A manufacturer the list adds: its ID is the key; the country is the one the file names when the company's list has it. It is made as a supplier of the Manufacturer category. When the file
/// gives the same number as a vendor too, the two are one record (see <see cref="ApprovedVendorImportPlan.NewRecords"/>).
/// </summary>
public sealed record PlannedVendorManufacturer(string Key, string Name, string? CountryCode, int Row);

/// <summary>A supplier the list adds, named as a vendor: its ID is the key.</summary>
public sealed record PlannedVendorSupplier(string Key, string Name, int Row);

/// <summary>
/// A supplier the import makes, once: a vendor, a manufacturer (a supplier of the Manufacturer category, with the country the file names), or one that the file gives as both under one number.
/// A record that is both is made as a manufacturer, under the vendor's name.
/// </summary>
public sealed record PlannedVendorRecord(string Key, string Name, int Row, bool IsManufacturer, string? CountryCode);

/// <summary>A supplier named for an item that it was not named for.</summary>
public sealed record PlannedItemSupplier(VendorRef Item, VendorRef Supplier);

/// <summary>A manufacturer a supplier deals in that it did not.</summary>
public sealed record PlannedSupplierManufacturer(VendorRef Supplier, VendorRef Manufacturer);

/// <summary>What a supplier is approved for on an item: a manufacturer, or local manufacture (<paramref name="Manufacturer"/> is null), with the remark the file makes.</summary>
public sealed record PlannedApproval(VendorRef Item, VendorRef Supplier, VendorRef? Manufacturer, string? Remarks, int Row);

/// <summary>A manufacturer of an item that it did not have: the list names it for the item, whichever vendor it names it with.</summary>
public sealed record PlannedItemManufacturer(VendorRef Item, VendorRef Manufacturer);

/// <summary>A main group or a sub group a supplier deals in that it did not: the group an item the supplier is named for belongs to, by the item's number, and the main group over a sub group.</summary>
public sealed record PlannedSupplierGroup(VendorRef Supplier, long GroupId, string GroupKey);

/// <summary>
/// What loading a list would do: what is added (each list in the order the file first gives it), every remark (most urgent first), and the counts the person is told. Every row of the file
/// is exactly one of loaded, left out (its vendor is among those the person left out) or refused (the reading's, or the plan's).
/// </summary>
public sealed record ApprovedVendorImportPlan(
    IReadOnlyList<PlannedVendorItem> NewItems,
    IReadOnlyList<PlannedVendorManufacturer> NewManufacturers,
    IReadOnlyList<PlannedVendorSupplier> NewSuppliers,
    IReadOnlyList<PlannedItemSupplier> NewItemSuppliers,
    IReadOnlyList<PlannedSupplierManufacturer> NewSupplierManufacturers,
    IReadOnlyList<PlannedApproval> NewApprovals,
    IReadOnlyList<PlannedItemManufacturer> NewItemManufacturers,
    IReadOnlyList<PlannedSupplierGroup> NewSupplierGroups,
    IReadOnlyList<VendorListRemark> Remarks,
    int RowsRead,
    int RowsLeftOut,
    int RowsRefused,
    int SuppliersExisting,
    int ManufacturersExisting,
    int ItemsExisting,
    int ItemSuppliersExisting,
    int SupplierManufacturersExisting,
    int ApprovalsExisting,
    int ItemManufacturersExisting,
    int SupplierGroupsExisting)
{
    /// <summary>The rows that are neither left out nor refused: the ones whose approvals are loaded (or are there already).</summary>
    public int RowsLoaded => RowsRead - RowsLeftOut - RowsRefused;

    /// <summary>
    /// The suppliers to make, each once, in the order of the row that first names it: a number the file gives as a vendor and as a manufacturer is one record, made as a manufacturer (its name is the
    /// vendor's). <see cref="NewSuppliers"/> and <see cref="NewManufacturers"/> are the same records by the role the file gives them, which is what the counts say; this is what is saved, so that one
    /// number is never made twice.
    /// </summary>
    public IReadOnlyList<PlannedVendorRecord> NewRecords
    {
        get
        {
            var makers = NewManufacturers.ToDictionary(maker => maker.Key, StringComparer.Ordinal);
            var records = NewSuppliers
                .Select(vendor => makers.TryGetValue(vendor.Key, out var maker)
                    ? new PlannedVendorRecord(vendor.Key, vendor.Name, Math.Min(vendor.Row, maker.Row), true, maker.CountryCode)
                    : new PlannedVendorRecord(vendor.Key, vendor.Name, vendor.Row, false, null))
                .ToList();
            var vendors = NewSuppliers.Select(vendor => vendor.Key).ToHashSet(StringComparer.Ordinal);
            records.AddRange(NewManufacturers.Where(maker => !vendors.Contains(maker.Key)).Select(maker => new PlannedVendorRecord(maker.Key, maker.Name, maker.Row, true, maker.CountryCode)));
            return [.. records.OrderBy(record => record.Row)];
        }
    }
}

/// <summary>
/// Decides what loading a customer's approved vendor list does to the company's items, suppliers and manufacturers, row by row. A vendor, a manufacturer and an item are found by their
/// numbers (the vendor number is the supplier's ID, the manufacturer's number its ID, the product group number the item's ID): one the company has is used as it is, one it has not is added.
/// A manufacturer is a supplier of the Manufacturer category (docs/adr/0063), so vendor numbers and manufacturer numbers are one list of IDs: a number the file gives as both is one record, a vendor
/// that is a manufacturer deals in no row of its own make, and a manufacturer number that is the ID of a supplier of another category leaves its rows out until a person gives that supplier the category.
/// The import only adds: nothing the company has is changed, deleted or switched on or off, so a name completed by hand survives the next list; a difference is a remark. A row whose record is
/// switched off, or which the person may not see, is left out with a remark, and so is a row that would take a supplier or an item past what its window holds. Pure and in file order.
/// <para>
/// Besides the suppliers an item is named for, the manufacturers a supplier deals in and what it is approved for, a row that is loaded adds to the item the manufacturer it names (the item's list
/// of manufacturers: every manufacturer the list names for it, whichever vendor names it) and to the supplier the main group and the sub group the item's number starts with (what the
/// supplier deals in). Both only add, and are skipped with a remark when the item or the supplier is at what its window holds.
/// </para>
/// </summary>
public static class ApprovedVendorListImporter
{
    /// <summary>How much of a name a remark quotes.</summary>
    private const int ShownLength = 60;

    public static ApprovedVendorImportPlan Plan(VendorListReading reading, VendorListContext context)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(context);

        return new Planner(reading, context).Run();
    }

    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    private static string Shown(string text) => text.Length <= ShownLength ? text : string.Concat(text.AsSpan(0, ShownLength - 3), "...");

    private enum ApprovalKind
    {
        /// <summary>The row names no manufacturer and is not local manufacture: the supplier is named for the item and nothing more.</summary>
        None = 0,

        /// <summary>Local manufacture: an approval without a manufacturer.</summary>
        Local = 1,

        /// <summary>A manufacturer, by its number or by its name.</summary>
        Named = 2,
    }

    private enum NameOnlyProblem
    {
        Missing = 0,
        Ambiguous = 1,
    }

    private sealed class ItemState(string key, ExistingVendorItem? existing, int firstRow, int suppliers)
    {
        public string Key { get; } = key;

        public ExistingVendorItem? Existing { get; } = existing;

        public int FirstRow { get; } = firstRow;

        /// <summary>How many rows (not left out) name it.</summary>
        public int Rows { get; set; }

        /// <summary>The first description the file gives it.</summary>
        public string? Description { get; set; }

        public bool DescriptionVaries { get; set; }

        public bool Loaded { get; set; }

        /// <summary>How many suppliers it has: those it has and those the plan gives it.</summary>
        public int Suppliers { get; set; } = suppliers;

        public int LimitRows { get; set; }

        public int LimitFirstRow { get; set; }

        /// <summary>How many manufacturers it has: those it has and those the plan adds.</summary>
        public int Manufacturers { get; set; }

        /// <summary>How many manufacturers the item could not be given because it is at its limit.</summary>
        public int ManufacturerLimitLinks { get; set; }

        public int ManufacturerLimitFirstRow { get; set; }

        public bool Inactive => Existing is { IsActive: false };

        public VendorRef Ref => new(Key, Existing?.Id);
    }

    private sealed class SupplierState(string key, ExistingVendorSupplier? existing, int firstRow, string name, int items, int manufacturers)
    {
        public string Key { get; } = key;

        public ExistingVendorSupplier? Existing { get; } = existing;

        public int FirstRow { get; } = firstRow;

        public string Name { get; } = name;

        public int Rows { get; set; }

        public bool NameVaries { get; set; }

        public bool Loaded { get; set; }

        /// <summary>How many items it is named for: those it is and those the plan names it for.</summary>
        public int Items { get; set; } = items;

        /// <summary>How many manufacturers it deals in: those it does and those the plan gives it.</summary>
        public int Manufacturers { get; set; } = manufacturers;

        public int ItemLimitRows { get; set; }

        public int ManufacturerLimitRows { get; set; }

        public int LimitFirstRow { get; set; }

        /// <summary>How many main groups and sub groups it deals in: those it does and those the plan adds.</summary>
        public int Groups { get; set; }

        /// <summary>How many groups the supplier could not be given because it is at its limit.</summary>
        public int GroupLimitLinks { get; set; }

        public int GroupLimitFirstRow { get; set; }

        public bool Unreachable => Existing is { Reachable: false };

        public bool Inactive => Existing is { Reachable: true, IsActive: false };

        public VendorRef Ref => new(Key, Existing?.Id);
    }

    /// <summary>A manufacturer a row names: the supplier of the Manufacturer category the company has by that number, or a new one. <see cref="Existing"/> may be a supplier of another category (<see cref="NotManufacturer"/>).</summary>
    private sealed class ManufacturerState(string key, ExistingVendorSupplier? existing, int firstRow, string name, string? countryText)
    {
        public string Key { get; } = key;

        public ExistingVendorSupplier? Existing { get; } = existing;

        public int FirstRow { get; } = firstRow;

        public string Name { get; } = name;

        public string? CountryText { get; set; } = countryText;

        public string? CountryCode { get; set; }

        /// <summary>The countries later rows give that are not the first one's (as written), for a remark if they name another country.</summary>
        public List<string> OtherCountries { get; } = [];

        public int Rows { get; set; }

        public bool NameVaries { get; set; }

        public bool Loaded { get; set; }

        /// <summary>The number is the ID of a supplier of the company that is not in the Manufacturer category: only a person gives it the category.</summary>
        public bool NotManufacturer => Existing is { IsManufacturer: false };

        public bool Inactive => Existing is { IsManufacturer: true, IsActive: false };

        public VendorRef Ref => new(Key, Existing?.Id);
    }

    /// <summary>Rows that name a manufacturer by its name alone, and the company has none of that name or more than one.</summary>
    private sealed class NameOnlyState(string name, int firstRow, NameOnlyProblem problem)
    {
        public string Name { get; } = name;

        public int FirstRow { get; } = firstRow;

        public NameOnlyProblem Problem { get; } = problem;

        public int Rows { get; set; }
    }

    private sealed class LeftOutVendor(string key, int firstRow)
    {
        public string Key { get; } = key;

        public int FirstRow { get; } = firstRow;

        public int Rows { get; set; }
    }

    /// <summary>A row with the records it names. <see cref="Manufacturer"/> is null for local manufacture and for a row that names none.</summary>
    private sealed class Candidate(VendorListRow source, ItemState item, SupplierState supplier, ManufacturerState? manufacturer, ApprovalKind kind, NameOnlyState? nameOnly)
    {
        public VendorListRow Source { get; } = source;

        public ItemState Item { get; } = item;

        public SupplierState Supplier { get; } = supplier;

        public ManufacturerState? Manufacturer { get; } = manufacturer;

        public ApprovalKind Kind { get; } = kind;

        public NameOnlyState? NameOnly { get; } = nameOnly;
    }

    private readonly record struct LoadedRow(int Row, string? Remarks);

    private sealed class Planner
    {
        private readonly VendorListReading _reading;
        private readonly VendorListContext _context;

        private readonly Dictionary<string, ExistingVendorItem> _existingItems = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ExistingVendorSupplier> _existingSuppliers = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ExistingVendorGroup> _groups = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<ExistingVendorSupplier>> _manufacturersByName = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _supplierKeyByName = new(StringComparer.Ordinal);
        private readonly Dictionary<long, ExistingVendorGroup> _groupById = [];
        private readonly Dictionary<long, int> _itemsOfSupplier = [];
        private readonly Dictionary<long, int> _suppliersOfItem = [];
        private readonly Dictionary<long, int> _manufacturersOfSupplier = [];
        private readonly Dictionary<long, int> _manufacturersOfItem = [];
        private readonly Dictionary<long, int> _groupsOfSupplier = [];

        private readonly Dictionary<string, ItemState> _itemByKey = new(StringComparer.Ordinal);
        private readonly Dictionary<string, SupplierState> _supplierByKey = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ManufacturerState> _manufacturerByKey = new(StringComparer.Ordinal);
        private readonly Dictionary<long, ManufacturerState> _manufacturerById = [];
        private readonly Dictionary<string, NameOnlyState> _nameOnly = new(StringComparer.Ordinal);
        private readonly Dictionary<string, LeftOutVendor> _leftOutByKey = new(StringComparer.Ordinal);

        private readonly List<ItemState> _itemOrder = [];
        private readonly List<SupplierState> _supplierOrder = [];
        private readonly List<ManufacturerState> _manufacturerOrder = [];
        private readonly List<LeftOutVendor> _leftOutOrder = [];
        private readonly List<Candidate> _candidates = [];

        private readonly HashSet<(ItemState, SupplierState)> _itemSupplierLinks = [];
        private readonly HashSet<(SupplierState, ManufacturerState)> _supplierManufacturerLinks = [];
        private readonly HashSet<(ItemState, ManufacturerState)> _itemManufacturerLinks = [];
        private readonly HashSet<(SupplierState, long)> _supplierGroupLinks = [];
        private readonly Dictionary<(ItemState, SupplierState, ManufacturerState?, ApprovalKind), LoadedRow> _loadedRows = [];

        private readonly List<PlannedVendorItem> _newItems = [];
        private readonly List<ItemState> _newItemStates = [];
        private readonly List<PlannedVendorManufacturer> _newManufacturers = [];
        private readonly List<PlannedVendorSupplier> _newSuppliers = [];
        private readonly List<PlannedItemSupplier> _newItemSuppliers = [];
        private readonly List<PlannedSupplierManufacturer> _newSupplierManufacturers = [];
        private readonly List<PlannedApproval> _newApprovals = [];
        private readonly List<PlannedItemManufacturer> _newItemManufacturers = [];
        private readonly List<PlannedSupplierGroup> _newSupplierGroups = [];
        private readonly List<VendorListRemark> _remarks = [];

        private CountryNames.NameIndex? _countries;
        private int _leftOutRows;
        private int _planRefused;
        private int _itemsExisting;
        private int _suppliersExisting;
        private int _manufacturersExisting;
        private int _itemSuppliersExisting;
        private int _supplierManufacturersExisting;
        private int _approvalsExisting;
        private int _itemManufacturersExisting;
        private int _supplierGroupsExisting;

        public Planner(VendorListReading reading, VendorListContext context)
        {
            _reading = reading;
            _context = context;

            foreach (var item in context.Items)
            {
                _existingItems.TryAdd(item.Key, item);
            }

            foreach (var supplier in context.Suppliers)
            {
                _existingSuppliers.TryAdd(supplier.Key, supplier);
                if (supplier.Reachable)
                {
                    _supplierKeyByName.TryAdd(supplier.NormalizedName, supplier.Key);
                }
            }

            // The manufacturers are the suppliers of the Manufacturer category, found by the words a file uses for them as well as by their numbers.
            foreach (var manufacturer in context.Suppliers.Where(supplier => supplier.IsManufacturer))
            {
                foreach (var name in (manufacturer.NormalizedAliases ?? []).Prepend(manufacturer.NormalizedName).Distinct(StringComparer.Ordinal))
                {
                    if (!_manufacturersByName.TryGetValue(name, out var named))
                    {
                        named = [];
                        _manufacturersByName[name] = named;
                    }

                    // A context that holds a record twice is read with the first of it.
                    if (named.TrueForAll(held => held.Id != manufacturer.Id))
                    {
                        named.Add(manufacturer);
                    }
                }
            }

            foreach (var group in context.Groups)
            {
                if (group.Level != ProductGroupLevel.Product)
                {
                    _groups.TryAdd(group.Key, group);
                    _groupById.TryAdd(group.Id, group);
                }
            }

            foreach (var (itemId, supplierId) in context.Links.ItemSuppliers)
            {
                _itemsOfSupplier[supplierId] = _itemsOfSupplier.GetValueOrDefault(supplierId) + 1;
                _suppliersOfItem[itemId] = _suppliersOfItem.GetValueOrDefault(itemId) + 1;
            }

            foreach (var (supplierId, _) in context.Links.SupplierManufacturers)
            {
                _manufacturersOfSupplier[supplierId] = _manufacturersOfSupplier.GetValueOrDefault(supplierId) + 1;
            }

            foreach (var (itemId, _) in context.Links.ItemManufacturers ?? new HashSet<(long, long)>())
            {
                _manufacturersOfItem[itemId] = _manufacturersOfItem.GetValueOrDefault(itemId) + 1;
            }

            foreach (var (supplierId, _) in context.Links.SupplierGroups ?? new HashSet<(long, long)>())
            {
                _groupsOfSupplier[supplierId] = _groupsOfSupplier.GetValueOrDefault(supplierId) + 1;
            }
        }

        private CountryNames.NameIndex CountryIndex => _countries ??= CountryNames.NameIndex.Of(_context.Countries);

        public ApprovedVendorImportPlan Run()
        {
            foreach (var row in _reading.Rows)
            {
                if (_context.LeftOut.Contains(row.VendorNumber))
                {
                    LeaveOut(row);
                    continue;
                }

                _candidates.Add(Resolve(row));
            }

            foreach (var candidate in _candidates)
            {
                if (IsRefused(candidate) || !Load(candidate))
                {
                    _planRefused++;
                }
            }

            RemarkAboutVendorsLeftOut();
            RemarkAboutItems();
            RemarkAboutSuppliers();
            RemarkAboutManufacturers();
            RemarkAboutManufacturersWithoutNumber();

            var remarks = _reading.Remarks.Concat(_remarks)
                .OrderByDescending(remark => remark.Severity)
                .ThenBy(remark => remark.Row)
                .ThenBy(remark => remark.Code, StringComparer.Ordinal)
                .ToList();

            return new ApprovedVendorImportPlan(
                _newItems,
                _newManufacturers,
                _newSuppliers,
                _newItemSuppliers,
                _newSupplierManufacturers,
                _newApprovals,
                _newItemManufacturers,
                _newSupplierGroups,
                remarks,
                _reading.RowsRead,
                _leftOutRows,
                _reading.Refused + _planRefused,
                _suppliersExisting,
                _manufacturersExisting,
                _itemsExisting,
                _itemSuppliersExisting,
                _supplierManufacturersExisting,
                _approvalsExisting,
                _itemManufacturersExisting,
                _supplierGroupsExisting);
        }

        // ---- Finding what a row names ----

        private void LeaveOut(VendorListRow row)
        {
            _leftOutRows++;
            if (!_leftOutByKey.TryGetValue(row.VendorNumber, out var vendor))
            {
                vendor = new LeftOutVendor(row.VendorNumber, row.Row);
                _leftOutByKey[row.VendorNumber] = vendor;
                _leftOutOrder.Add(vendor);
            }

            vendor.Rows++;
        }

        private Candidate Resolve(VendorListRow row)
        {
            var item = ItemFor(row);
            var supplier = SupplierFor(row);

            if (row.IsLocal)
            {
                return new Candidate(row, item, supplier, null, ApprovalKind.Local, null);
            }

            if (row.ManufacturerNumber is { } number)
            {
                return new Candidate(row, item, supplier, ManufacturerByNumber(row, number), ApprovalKind.Named, null);
            }

            if (row.ManufacturerName is { } name)
            {
                return ManufacturerByName(row, item, supplier, name);
            }

            return new Candidate(row, item, supplier, null, ApprovalKind.None, null);
        }

        private ItemState ItemFor(VendorListRow row)
        {
            if (!_itemByKey.TryGetValue(row.ItemNumber, out var state))
            {
                _existingItems.TryGetValue(row.ItemNumber, out var existing);
                var suppliers = existing is null ? 0 : _suppliersOfItem.GetValueOrDefault(existing.Id);
                state = new ItemState(row.ItemNumber, existing, row.Row, suppliers) { Manufacturers = existing is null ? 0 : _manufacturersOfItem.GetValueOrDefault(existing.Id) };
                _itemByKey[row.ItemNumber] = state;
                _itemOrder.Add(state);
            }

            state.Rows++;
            if (row.ItemDescription is { } description)
            {
                if (state.Description is null)
                {
                    state.Description = description;
                }
                else if (!string.Equals(state.Description, description, StringComparison.OrdinalIgnoreCase))
                {
                    state.DescriptionVaries = true;
                }
            }

            return state;
        }

        private SupplierState SupplierFor(VendorListRow row)
        {
            if (!_supplierByKey.TryGetValue(row.VendorNumber, out var state))
            {
                _existingSuppliers.TryGetValue(row.VendorNumber, out var existing);
                var items = existing is null ? 0 : _itemsOfSupplier.GetValueOrDefault(existing.Id);
                var manufacturers = existing is null ? 0 : _manufacturersOfSupplier.GetValueOrDefault(existing.Id);
                state = new SupplierState(row.VendorNumber, existing, row.Row, row.VendorName, items, manufacturers) { Groups = existing is null ? 0 : _groupsOfSupplier.GetValueOrDefault(existing.Id) };
                _supplierByKey[row.VendorNumber] = state;
                _supplierOrder.Add(state);
            }

            state.Rows++;
            if (!string.Equals(state.Name, row.VendorName, StringComparison.OrdinalIgnoreCase))
            {
                state.NameVaries = true;
            }

            return state;
        }

        /// <summary>
        /// The manufacturer a row names by its number: the company's, or a new one that every row with the same number is one record of. The number is an ID among the suppliers' (a manufacturer is a
        /// supplier of the Manufacturer category): when the company has a supplier of another category by it, the row names no manufacturer the company has, and is left out.
        /// </summary>
        private ManufacturerState ManufacturerByNumber(VendorListRow row, string number)
        {
            if (!_manufacturerByKey.TryGetValue(number, out var state))
            {
                _existingSuppliers.TryGetValue(number, out var existing);
                if (existing is not null && _manufacturerById.TryGetValue(existing.Id, out state))
                {
                    _manufacturerByKey[number] = state;
                }
                else
                {
                    state = NewManufacturerState(number, existing, row);
                    _manufacturerByKey[number] = state;
                }
            }

            Note(state, row);
            return state;
        }

        /// <summary>
        /// The manufacturer a row names by its name alone: the one manufacturer of the company that goes by it (by its name or by another name of it). A name that none goes by, or that more than
        /// one does, finds nobody: the row is left out, because a manufacturer is never guessed and a new one cannot be made without a number.
        /// </summary>
        private Candidate ManufacturerByName(VendorListRow row, ItemState item, SupplierState supplier, string name)
        {
            var normalized = ProcurementText.Normalize(name);
            _manufacturersByName.TryGetValue(normalized, out var found);

            if (found is { Count: 1 })
            {
                var existing = found[0];
                if (!_manufacturerById.TryGetValue(existing.Id, out var state))
                {
                    state = NewManufacturerState(existing.Key, existing, row);
                    _manufacturerByKey.TryAdd(existing.Key, state);
                }

                Note(state, row);
                return new Candidate(row, item, supplier, state, ApprovalKind.Named, null);
            }

            if (!_nameOnly.TryGetValue(normalized, out var nameOnly))
            {
                nameOnly = new NameOnlyState(name, row.Row, found is null ? NameOnlyProblem.Missing : NameOnlyProblem.Ambiguous);
                _nameOnly[normalized] = nameOnly;
            }

            nameOnly.Rows++;
            return new Candidate(row, item, supplier, null, ApprovalKind.Named, nameOnly);
        }

        private ManufacturerState NewManufacturerState(string key, ExistingVendorSupplier? existing, VendorListRow row)
        {
            var state = new ManufacturerState(key, existing, row.Row, row.ManufacturerName ?? key, row.CountryText);
            if (existing is not null)
            {
                _manufacturerById[existing.Id] = state;
            }

            _manufacturerOrder.Add(state);
            return state;
        }

        private static void Note(ManufacturerState state, VendorListRow row)
        {
            state.Rows++;
            if (row.ManufacturerName is { } name && !string.Equals(state.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                state.NameVaries = true;
            }

            if (row.CountryText is { } country)
            {
                if (state.CountryText is null)
                {
                    state.CountryText = country;
                }
                else if (!string.Equals(state.CountryText, country, StringComparison.OrdinalIgnoreCase)
                    && !state.OtherCountries.Contains(country, StringComparer.OrdinalIgnoreCase))
                {
                    state.OtherCountries.Add(country);
                }
            }
        }

        // ---- Deciding what becomes of a row ----

        private static bool IsRefused(Candidate candidate) =>
            candidate.NameOnly is not null
            || candidate.Item.Inactive
            || candidate.Supplier.Unreachable
            || candidate.Supplier.Inactive
            || candidate.Manufacturer is { Inactive: true }
            || candidate.Manufacturer is { NotManufacturer: true };

        /// <summary>Loads a row: what it names is added or found, and what it links is planned unless a window would hold more than its limit. False when the limit refuses it.</summary>
        private bool Load(Candidate candidate)
        {
            var row = candidate.Source;
            var item = candidate.Item;
            var supplier = candidate.Supplier;
            var manufacturer = candidate.Manufacturer;
            var rowKey = (item, supplier, manufacturer, candidate.Kind);

            if (_loadedRows.TryGetValue(rowKey, out var earlier))
            {
                var remarkDiffers = !string.Equals(earlier.Remarks, row.Remarks, StringComparison.Ordinal);
                _remarks.Add(new VendorListRemark(
                    row.Row,
                    row.VendorNumber,
                    "row_repeated",
                    ReadSeverity.Info,
                    $"Row {row.Row} says again what row {earlier.Row} says (vendor {row.VendorNumber}, item {row.ItemNumber}), and adds nothing{(remarkDiffers ? "; its remark is not used" : string.Empty)}."));
                return true;
            }

            // A manufacturer sells its own make: a row whose vendor is the manufacturer (one number) is an approval for itself and needs no link to a manufacturer it deals in.
            var itsOwnMake = manufacturer is not null && string.Equals(manufacturer.Key, supplier.Key, StringComparison.Ordinal);
            var itemSupplierKnown = _itemSupplierLinks.Contains((item, supplier));
            var newItemSupplier = !itemSupplierKnown && !ExistsItemSupplier(item, supplier);
            var manufacturerLinkKnown = manufacturer is null || itsOwnMake || _supplierManufacturerLinks.Contains((supplier, manufacturer));
            var newManufacturerLink = !manufacturerLinkKnown && !ExistsSupplierManufacturer(supplier, manufacturer!);

            var blocked = false;
            if (newItemSupplier)
            {
                if (supplier.Items >= SupplyLimits.MaxItemsPerSupplier)
                {
                    supplier.ItemLimitRows++;
                    NoteLimit(supplier, row.Row);
                    blocked = true;
                }

                if (item.Suppliers >= SupplyLimits.MaxSuppliersPerItem)
                {
                    if (item.LimitRows++ == 0)
                    {
                        item.LimitFirstRow = row.Row;
                    }

                    blocked = true;
                }
            }

            if (newManufacturerLink && supplier.Manufacturers >= SupplyLimits.MaxManufacturersPerSupplier)
            {
                supplier.ManufacturerLimitRows++;
                NoteLimit(supplier, row.Row);
                blocked = true;
            }

            if (blocked)
            {
                return false;
            }

            Use(item);
            Use(supplier);
            if (manufacturer is not null)
            {
                Use(manufacturer);
            }

            if (!itemSupplierKnown)
            {
                _itemSupplierLinks.Add((item, supplier));
                if (newItemSupplier)
                {
                    _newItemSuppliers.Add(new PlannedItemSupplier(item.Ref, supplier.Ref));
                    supplier.Items++;
                    item.Suppliers++;
                }
                else
                {
                    _itemSuppliersExisting++;
                }
            }

            if (!manufacturerLinkKnown)
            {
                _supplierManufacturerLinks.Add((supplier, manufacturer!));
                if (newManufacturerLink)
                {
                    _newSupplierManufacturers.Add(new PlannedSupplierManufacturer(supplier.Ref, manufacturer!.Ref));
                    supplier.Manufacturers++;
                }
                else
                {
                    _supplierManufacturersExisting++;
                }
            }

            // The manufacturer the row names is one of the item's (whoever names it), and the supplier deals in the groups the item's number starts with.
            if (manufacturer is not null)
            {
                PlanItemManufacturer(item, manufacturer, row.Row);
            }

            PlanSupplierGroups(item, supplier, row.Row);

            if (candidate.Kind == ApprovalKind.None)
            {
                _remarks.Add(new VendorListRemark(
                    row.Row,
                    row.VendorNumber,
                    "row_no_manufacturer",
                    ReadSeverity.Info,
                    $"Row {row.Row} names no manufacturer, so vendor {row.VendorNumber} is named for item {row.ItemNumber} and nothing is said about what it is approved for."));
            }
            else if (ExistsApproval(item, supplier, manufacturer))
            {
                _approvalsExisting++;
            }
            else
            {
                _newApprovals.Add(new PlannedApproval(item.Ref, supplier.Ref, manufacturer?.Ref, row.Remarks, row.Row));
            }

            _loadedRows[rowKey] = new LoadedRow(row.Row, row.Remarks);
            return true;
        }

        private static void NoteLimit(SupplierState supplier, int row)
        {
            if (supplier.LimitFirstRow == 0)
            {
                supplier.LimitFirstRow = row;
            }
        }

        /// <summary>
        /// The manufacturer a loaded row names is one of the item's manufacturers, whichever vendor the row is about. Each manufacturer is decided once for an item: planned, there already, or left out when
        /// the item is at what its window holds.
        /// </summary>
        private void PlanItemManufacturer(ItemState item, ManufacturerState manufacturer, int row)
        {
            if (!_itemManufacturerLinks.Add((item, manufacturer)))
            {
                return;
            }

            if (item.Existing is { } existingItem && manufacturer.Existing is { } existingManufacturer && (_context.Links.ItemManufacturers?.Contains((existingItem.Id, existingManufacturer.Id)) ?? false))
            {
                _itemManufacturersExisting++;
                return;
            }

            if (item.Manufacturers >= SupplyLimits.MaxManufacturersPerItem)
            {
                if (item.ManufacturerLimitLinks++ == 0)
                {
                    item.ManufacturerLimitFirstRow = row;
                }

                return;
            }

            _newItemManufacturers.Add(new PlannedItemManufacturer(item.Ref, manufacturer.Ref));
            item.Manufacturers++;
        }

        /// <summary>
        /// The groups an item's number starts with (the longest leading part of it that is a main group or a sub group, and, for a sub group, the main group over it) are groups the supplier named for the
        /// item deals in. Each group is decided once for a supplier: planned, there already, or left out when the supplier is at what its window holds.
        /// </summary>
        private void PlanSupplierGroups(ItemState item, SupplierState supplier, int row)
        {
            foreach (var group in GroupsOf(item))
            {
                if (!_supplierGroupLinks.Add((supplier, group.Id)))
                {
                    continue;
                }

                if (supplier.Existing is { } existingSupplier && (_context.Links.SupplierGroups?.Contains((existingSupplier.Id, group.Id)) ?? false))
                {
                    _supplierGroupsExisting++;
                    continue;
                }

                if (supplier.Groups >= SupplyLimits.MaxProductGroupsPerSupplier)
                {
                    if (supplier.GroupLimitLinks++ == 0)
                    {
                        supplier.GroupLimitFirstRow = row;
                    }

                    continue;
                }

                _newSupplierGroups.Add(new PlannedSupplierGroup(supplier.Ref, group.Id, group.Key));
                supplier.Groups++;
            }
        }

        /// <summary>The group an item's number starts with, and for a sub group the main group over it. Nothing when no group's number is the start of the item's.</summary>
        private IEnumerable<ExistingVendorGroup> GroupsOf(ItemState item)
        {
            var key = ProductGroupNumbers.LongestLeadingGroup(item.Key, _groups.ContainsKey);
            if (key is null)
            {
                yield break;
            }

            var group = _groups[key];
            yield return group;

            if (group.Level != ProductGroupLevel.Sub)
            {
                yield break;
            }

            // The main group over a sub group: the one its record says, or else the longest leading part of its number that is a main group.
            if (group.ParentId is { } parent && _groupById.TryGetValue(parent, out var over))
            {
                yield return over;
            }
            else if (ProductGroupNumbers.LongestLeadingGroup(group.Key, number => _groups.TryGetValue(number, out var candidate) && candidate.Level == ProductGroupLevel.Main) is { } mainKey)
            {
                yield return _groups[mainKey];
            }
        }

        private bool ExistsItemSupplier(ItemState item, SupplierState supplier) =>
            item.Existing is { } existingItem && supplier.Existing is { } existingSupplier && _context.Links.ItemSuppliers.Contains((existingItem.Id, existingSupplier.Id));

        private bool ExistsSupplierManufacturer(SupplierState supplier, ManufacturerState manufacturer) =>
            supplier.Existing is { } existingSupplier && manufacturer.Existing is { } existingManufacturer && _context.Links.SupplierManufacturers.Contains((existingSupplier.Id, existingManufacturer.Id));

        private bool ExistsApproval(ItemState item, SupplierState supplier, ManufacturerState? manufacturer)
        {
            if (item.Existing is not { } existingItem || supplier.Existing is not { } existingSupplier)
            {
                return false;
            }

            if (manufacturer is null)
            {
                return _context.Links.Approvals.Contains((existingItem.Id, existingSupplier.Id, null));
            }

            return manufacturer.Existing is { } existingManufacturer && _context.Links.Approvals.Contains((existingItem.Id, existingSupplier.Id, existingManufacturer.Id));
        }

        // ---- What a loaded row makes of the records it names ----

        private void Use(ItemState item)
        {
            if (item.Loaded)
            {
                return;
            }

            item.Loaded = true;
            if (item.Existing is not null)
            {
                _itemsExisting++;
                return;
            }

            string? groupKey = ProductGroupNumbers.LongestLeadingGroup(item.Key, _groups.ContainsKey);
            long? groupId = groupKey is null ? null : _groups[groupKey].Id;
            _newItems.Add(new PlannedVendorItem(item.Key, item.Description ?? item.Key, groupId, groupKey, item.FirstRow));
            _newItemStates.Add(item);
        }

        private void Use(SupplierState supplier)
        {
            if (supplier.Loaded)
            {
                return;
            }

            supplier.Loaded = true;
            if (supplier.Existing is not null)
            {
                _suppliersExisting++;
                return;
            }

            _newSuppliers.Add(new PlannedVendorSupplier(supplier.Key, supplier.Name, supplier.FirstRow));

            // A number the file also gives as a manufacturer is the one record, and it is a manufacturer: whatever happened to the row that says so, it is not made a plain supplier a person must
            // then give the category before the list can be loaded again.
            if (_manufacturerByKey.TryGetValue(supplier.Key, out var alsoManufacturer) && alsoManufacturer.Existing is null)
            {
                Use(alsoManufacturer);
            }
        }

        private void Use(ManufacturerState manufacturer)
        {
            if (manufacturer.Loaded)
            {
                return;
            }

            manufacturer.Loaded = true;
            if (manufacturer.Existing is not null)
            {
                _manufacturersExisting++;
                return;
            }

            manufacturer.CountryCode = manufacturer.CountryText is { } text ? CountryIndex.Find(text) : null;
            _newManufacturers.Add(new PlannedVendorManufacturer(manufacturer.Key, manufacturer.Name, manufacturer.CountryCode, manufacturer.FirstRow));
        }

        // ---- Remarks ----

        private void Remark(int row, string? number, string code, ReadSeverity severity, string message) => _remarks.Add(new VendorListRemark(row, number, code, severity, message));

        private void RemarkAboutVendorsLeftOut()
        {
            foreach (var vendor in _leftOutOrder)
            {
                Remark(
                    vendor.FirstRow,
                    vendor.Key,
                    "vendor_left_out",
                    ReadSeverity.Info,
                    $"Vendor {vendor.Key} is left out, as you asked: nothing is loaded from its {Plural(vendor.Rows, "row")}.");
            }
        }

        private void RemarkAboutItems()
        {
            foreach (var item in _itemOrder)
            {
                if (item.Inactive)
                {
                    Remark(
                        item.FirstRow,
                        item.Key,
                        "item_inactive",
                        ReadSeverity.Check,
                        $"Row {item.FirstRow}: item {item.Key} is switched off, so nothing is loaded from its {Plural(item.Rows, "row")}. Switch it on first if it should get these suppliers.");
                }

                if (item.LimitRows > 0)
                {
                    Remark(
                        item.LimitFirstRow,
                        item.Key,
                        "item_limit",
                        ReadSeverity.Warning,
                        $"Row {item.LimitFirstRow}: item {item.Key} is at its limit of {SupplyLimits.MaxSuppliersPerItem} suppliers (rows left out for that: {item.LimitRows}).");
                }

                if (item.ManufacturerLimitLinks > 0)
                {
                    Remark(
                        item.ManufacturerLimitFirstRow,
                        item.Key,
                        "item_manufacturer_limit",
                        ReadSeverity.Warning,
                        $"Row {item.ManufacturerLimitFirstRow}: item {item.Key} is at its limit of {SupplyLimits.MaxManufacturersPerItem} manufacturers ({Plural(item.ManufacturerLimitLinks, "manufacturer")} left out).");
                }
            }

            for (var index = 0; index < _newItems.Count; index++)
            {
                var item = _newItemStates[index];
                var planned = _newItems[index];
                var name = planned.Name;
                var placement = planned.GroupKey is { } groupKey
                    ? $" under {ProductGroupLevels.Name(_groups[groupKey].Level).ToLowerInvariant()} {groupKey}"
                    : " without a group";

                Remark(
                    item.FirstRow,
                    item.Key,
                    "item_added",
                    ReadSeverity.Check,
                    $"Row {item.FirstRow}: item {item.Key} ('{Shown(name)}') is not among the company's items, so it is added{placement}. Check it.");

                if (planned.GroupKey is null)
                {
                    Remark(
                        item.FirstRow,
                        item.Key,
                        "item_group_missing",
                        ReadSeverity.Check,
                        $"Row {item.FirstRow}: no main group or sub group of the company has a number that item {item.Key} starts with, so it is added without a group. Give it one in its window.");
                }

                if (item.Description is null)
                {
                    Remark(
                        item.FirstRow,
                        item.Key,
                        "item_description_missing",
                        ReadSeverity.Check,
                        $"Row {item.FirstRow}: the file gives no description for item {item.Key}, so its number is its name. Give it a name in its window.");
                }

                if (item.DescriptionVaries)
                {
                    Remark(
                        item.FirstRow,
                        item.Key,
                        "item_name_varies",
                        ReadSeverity.Check,
                        $"Row {item.FirstRow}: the file gives item {item.Key} more than one description. The first ('{Shown(name)}') is used.");
                }
            }
        }

        private void RemarkAboutSuppliers()
        {
            foreach (var supplier in _supplierOrder)
            {
                if (supplier.Unreachable)
                {
                    Remark(
                        supplier.FirstRow,
                        supplier.Key,
                        "supplier_not_reachable",
                        ReadSeverity.Warning,
                        $"Row {supplier.FirstRow}: the company already has a supplier {supplier.Key} that you may not see or change (it belongs to another branch), so nothing is loaded from its {Plural(supplier.Rows, "row")}.");
                }

                if (supplier.Inactive)
                {
                    Remark(
                        supplier.FirstRow,
                        supplier.Key,
                        "supplier_inactive",
                        ReadSeverity.Check,
                        $"Row {supplier.FirstRow}: supplier {supplier.Key} is switched off, so nothing is loaded from its {Plural(supplier.Rows, "row")}. Switch it on first if it should get these items.");
                }

                if (supplier.ItemLimitRows > 0 || supplier.ManufacturerLimitRows > 0)
                {
                    var limits = new List<string>();
                    if (supplier.ItemLimitRows > 0)
                    {
                        limits.Add($"{SupplyLimits.MaxItemsPerSupplier} items (rows left out for that: {supplier.ItemLimitRows})");
                    }

                    if (supplier.ManufacturerLimitRows > 0)
                    {
                        limits.Add($"{SupplyLimits.MaxManufacturersPerSupplier} manufacturers (rows left out for that: {supplier.ManufacturerLimitRows})");
                    }

                    Remark(
                        supplier.LimitFirstRow,
                        supplier.Key,
                        "supplier_limit",
                        ReadSeverity.Warning,
                        $"Row {supplier.LimitFirstRow}: supplier {supplier.Key} is at its limit of {string.Join(" and of ", limits)}.");
                }

                if (supplier.GroupLimitLinks > 0)
                {
                    Remark(
                        supplier.GroupLimitFirstRow,
                        supplier.Key,
                        "supplier_group_limit",
                        ReadSeverity.Warning,
                        $"Row {supplier.GroupLimitFirstRow}: supplier {supplier.Key} is at its limit of {SupplyLimits.MaxProductGroupsPerSupplier} main groups and sub groups ({Plural(supplier.GroupLimitLinks, "group")} left out).");
                }

                if (!supplier.Loaded)
                {
                    continue;
                }

                if (supplier.Existing is { } existing)
                {
                    if (!string.Equals(ProcurementText.Normalize(supplier.Name), existing.NormalizedName, StringComparison.Ordinal))
                    {
                        Remark(
                            supplier.FirstRow,
                            supplier.Key,
                            "supplier_name_differs",
                            ReadSeverity.Info,
                            $"Row {supplier.FirstRow}: vendor {supplier.Key} is among the company's suppliers under another name than the file's ('{Shown(supplier.Name)}'). The company's name is kept.");
                    }

                    continue;
                }

                if (supplier.NameVaries)
                {
                    Remark(
                        supplier.FirstRow,
                        supplier.Key,
                        "supplier_name_varies",
                        ReadSeverity.Check,
                        $"Row {supplier.FirstRow}: the file gives vendor {supplier.Key} more than one name. The first ('{Shown(supplier.Name)}') is used.");
                }

                if (_supplierKeyByName.TryGetValue(ProcurementText.Normalize(supplier.Name), out var sameName) && !string.Equals(sameName, supplier.Key, StringComparison.Ordinal))
                {
                    Remark(
                        supplier.FirstRow,
                        supplier.Key,
                        "supplier_name_exists",
                        ReadSeverity.Check,
                        $"Row {supplier.FirstRow}: the company already has a supplier named '{Shown(supplier.Name)}' under another ID ({sameName}), and vendor {supplier.Key} is added as a supplier of its own. Check that they are not one.");
                }
            }
        }

        private void RemarkAboutManufacturers()
        {
            foreach (var manufacturer in _manufacturerOrder)
            {
                if (manufacturer.Inactive)
                {
                    Remark(
                        manufacturer.FirstRow,
                        manufacturer.Key,
                        "manufacturer_inactive",
                        ReadSeverity.Check,
                        $"Row {manufacturer.FirstRow}: manufacturer {manufacturer.Key} is switched off, so nothing is loaded from its {Plural(manufacturer.Rows, "row")}. Switch it on first if suppliers should be approved for it.");
                }

                if (manufacturer.NotManufacturer)
                {
                    Remark(
                        manufacturer.FirstRow,
                        manufacturer.Key,
                        "manufacturer_is_supplier",
                        ReadSeverity.Warning,
                        $"Row {manufacturer.FirstRow}: the number {manufacturer.Key} that the file gives the manufacturer '{Shown(manufacturer.Name)}' is the ID of a supplier of the company that is not in the Manufacturer category, so nothing is loaded from its {Plural(manufacturer.Rows, "row")}. Give that supplier the category Manufacturer first.");
                }

                if (!manufacturer.Loaded)
                {
                    continue;
                }

                if (manufacturer.Existing is { } existing)
                {
                    var name = ProcurementText.Normalize(manufacturer.Name);
                    if (!string.Equals(name, existing.NormalizedName, StringComparison.Ordinal) && !(existing.NormalizedAliases ?? []).Contains(name, StringComparer.Ordinal))
                    {
                        Remark(
                            manufacturer.FirstRow,
                            manufacturer.Key,
                            "manufacturer_name_differs",
                            ReadSeverity.Info,
                            $"Row {manufacturer.FirstRow}: manufacturer {manufacturer.Key} is among the company's manufacturers under another name than the file's ('{Shown(manufacturer.Name)}'). The company's name is kept.");
                    }

                    continue;
                }

                if (manufacturer.NameVaries || CountryVaries(manufacturer))
                {
                    Remark(
                        manufacturer.FirstRow,
                        manufacturer.Key,
                        "manufacturer_varies",
                        ReadSeverity.Check,
                        $"Row {manufacturer.FirstRow}: the file gives manufacturer {manufacturer.Key} more than one name or country. The first ('{Shown(manufacturer.Name)}') is used.");
                }

                if (_supplierByKey.TryGetValue(manufacturer.Key, out var sameRecord) && sameRecord.Loaded
                    && !string.Equals(ProcurementText.Normalize(sameRecord.Name), ProcurementText.Normalize(manufacturer.Name), StringComparison.Ordinal))
                {
                    Remark(
                        manufacturer.FirstRow,
                        manufacturer.Key,
                        "record_name_differs",
                        ReadSeverity.Check,
                        $"Row {manufacturer.FirstRow}: the file gives number {manufacturer.Key} as the vendor '{Shown(sameRecord.Name)}' and as the manufacturer '{Shown(manufacturer.Name)}'. It is one supplier, a manufacturer, added under the vendor's name.");
                }

                if (manufacturer.CountryText is { } country && manufacturer.CountryCode is null)
                {
                    Remark(
                        manufacturer.FirstRow,
                        manufacturer.Key,
                        "country_unknown",
                        ReadSeverity.Check,
                        $"Row {manufacturer.FirstRow}: manufacturer {manufacturer.Key}: the country '{Shown(country)}' is none of the company's countries, so the manufacturer is added without a country.");
                }
            }
        }

        /// <summary>Whether a later row names another country than the first (not the same country written another way).</summary>
        private bool CountryVaries(ManufacturerState manufacturer)
        {
            if (manufacturer.OtherCountries.Count == 0 || manufacturer.CountryText is not { } first)
            {
                return false;
            }

            var firstCountry = CountryIndex.Find(first) ?? first.ToUpperInvariant();
            return manufacturer.OtherCountries.Any(other => !string.Equals(CountryIndex.Find(other) ?? other.ToUpperInvariant(), firstCountry, StringComparison.Ordinal));
        }

        private void RemarkAboutManufacturersWithoutNumber()
        {
            foreach (var nameOnly in _nameOnly.Values)
            {
                if (nameOnly.Problem == NameOnlyProblem.Missing)
                {
                    Remark(
                        nameOnly.FirstRow,
                        null,
                        "manufacturer_number_missing",
                        ReadSeverity.Warning,
                        $"Row {nameOnly.FirstRow}: the file names the manufacturer '{Shown(nameOnly.Name)}' without a number, and the company has no manufacturer of that name, so nothing is loaded from its {Plural(nameOnly.Rows, "row")}. Give its number in the file.");
                }
                else
                {
                    Remark(
                        nameOnly.FirstRow,
                        null,
                        "manufacturer_name_ambiguous",
                        ReadSeverity.Warning,
                        $"Row {nameOnly.FirstRow}: the file names the manufacturer '{Shown(nameOnly.Name)}' without a number, and more than one manufacturer of the company goes by that name, so nothing is loaded from its {Plural(nameOnly.Rows, "row")}. Give its number in the file.");
                }
            }
        }
    }
}
