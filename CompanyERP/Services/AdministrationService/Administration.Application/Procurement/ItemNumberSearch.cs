using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Procurement;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>Finding items by the numbers their manufacturers know them by, in one place for the list of items and the item picker.</summary>
internal static class ItemNumberSearch
{
    /// <summary>The items one of whose manufacturers has a number (part, model, serial, drawing, position, tag or assembly) that contains what was typed.</summary>
    /// <param name="links">The links of items and manufacturers.</param>
    /// <param name="pattern">A <see cref="ListSupport.ContainsPattern"/> of what was typed.</param>
    public static IQueryable<long> ItemsWithNumber(IQueryable<ItemManufacturer> links, string pattern) =>
        links
            .Where(link =>
                (link.PartNumber != null && EF.Functions.Like(SqlText.Lower(link.PartNumber), pattern, ListSupport.LikeEscape))
                || (link.ModelNumber != null && EF.Functions.Like(SqlText.Lower(link.ModelNumber), pattern, ListSupport.LikeEscape))
                || (link.SerialNumber != null && EF.Functions.Like(SqlText.Lower(link.SerialNumber), pattern, ListSupport.LikeEscape))
                || (link.DrawingNumber != null && EF.Functions.Like(SqlText.Lower(link.DrawingNumber), pattern, ListSupport.LikeEscape))
                || (link.PositionNumber != null && EF.Functions.Like(SqlText.Lower(link.PositionNumber), pattern, ListSupport.LikeEscape))
                || (link.TagNumber != null && EF.Functions.Like(SqlText.Lower(link.TagNumber), pattern, ListSupport.LikeEscape))
                || (link.AssemblyNumber != null && EF.Functions.Like(SqlText.Lower(link.AssemblyNumber), pattern, ListSupport.LikeEscape)))
            .Select(link => link.ItemId);
}
