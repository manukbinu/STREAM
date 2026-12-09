using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Preferences;

internal static class PreferenceErrors
{
    public static readonly Error NotSignedIn = Error.Unauthorized("auth.not_signed_in", "You are not signed in.");
}
