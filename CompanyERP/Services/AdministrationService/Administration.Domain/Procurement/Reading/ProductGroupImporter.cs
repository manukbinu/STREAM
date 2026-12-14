using CompanyERP.Administration.Domain.Operations.Reading;

namespace CompanyERP.Administration.Domain.Procurement.Reading;

/// <summary>A product group the company holds already (not deleted), as the plan needs to know it. <paramref name="ParentNormalizedNumber"/> is the number of the group it sits under.</summary>
public sealed record ExistingProductGroup(
    long Id,
    ProductGroupLevel Level,
    string Number,
    string NormalizedNumber,
    string Description,
    string? ParentNormalizedNumber,
    bool IsActive);

/// <summary>What is done for a row of the list: a group is made, a group the company has is changed to say what the file says, or nothing is done because it already does.</summary>
public enum ProductGroupAction
{
    Add = 0,
    Change = 1,
    Unchanged = 2,
}

/// <summary>
/// One row that can be loaded, with the number of the group it will sit under (both normalized), and, for a group the company has already, which one and what changes.
/// </summary>
public sealed record PlannedProductGroup(
    ProductGroupSourceRow Row,
    ProductGroupAction Action,
    string NormalizedNumber,
    string? ParentNormalizedNumber,
    long? ExistingId,
    bool DescriptionChanges,
    bool Moves);

/// <summary>
/// What loading a list would do: the rows that go in, in the order they must be written (main groups, then sub groups, then product groups, so that a group is there before what
/// sits under it), every remark, and the counts the person is told.
/// </summary>
public sealed record ProductGroupImportPlan(
    IReadOnlyList<PlannedProductGroup> Groups,
    IReadOnlyList<ProductGroupImportRemark> Remarks,
    int RowsRead,
    int Main,
    int Sub,
    int Product,
    int Added,
    int Changed,
    int Unchanged,
    int Refused,
    int NotInFile)
{
    /// <summary>Whether the load would change a group the company has already, which takes the right to edit.</summary>
    public bool ChangesExistingGroups => Changed > 0;
}

/// <summary>
/// Decides, for each row of a customer's list, what loading it does to the company's product groups. A group is found by its number: one the company has not got is added; one it has
/// is changed to say what the file says (its description, and the group it sits under), or left as it is. Nothing is ever deleted, and whether a group is active is never touched.
/// A group sits under the group its row names; when that names nothing that is the right kind of group, it sits under the longest leading part of its own number that is one, and the
/// row is marked for a person to check. A row that cannot be loaded is left out with a remark and the others go in.
/// </summary>
public static class ProductGroupImporter
{
    public static ProductGroupImportPlan Plan(ProductGroupListReading reading, IReadOnlyList<ExistingProductGroup> existing)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(existing);

        var remarks = new List<ProductGroupImportRemark>(reading.Remarks);
        var refused = reading.Refused;
        var unchanged = 0;

        var held = existing.ToDictionary(group => group.NormalizedNumber, StringComparer.Ordinal);

        var rows = new List<ProductGroupSourceRow>();
        var first = new Dictionary<string, ProductGroupSourceRow>(StringComparer.Ordinal);
        foreach (var row in reading.Rows)
        {
            var key = Key(row.Number);
            if (!first.TryAdd(key, row))
            {
                var earlier = first[key];
                if (SameRow(earlier, row))
                {
                    remarks.Add(new ProductGroupImportRemark(row.Row, row.Number, "number_repeated", ReadSeverity.Info, $"Row {row.Row} ({row.Number}) says again what row {earlier.Row} says, and is left as it is."));
                    unchanged++;
                }
                else
                {
                    remarks.Add(new ProductGroupImportRemark(row.Row, row.Number, "number_twice", ReadSeverity.Warning, $"Row {row.Row} is left out: the number {row.Number} is also on row {earlier.Row}, and says something else."));
                    refused++;
                }

                continue;
            }

            if (held.TryGetValue(key, out var heldGroup) && heldGroup.Level != row.Level)
            {
                remarks.Add(new ProductGroupImportRemark(
                    row.Row,
                    row.Number,
                    "number_other_kind",
                    ReadSeverity.Warning,
                    $"Row {row.Row} is left out: the company already has {row.Number} as a {ProductGroupLevels.Name(heldGroup.Level).ToLowerInvariant()}, and the file says it is a {ProductGroupLevels.Name(row.Level).ToLowerInvariant()}."));
                refused++;
                continue;
            }

            rows.Add(row);
        }

        // What each number is, and what it sits under: the company's groups first, then the file's (a new group that cannot be placed is taken out again, so nothing is placed under it).
        var levelOf = existing.ToDictionary(group => group.NormalizedNumber, group => group.Level, StringComparer.Ordinal);
        var parentOf = existing.ToDictionary(group => group.NormalizedNumber, group => group.ParentNormalizedNumber, StringComparer.Ordinal);
        var inactive = existing.Where(group => !group.IsActive).Select(group => group.NormalizedNumber).ToHashSet(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            levelOf[Key(row.Number)] = row.Level;
        }

        var planned = new List<PlannedProductGroup>();
        int added = 0, changed = 0;

