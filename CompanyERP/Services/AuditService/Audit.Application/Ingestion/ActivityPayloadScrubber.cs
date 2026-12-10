using System.Text.Json;
using System.Text.Json.Nodes;

namespace CompanyERP.Audit.Application.Ingestion;

/// <summary>
/// The Audit service's own defence against secrets in the log, independent of what the sender did: any value whose key looks
/// like a password, token, key, cookie or connection string is replaced, at any depth, and very long text is cut. Over-redacting
/// (a property that merely contains the word "token") is the safe side to err on, with one exception: a flag (<c>true</c>,
/// <c>false</c>) or nothing at all (<c>null</c>) cannot hold a secret, so <c>mustChangePassword: true</c> is shown as it is. Without that, every
/// entry that made a person would say "[redacted]" where the log should say whether they must choose a password.
/// </summary>
public static class ActivityPayloadScrubber
{
    public const string Redacted = "[redacted]";
    public const string TruncationMarker = "…[truncated]";
    public const int MaxStringLength = 2000;

    private static readonly string[] SensitiveFragments =
    [
        "password", "passwd", "secret", "token", "apikey", "authorization", "cookie",
        "connectionstring", "credential", "privatekey", "signingkey",
    ];

    /// <summary>Returns the scrubbed JSON text, or null when there is nothing to store.</summary>
    public static string? Scrub(JsonElement? payload)
    {
        if (payload is not { } element || element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        var node = JsonNode.Parse(element.GetRawText());
        return ScrubNode(node)?.ToJsonString();
    }

    private static JsonNode? ScrubNode(JsonNode? node)
    {
        switch (node)
        {
            // Containers are scrubbed in place and returned as they are; a child is only replaced when scrubbing produced a new
            // node (a redacted or truncated value). Assigning a node back into its own parent would throw.
            case JsonObject obj:
                foreach (var key in obj.Select(property => property.Key).ToList())
                {
                    if (IsSensitive(key))
                    {
                        if (!CannotHoldASecret(obj[key]))
                        {
                            obj[key] = Redacted;
                        }

                        continue;
                    }

                    var child = obj[key];
                    var scrubbed = ScrubNode(child);
                    if (!ReferenceEquals(scrubbed, child))
                    {
                        obj[key] = scrubbed;
                    }
                }

                return obj;

            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    var child = array[index];
                    var scrubbed = ScrubNode(child);
                    if (!ReferenceEquals(scrubbed, child))
                    {
                        array[index] = scrubbed;
                    }
                }

                return array;

            case JsonValue value when value.TryGetValue<string>(out var text) && text.Length > MaxStringLength:
                return text[..MaxStringLength] + TruncationMarker;

            default:
                return node;
        }
    }

    /// <summary>A flag or an empty value: whatever the key says, there is nothing in it to protect.</summary>
    private static bool CannotHoldASecret(JsonNode? value) =>
        value is null || value is JsonValue json && json.GetValueKind() is JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null;

    private static bool IsSensitive(string key)
    {
        var normalised = key.Replace("_", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
        return SensitiveFragments.Any(fragment => normalised.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }
}
