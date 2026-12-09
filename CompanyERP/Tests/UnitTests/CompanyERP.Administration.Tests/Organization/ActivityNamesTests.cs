using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Contracts.Activity;

namespace CompanyERP.Administration.Tests.Organization;

public sealed class ActivityNamesTests
{
    [Fact]
    public void The_names_the_domain_raises_are_the_well_known_activity_types_the_log_filters_on()
    {
        // A domain project may not reference Contracts, so it repeats the string; this is what keeps the two from drifting apart.
        ActivityNames.ChangeStatus.ShouldBe(ActivityTypes.ChangeStatus);
    }
}
