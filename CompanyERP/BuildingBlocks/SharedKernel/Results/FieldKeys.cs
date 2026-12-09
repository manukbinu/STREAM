namespace CompanyERP.SharedKernel.Results;

/// <summary>
/// Normalises validation field paths so API errors line up with Angular form control names:
/// <c>Address.PostalCode</c> becomes <c>address.postalCode</c> and <c>Items[0].Name</c> becomes <c>items[0].name</c>.
/// An empty key means "the whole request" (a form-level error).
/// </summary>
public static class FieldKeys
{
    public static string Normalize(string? path)
    {
        if (string.IsNullOrEmpty(path) || path == "$")
        {
            return string.Empty;
        }

        var trimmed = path.StartsWith("$.", StringComparison.Ordinal) ? path[2..] : path;
        var segments = trimmed.Split('.');

        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment.Length > 0 && char.IsUpper(segment[0]))
            {
                segments[i] = char.ToLowerInvariant(segment[0]) + segment[1..];
            }
        }

        return string.Join('.', segments);
    }
}
