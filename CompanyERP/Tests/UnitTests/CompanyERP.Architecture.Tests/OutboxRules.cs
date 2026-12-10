using System.Reflection;
using CompanyERP.Common.Web.Controllers;

namespace CompanyERP.Architecture.Tests;

/// <summary>
/// The delivery of activity events has an operator's side that every service with an outbox must have: a way to put the events that were parked (refused for good by their
/// receiver) back in the queue, once what was wrong has been put right. A service that has an outbox and no way to do it has events nobody can ever send again.
/// </summary>
public sealed class OutboxRules
{
    /// <summary>The services that have an outbox (they raise activity events): every one but the Audit service, which only receives them.</summary>
    private static readonly string[] ServicesWithAnOutbox = ["CompanyERP.Identity.API", "CompanyERP.Administration.API"];

    private static Type[] RequeueControllersOf(string assembly) =>
        [.. Assembly.Load(assembly).GetTypes().Where(type => type is { IsClass: true, IsAbstract: false } && typeof(OutboxRequeueControllerBase).IsAssignableFrom(type))];

    [Theory]
    [InlineData("CompanyERP.Identity.API")]
    [InlineData("CompanyERP.Administration.API")]
    public void Every_service_with_an_outbox_has_the_internal_endpoint_that_puts_parked_events_back(string assembly)
    {
        var controllers = RequeueControllersOf(assembly);

        controllers.ShouldHaveSingleItem();
        controllers[0].GetCustomAttributes<Microsoft.AspNetCore.Mvc.RouteAttribute>(inherit: true).Select(route => route.Template)
            .ShouldBe(["internal/v{version:apiVersion}/outbox/requeue"], "the route scripts/ops/requeue-outbox.sh calls");
    }

    [Fact]
    public void The_audit_service_has_no_outbox_and_so_no_such_endpoint()
    {
        RequeueControllersOf("CompanyERP.Audit.API").ShouldBeEmpty();
        ServicesWithAnOutbox.ShouldNotContain("CompanyERP.Audit.API");
    }
}
