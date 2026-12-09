namespace CompanyERP.Administration.Tests.Support;

internal static class FailureAssertions
{
    /// <summary>The field is reported, with exactly these messages. (Shouldly compares the arrays of a dictionary by reference, not by what is in them.)</summary>
    public static void ShouldFailWith(this IReadOnlyDictionary<string, string[]> failures, string field, params string[] messages)
    {
        failures.ShouldContainKey(field);
        failures[field].ShouldBe(messages);
    }
}
