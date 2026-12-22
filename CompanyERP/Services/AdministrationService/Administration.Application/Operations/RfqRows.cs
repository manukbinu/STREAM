using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// What an RFQ's form refers to and what belongs to it. A choice that is new on the RFQ must be one the person is offered; one the RFQ already has may stay, even if it has since
/// been switched off. A line that asks for a new item has it made here, in the transaction the caller is in, and the customer's material number on a line is remembered on the
/// item the line names, so the next RFQ of that customer finds the item by itself.
/// </summary>
internal sealed class RfqRows(IAdministrationDb db, BranchReach reach, ICurrentUser currentUser, ICallerSecurity caller, ItemFactory itemFactory, ItemRows itemRows)
{
    /// <summary>The name of the lines among the parts of a change.</summary>
    public const string LinesPart = "lines";

    /// <summary>The name of the files among the parts of a change.</summary>
    public const string FilesPart = "files";

    /// <summary>
    /// The form with what can be worked out for the lines that ask for a new item, so that the lines of an imported RFQ can all ask for their items at once without the person filling in each one:
    /// the manufacturer the line names (see <see cref="WithNamedManufacturersAsync"/>), and an ID for every line that left it out, the next one the company's items follow
    /// (<see cref="RecordCodes"/>), one after another. It is done before the form is judged, so everything after sees what it will be saved with.
    /// </summary>
    public async Task<RfqInput> WithProposedItemDetailsAsync(RfqInput input, CancellationToken cancellationToken)
    {
        input = await WithNamedManufacturersAsync(input, cancellationToken);
        if (input.Lines is not { } lines || lines.All(line => line.NewItem is null || !string.IsNullOrWhiteSpace(line.NewItem.Code)))
        {
            return input;
        }

        // An ID typed on one of the lines counts towards the highest number of its own kind, but it comes first, so it does not become the pattern the others follow:
        // the pattern is that of the item the company added last.
        var used = lines.Where(line => line.NewItem is { } asked && !string.IsNullOrWhiteSpace(asked.Code)).Select(line => line.NewItem!.Code!.Trim()).ToList();
        used.AddRange(await db.ItemsIncludingDeleted().AsNoTracking()
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.Id)
            .Select(item => item.Code)
            .ToListAsync(cancellationToken));

        var filled = new List<RfqLineInput>(lines.Count);
        foreach (var line in lines)
        {
            if (line.NewItem is { } item && string.IsNullOrWhiteSpace(item.Code))
            {
                var code = RecordCodes.NextOwn(used) ?? FirstFreeCode(used);
                used.Add(code);
                filled.Add(line with { NewItem = item with { Code = code } });
            }
            else
            {
                filled.Add(line);
            }
        }

