namespace CompanyERP.Administration.Application.Preferences;

/// <summary>The choices of the signed-in user, as the application reads and writes them: only what they set explicitly, key to value.</summary>
public sealed record MyPreferences(IReadOnlyDictionary<string, string> Settings);
