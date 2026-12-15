namespace CompanyERP.Administration.Domain.Procurement.Reading;

/// <summary>
/// Where a number belongs in the customer's list of product groups, written once. A group's number starts with the number of the group it sits under (the sub group 1010 sits under the
/// main group 10), so a number that names no group can still be placed by the longest leading part of it that is one. The list of product groups is placed by it, and so is an item a list of
/// approved vendors adds.
/// </summary>
public static class ProductGroupNumbers
{
    /// <summary>
    /// The longest leading part of <paramref name="number"/> that is a group: it is shorter than the number itself, and <paramref name="isGroup"/> says yes to it (the caller knows which numbers
    /// are groups, and of which kind). Null when no leading part is one. The number is looked at as it is given, so it is the caller's to put in the form its groups are kept in.
    /// </summary>
    public static string? LongestLeadingGroup(string number, Func<string, bool> isGroup)
    {
        ArgumentNullException.ThrowIfNull(number);
        ArgumentNullException.ThrowIfNull(isGroup);

        for (var length = number.Length - 1; length >= 1; length--)
        {
            var prefix = number[..length];
            if (isGroup(prefix))
            {
                return prefix;
            }
        }

        return null;
    }
}