        return input with { Lines = filled };
    }

    /// <summary>
    /// A line that asks for a new item, names a manufacturer in its own words and has no manufacturer chosen for the new item is given the one the company has under that name: its own name or another
    /// name of it, compared exactly, among the manufacturers that are switched on (the reading of a customer's file finds an item by its manufacturer in the same way). Without it an item made from a
    /// customer's RFQ would have nobody to be asked of, because suppliers are found through the item's manufacturer. The manufacturer number a customer's form gives (a SAP form: "0020019327 -COMEM") is looked for first, as a manufacturer ID. A name or number that finds no manufacturer, or two, is not guessed: the item is made without one.
    /// </summary>
    private async Task<RfqInput> WithNamedManufacturersAsync(RfqInput input, CancellationToken cancellationToken)
    {
        if (input.Lines is not { } lines)
        {
            return input;
        }

        var asking = lines.Where(line => line.NewItem is { ManufacturerId: null } && ManufacturerLookup.Names(line.ManufacturerName, line.Details)).ToList();
        if (asking.Count == 0)
        {
            return input;
        }

        var makers = await ManufacturerLookup.CreateAsync(db, asking.Select(line => (line.ManufacturerName, line.Details)), activeOnly: true, cancellationToken);

        var filled = new List<RfqLineInput>(lines.Count);
        foreach (var line in lines)
        {
            filled.Add(
                line.NewItem is { ManufacturerId: null } item
                && ManufacturerLookup.Names(line.ManufacturerName, line.Details)
                && makers.Single(line.ManufacturerName, line.Details) is { } found
                    ? line with { NewItem = item with { ManufacturerId = found } }
                    : line);
        }

        return input with { Lines = filled };
    }

    /// <summary>An ID for a company whose items follow no pattern yet.</summary>
    private static string FirstFreeCode(List<string> used)
    {
        var number = 1;
        while (used.Contains($"ITM-{number:D5}", StringComparer.OrdinalIgnoreCase))
        {
            number++;
        }

        return $"ITM-{number:D5}";
    }

    /// <summary>Why the form cannot be saved, or null.</summary>
    public async Task<Error?> RefusalAsync(RfqInput input, Rfq? current, CancellationToken cancellationToken)
    {
        var customerId = input.CustomerId!.Value;
        if (customerId != current?.CustomerId)
        {
            var offered = await reach.VisibleAsync<Customer>(false, cancellationToken);
            if (!await offered.AnyAsync(candidate => candidate.Id == customerId && candidate.IsActive, cancellationToken))
            {
                return RfqErrorsOf.OnField("rfq.customer_unavailable", "customerId", "This customer cannot be chosen.");
            }
        }

        if (input.RfqTypeId is { } typeId && typeId != current?.RfqTypeId
            && !await db.RfqTypes.AnyAsync(candidate => candidate.Id == typeId && candidate.IsActive, cancellationToken))
        {
            return RfqErrorsOf.OnField("rfq.type_unavailable", "rfqTypeId", "This RFQ type cannot be chosen.");
        }

        if (input.Lines is { } lines && await LineRefusalAsync(lines, customerId, current, cancellationToken) is { } line)
        {
            return line;
        }

        if (input.FileIds is { } files && !await MayUseFilesAsync([.. files.Distinct()], current, cancellationToken))
        {
            return RfqErrorsOf.OnField("rfq.file_unavailable", "fileIds", "One of the files is no longer there. Attach it again.");
        }

        return null;
    }

    private async Task<Error?> LineRefusalAsync(IReadOnlyList<RfqLineInput> lines, long customerId, Rfq? current, CancellationToken cancellationToken)
    {
        var currentId = current?.Id ?? 0;
        var held = await db.RfqLines.AsNoTracking()
            .Where(line => line.RfqId == currentId)
            .Select(line => new { line.Id, line.ItemId, line.UnitId })
            .ToListAsync(cancellationToken);
        var heldIds = held.Select(row => row.Id).ToList();

        // An item or a unit that a line already has may stay, even if it has been switched off; one that is new on the line must be offered.
        var newItems = lines
            .Where(line => line.ItemId is not null && !held.Any(row => row.Id == line.Id && row.ItemId == line.ItemId))
            .Select(line => line.ItemId!.Value)
            .Distinct()
            .ToList();
        if (newItems.Count > 0 && await db.Items.CountAsync(item => newItems.Contains(item.Id) && item.IsActive, cancellationToken) != newItems.Count)
        {
            return RfqErrorsOf.OnField("rfq.item_unavailable", "lines", "One of the items cannot be chosen.");
        }

        var newUnits = lines
            .Where(line => line.UnitId is not null && !held.Any(row => row.Id == line.Id && row.UnitId == line.UnitId))
            .Select(line => line.UnitId!.Value)
            .Distinct()
            .ToList();
        if (newUnits.Count > 0 && await db.UnitsOfMeasure.CountAsync(unit => newUnits.Contains(unit.Id) && unit.IsActive, cancellationToken) != newUnits.Count)
        {
            return RfqErrorsOf.OnField("rfq.unit_unavailable", "lines", "One of the units of measure cannot be chosen.");
        }

        var asked = lines.Where(line => line.NewItem is not null).ToList();
        if (asked.Count > 0 && await NewItemRefusalAsync(asked, customerId, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        return await CertificateRefusalAsync(lines, heldIds, cancellationToken);
    }

    /// <summary>
    /// A certificate that a line already asks for may stay, whatever became of it. One that is new on a line must be switched on, and be one for the product the line names: the item's, or the
    /// group the item that is made for the line will be listed under. A line with neither takes any of them (docs/adr/0065).
    /// </summary>
    private async Task<Error?> CertificateRefusalAsync(IReadOnlyList<RfqLineInput> lines, List<long> heldLineIds, CancellationToken cancellationToken)
    {
        if (lines.All(line => line.CertificateIds is not { Count: > 0 }))
        {
            return null;
        }

        var held = (await db.RfqLineCertificates.AsNoTracking()
                .Where(link => heldLineIds.Contains(link.RfqLineId))
                .Select(link => new { link.RfqLineId, link.CertificateId })
                .ToListAsync(cancellationToken))
            .ToLookup(link => link.RfqLineId, link => link.CertificateId);
        var added = lines
            .Select((line, position) => (
                Line: line,
                Number: position + 1,
                Ids: (line.CertificateIds ?? []).Distinct().Where(id => !(line.Id is { } lineId && heldLineIds.Contains(lineId) && held[lineId].Contains(id))).ToList()))
            .Where(asked => asked.Ids.Count > 0)
            .ToList();
        if (added.Count == 0)
        {
            return null;
        }

        var wanted = added.SelectMany(asked => asked.Ids).Distinct().ToList();
        var offered = await db.ProductCertificates.AsNoTracking()
            .Where(certificate => wanted.Contains(certificate.Id) && certificate.IsActive)
            .ToDictionaryAsync(certificate => certificate.Id, certificate => certificate.Code, cancellationToken);
        if (offered.Count != wanted.Count)
        {
            return RfqErrorsOf.OnField("rfq.certificate_unavailable", "lines", "One of the certificates cannot be chosen.");
        }

        // The product each line is about, as the group it is listed under: the named item's, or the one the item being made will have. A line that has neither takes any certificate.
        var itemIds = added.Where(asked => asked.Line.NewItem is null).Select(asked => asked.Line.ItemId).OfType<long>().Distinct().ToList();
        var itemGroups = itemIds.Count == 0
            ? new Dictionary<long, long?>()
            : await db.ItemsIncludingDeleted().AsNoTracking()
                .Where(item => itemIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.ProductGroupId, cancellationToken);
        var places = await db.ProductPlacesAsync(added.Select(asked => asked.Line.NewItem is { } made ? made.ProductGroupId : asked.Line.ItemId is { } item ? itemGroups.GetValueOrDefault(item) : null), cancellationToken);
        var groups = await db.CertificateGroupIdsAsync(wanted, cancellationToken);
        foreach (var (line, number, ids) in added)
        {
            long? groupId;
            if (line.NewItem is { } made)
            {
                if (made.ProductGroupId is null)
                {
                    continue;
                }

                groupId = made.ProductGroupId;
            }
            else if (line.ItemId is { } itemId)
            {
                groupId = itemGroups.GetValueOrDefault(itemId);
            }
            else
            {
                continue;
            }

            var (main, sub) = groupId is { } named ? places.GetValueOrDefault(named) : default;
            foreach (var id in ids)
            {
                if (!CertificateCoverage.Covers([.. groups[id]], main, sub))
                {
                    return RfqErrorsOf.OnField("rfq.certificate_not_for_item", "lines", $"Certificate {offered[id]} is not for the product of line {number}.");
                }
            }
        }

        return null;
    }

    private async Task<Error?> NewItemRefusalAsync(List<RfqLineInput> asked, long customerId, CancellationToken cancellationToken)
    {
        if (!caller.Allows(PermissionCodes.Procurement.Basic.Items.Item.Create))
        {
            return Error.Forbidden("auth.permission_denied", "You may not make items, so a line cannot ask for a new one.");
        }

        var codes = asked.Select(line => OrgText.NormalizeCode(line.NewItem!.Code ?? string.Empty)).ToList();
        if (codes.Distinct().Count() != codes.Count)
        {
            return RfqErrorsOf.OnField("rfq.new_item_repeated", "lines", "Two lines ask for a new item with the same ID.");
        }

        var numbers = asked.Select(line => ItemCustomerCode.Normalized(line.CustomerMaterialNumber)).Where(number => number.Length > 0).ToList();
        if (numbers.Distinct().Count() != numbers.Count)
        {
            return RfqErrorsOf.OnField("rfq.customer_number_repeated", "lines", "Two lines ask for a new item with the same customer material number. One item can stand for both lines: make it once and choose it for the other.");
        }

        foreach (var line in asked)
        {
            var code = OrgText.NormalizeCode(line.NewItem!.Code ?? string.Empty);
            if (await db.Items.AnyAsync(item => item.NormalizedCode == code, cancellationToken))
            {
                return RfqErrorsOf.OnField("rfq.new_item_code_taken", "lines", $"The item ID '{line.NewItem.Code!.Trim()}' is already used by another item.");
            }

            var number = ProcurementText.Tidy(line.CustomerMaterialNumber);
            if (number is not null && await HolderOfAsync(customerId, ItemCustomerCode.Normalized(number), cancellationToken) is { } holder)
            {
                return RfqErrorsOf.OnField(
                    "rfq.customer_number_taken",
                    "lines",
                    $"Item {holder} already has the customer part number '{number}'. Choose it for the line instead of making a new item.");
            }

            if (await itemRows.RefusalAsync(NewItemInput(line, customerId), null, cancellationToken) is { } refusal)
            {
                return RfqErrorsOf.OnField(refusal.Code, "lines", refusal.Message);
            }
        }

        return null;
    }

    /// <summary>The item ID of the live item that has this customer part number, if any.</summary>
    private async Task<string?> HolderOfAsync(long customerId, string key, CancellationToken cancellationToken) =>
        await db.ItemCustomerCodes.AsNoTracking()
            .Where(code => code.CustomerId == customerId && code.NormalizedMaterialNumber == key)
            .Join(db.Items, code => code.ItemId, item => item.Id, (code, item) => item.Code)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>A file may be named if it is already this RFQ's, or was uploaded by this person and is nobody's yet.</summary>
    private async Task<bool> MayUseFilesAsync(List<long> fileIds, Rfq? current, CancellationToken cancellationToken)
    {
        if (fileIds.Count == 0)
        {
            return true;
        }

        var currentId = current?.Id;
        var user = currentUser.UserId;
        var usable = await db.RfqFiles.CountAsync(
            file => fileIds.Contains(file.Id) && ((currentId != null && file.RfqId == currentId) || (file.RfqId == null && file.CreatedBy == user)),
            cancellationToken);
        return usable == fileIds.Count;
    }

    /// <summary>The item a line asks for: what it names, with the specification, unit and part number of the line, and the customer's number on the line as the customer's number for it.</summary>
    private static ItemInput NewItemInput(RfqLineInput line, long customerId) => new()
    {
        Code = line.NewItem!.Code,
        Name = line.NewItem.Name,
        Specification = line.Specification,
        ProductGroupId = line.NewItem.ProductGroupId,
        UnitId = line.UnitId,
        // The manufacturer the line names, with the number it gives the item (the line's part number). A part number with no manufacturer to go with has nowhere to be kept on the item.
        Manufacturers = line.NewItem.ManufacturerId is { } manufacturer ? [new ItemManufacturerInput { ManufacturerId = manufacturer, PartNumber = line.PartNumber }] : null,
        IsActive = true,
        CustomerCodes = ProcurementText.Tidy(line.CustomerMaterialNumber) is { } number
            ? [new ItemCustomerCodeInput { CustomerId = customerId, MaterialNumber = number }]
            : null,
    };

    /// <summary>Makes the RFQ's rows what the form says. Does not save what it does not have to (the items it makes are saved as they are made).</summary>
    public async Task<Result<RelatedChange>> ApplyAsync(Rfq rfq, RfqInput input, CancellationToken cancellationToken)
    {
        var change = new RelatedChange([], [], []);

        if (input.Lines is { } lines)
        {
            var applied = await ApplyLinesAsync(rfq, lines, change, cancellationToken);
            if (applied.IsFailure)
            {
                return applied.Error;
            }
        }

        if (input.FileIds is { } files)
        {
            await ApplyFilesAsync(rfq, [.. files.Distinct()], change, cancellationToken);
        }

        return change;
    }

    private async Task<Result> ApplyLinesAsync(Rfq rfq, IReadOnlyList<RfqLineInput> wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = rfq.Id;
        var held = await db.RfqLines.Where(line => line.RfqId == id).OrderBy(line => line.SortOrder).ThenBy(line => line.Id).ToListAsync(cancellationToken);
        var heldIds = held.Select(line => line.Id).ToList();
        var links = heldIds.Count == 0 ? [] : await db.RfqLineCertificates.Where(link => heldIds.Contains(link.RfqLineId)).ToListAsync(cancellationToken);
        var codes = await CertificateCodesAsync(links.Select(link => link.CertificateId).Concat(wanted.SelectMany(row => row.CertificateIds ?? [])), cancellationToken);
        var before = held.Select(line => Describe(line, links.Where(link => link.RfqLineId == line.Id).Select(link => link.CertificateId), codes)).ToList();

        // The items the lines ask for are made first, so that every line knows the item it names.
        var made = new Dictionary<int, long>();
        for (var position = 0; position < wanted.Count; position++)
        {
            if (wanted[position].NewItem is null)
            {
                continue;
            }

            var created = await itemFactory.CreateAsync(NewItemInput(wanted[position], rfq.CustomerId), cancellationToken);
            if (created.IsFailure)
            {
                return Result.Failure(RfqErrorsOf.OnField(created.Error.Code, "lines", created.Error.Message));
            }

            made[position] = created.Value.Id;
        }

        var kept = new HashSet<long>();
        var after = new List<string>();
        var changed = false;

        for (var position = 0; position < wanted.Count; position++)
        {
            var row = wanted[position];
            var profile = row.ToProfile(made.TryGetValue(position, out var itemId) ? itemId : row.ItemId);
            var line = held.FirstOrDefault(candidate => candidate.Id == row.Id && !kept.Contains(candidate.Id));

            if (line is null)
            {
                line = RfqLine.Create(rfq, profile, position);
                db.RfqLines.Add(line);
                changed = true;
            }
            else
            {
                kept.Add(line.Id);
                if (!line.Says(profile) || line.SortOrder != position)
                {
                    line.Update(profile, position);
                    changed = true;
                }
            }

            // A list of certificates that is left out leaves the line's as they are; an empty one asks for none.
            var asks = links.Where(link => link.RfqLineId == line.Id).Select(link => link.CertificateId).ToList();
            if (row.CertificateIds is { } chosen)
            {
                var target = chosen.Distinct().ToList();
                var dropped = links.Where(link => link.RfqLineId == line.Id && !target.Contains(link.CertificateId)).ToList();
                var taken = target.Where(certificate => !asks.Contains(certificate)).ToList();
                if (dropped.Count > 0 || taken.Count > 0)
                {
                    db.RfqLineCertificates.RemoveRange(dropped);
                    foreach (var certificate in taken)
                    {
                        db.RfqLineCertificates.Add(RfqLineCertificate.Create(line, certificate));
                    }

                    changed = true;
                }

                asks = target;
            }

            after.Add(Describe(line, asks, codes));
        }

        foreach (var removed in held.Where(line => !kept.Contains(line.Id)))
        {
            db.RfqLineCertificates.RemoveRange(links.Where(link => link.RfqLineId == removed.Id));
            db.RfqLines.Remove(removed);
            changed = true;
        }

        if (changed)
        {
            change.Add(LinesPart, before, after);
        }

        await RememberCustomerNumbersAsync(rfq, wanted, made.Keys, cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// Remembers on each item a line names the number the customer calls it by, if the person may change items and no other item has taken the number. The items that were made
    /// for these lines already have theirs.
    /// </summary>
    private async Task RememberCustomerNumbersAsync(Rfq rfq, IReadOnlyList<RfqLineInput> wanted, IEnumerable<int> madePositions, CancellationToken cancellationToken)
    {
        if (!caller.Allows(PermissionCodes.Procurement.Basic.Items.Item.Edit))
        {
            return;
        }

        var made = madePositions.ToHashSet();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pairs = new List<(long ItemId, string Number)>();
        for (var position = 0; position < wanted.Count; position++)
        {
            var row = wanted[position];
            if (row.ItemId is { } itemId && !made.Contains(position) && ProcurementText.Tidy(row.CustomerMaterialNumber) is { } number && seen.Add(ItemCustomerCode.Normalized(number)))
            {
                pairs.Add((itemId, number));
            }
        }

        if (pairs.Count == 0)
        {
            return;
        }

        var ids = pairs.Select(pair => pair.ItemId).Distinct().ToList();
        var items = await db.Items.Where(item => ids.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        foreach (var (itemId, number) in pairs)
        {
            if (items.TryGetValue(itemId, out var item))
            {
                await itemRows.RememberCustomerCodeAsync(item, rfq.CustomerId, number, $"RFQ {rfq.Number}", cancellationToken);
            }
        }
    }

    private async Task ApplyFilesAsync(Rfq rfq, List<long> wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = rfq.Id;
        var held = await db.RfqFiles.Where(file => file.RfqId == id).ToListAsync(cancellationToken);
        var added = wanted.Where(fileId => held.All(file => file.Id != fileId)).ToList();
        var removed = held.Where(file => !wanted.Contains(file.Id)).ToList();
        if (added.Count == 0 && removed.Count == 0)
        {
            return;
        }

        var uploaded = await db.RfqFiles.Where(file => added.Contains(file.Id)).ToListAsync(cancellationToken);
        foreach (var file in uploaded)
        {
            file.AttachTo(rfq);
        }

        db.RfqFiles.RemoveRange(removed);
        change.Add(
            FilesPart,
            held.Select(file => file.FileName).ToList(),
            held.Where(file => !removed.Contains(file)).Concat(uploaded).Select(file => file.FileName).ToList());
    }

    /// <summary>The codes of these certificates, deleted ones included: the log names a certificate a line had.</summary>
    private async Task<IReadOnlyDictionary<long, string>> CertificateCodesAsync(IEnumerable<long> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        return wanted.Count == 0
            ? new Dictionary<long, string>()
            : await db.ProductCertificatesIncludingDeleted().AsNoTracking()
                .Where(certificate => wanted.Contains(certificate.Id))
                .ToDictionaryAsync(certificate => certificate.Id, certificate => certificate.Code, cancellationToken);
    }

    private static string Describe(RfqLine line, IEnumerable<long> certificates, IReadOnlyDictionary<long, string> codes)
    {
        var words = $"{line.Description} x {line.Quantity:0.###}";
        var asked = certificates.Select(id => codes.GetValueOrDefault(id, "?")).Order(StringComparer.OrdinalIgnoreCase).ToList();
        return asked.Count == 0 ? words : $"{words} (certificates: {string.Join(", ", asked)})";
    }
}
