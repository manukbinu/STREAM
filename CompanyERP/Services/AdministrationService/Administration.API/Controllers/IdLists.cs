using System.Globalization;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>Reads a list of ids a client put in an address (<c>?ids=4,17,230</c>).</summary>
internal static class IdLists
{
    /// <summary>The most ids one address may name: a request line is limited, and what a form already holds is far fewer.</summary>
    public const int MaxIds = 100;

    /// <summary>The whole numbers in a comma separated list, each once, in order; anything else in it is left out. Nothing (null) when there is no list.</summary>
    public static IReadOnlyList<long>? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var ids = new List<long>();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 && !ids.Contains(id))
            {
                ids.Add(id);
                if (ids.Count == MaxIds)
                {
                    break;
                }
            }
        }

        return ids;
    }
}