        foreach (var level in new[] { ProductGroupLevel.Main, ProductGroupLevel.Sub, ProductGroupLevel.Product })
        {
            var left = new List<string>();
            foreach (var row in rows.Where(candidate => candidate.Level == level))
            {
                var key = Key(row.Number);
                string? parentKey = null;
                if (ProductGroupLevels.ParentOf(level) is { } wanted)
                {
                    parentKey = ParentKey(row, wanted, levelOf, remarks);
                    if (parentKey is null)
                    {
                        remarks.Add(new ProductGroupImportRemark(
                            row.Row,
                            row.Number,
                            "parent_missing",
                            ReadSeverity.Warning,
                            $"Row {row.Row} ({row.Number}) is left out: the {ProductGroupLevels.Name(wanted).ToLowerInvariant()} it sits under is not in the file or in the company's groups, and its own number does not start with one."));
                        refused++;
                        left.Add(key);
                        continue;
                    }

                    parentOf[key] = parentKey;
                    if (level == ProductGroupLevel.Product && row.MainGroupNumber is { } mainText && parentOf.GetValueOrDefault(parentKey) is { } grandparent && Key(mainText) != grandparent)
                    {
                        remarks.Add(new ProductGroupImportRemark(
                            row.Row,
                            row.Number,
                            "main_group_differs",
                            ReadSeverity.Check,
                            $"Row {row.Row} ({row.Number}) names {mainText} as its main group, but the sub group it sits under ({parentKey}) sits under {grandparent}."));
                    }
                }

                if (held.TryGetValue(key, out var current))
                {
                    var descriptionChanges = !string.Equals(current.Description, row.Description, StringComparison.Ordinal);
                    var moves = !string.Equals(current.ParentNormalizedNumber, parentKey, StringComparison.Ordinal);
                    if (!descriptionChanges && !moves)
                    {
                        planned.Add(new PlannedProductGroup(row, ProductGroupAction.Unchanged, key, parentKey, current.Id, false, false));
                        unchanged++;
                        continue;
                    }

                    if (descriptionChanges)
                    {
                        remarks.Add(new ProductGroupImportRemark(row.Row, row.Number, "description_changes", ReadSeverity.Info, $"Row {row.Row} ({row.Number}): the description changes from '{current.Description}' to '{row.Description}'."));
                    }

                    if (moves)
                    {
                        remarks.Add(new ProductGroupImportRemark(
                            row.Row,
                            row.Number,
                            "moves",
                            ReadSeverity.Info,
                            $"Row {row.Row} ({row.Number}): it moves from under {current.ParentNormalizedNumber ?? "nothing"} to under {parentKey ?? "nothing"}."));
                    }

                    if (moves && parentKey is not null && inactive.Contains(parentKey))
                    {
                        remarks.Add(InactiveParent(row, parentKey));
                    }

                    planned.Add(new PlannedProductGroup(row, ProductGroupAction.Change, key, parentKey, current.Id, descriptionChanges, moves));
                    changed++;
                    continue;
                }

                if (parentKey is not null && inactive.Contains(parentKey))
                {
                    remarks.Add(InactiveParent(row, parentKey));
                }

                planned.Add(new PlannedProductGroup(row, ProductGroupAction.Add, key, parentKey, null, false, false));
                added++;
            }

            foreach (var key in left.Where(number => !held.ContainsKey(number)))
            {
                levelOf.Remove(key);
            }
        }

        var notInFile = existing.Count(group => !reading.Numbers.Contains(group.NormalizedNumber));
        var sorted = remarks
            .OrderByDescending(remark => remark.Severity)
            .ThenBy(remark => remark.Row)
            .ThenBy(remark => remark.Code, StringComparer.Ordinal)
            .ToList();

        return new ProductGroupImportPlan(planned, sorted, reading.RowsRead, reading.Main, reading.Sub, reading.Product, added, changed, unchanged, refused, notInFile);
    }

    private static string Key(string number) => ProcurementText.Normalize(number);

    private static bool SameRow(ProductGroupSourceRow a, ProductGroupSourceRow b) =>
        a.Level == b.Level
        && string.Equals(a.Description, b.Description, StringComparison.Ordinal)
        && string.Equals(a.MainGroupNumber, b.MainGroupNumber, StringComparison.Ordinal)
        && string.Equals(a.SubGroupNumber, b.SubGroupNumber, StringComparison.Ordinal);

    private static ProductGroupImportRemark InactiveParent(ProductGroupSourceRow row, string parentKey) =>
        new(row.Row, row.Number, "parent_inactive", ReadSeverity.Check, $"Row {row.Row} ({row.Number}) sits under {parentKey}, which is switched off.");

    /// <summary>
    /// The number of the group a row sits under: the one its row names if that is a group of the right kind, otherwise the longest leading part of its own number that is (and the row is
    /// marked for checking). Null when there is none.
    /// </summary>
    private static string? ParentKey(ProductGroupSourceRow row, ProductGroupLevel wanted, Dictionary<string, ProductGroupLevel> levelOf, List<ProductGroupImportRemark> remarks)
    {
        var declared = row.Level == ProductGroupLevel.Sub ? row.MainGroupNumber : row.SubGroupNumber;
        var declaredKey = declared is null ? null : Key(declared);
        if (declaredKey is not null && levelOf.TryGetValue(declaredKey, out var kind) && kind == wanted)
        {
            return declaredKey;
        }

        var own = Key(row.Number);
        for (var length = own.Length - 1; length >= 1; length--)
        {
            var prefix = own[..length];
            if (levelOf.TryGetValue(prefix, out var prefixKind) && prefixKind == wanted)
            {
                var column = row.Level == ProductGroupLevel.Sub ? "main group" : "sub group";
                remarks.Add(new ProductGroupImportRemark(
                    row.Row,
                    row.Number,
                    "parent_from_number",
                    ReadSeverity.Check,
                    declared is null
                        ? $"Row {row.Row} ({row.Number}) names no {column}, so it is placed under {prefix}, which its own number starts with."
                        : $"Row {row.Row} ({row.Number}) names {declared} as its {column}, which is not a {ProductGroupLevels.Name(wanted).ToLowerInvariant()} in the file or in the company's groups, so it is placed under {prefix}, which its own number starts with."));
                return prefix;
            }
        }

        return null;
    }
}
