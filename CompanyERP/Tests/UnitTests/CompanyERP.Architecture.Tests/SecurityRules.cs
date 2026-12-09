using System.Reflection;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Architecture.Tests;

/// <summary>
/// Security rules that must hold for every endpoint and every entity there will ever be, so adding one cannot quietly leave a hole. At run
/// time anything that declares no access rule is refused as well (deny by default), but a build that fails is better than a feature that
/// answers 403 for a reason nobody can see.
/// </summary>
public sealed class SecurityRules
{
    private static readonly string[] ApiAssemblies = ["CompanyERP.Identity.API", "CompanyERP.Administration.API", "CompanyERP.Audit.API"];

    /// <summary>Every concrete controller of every service. (Abstract base controllers are checked through the controllers that inherit them.)</summary>
    private static List<Type> Controllers { get; } =
    [
        .. ApiAssemblies
            .Select(Assembly.Load)
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(ControllerBase).IsAssignableFrom(type)),
    ];

    /// <summary>The public methods MVC can route to: everything public below ControllerBase that is not marked otherwise.</summary>
    private static IEnumerable<MethodInfo> Actions(Type controller) => controller
        .GetMethods(BindingFlags.Public | BindingFlags.Instance)
        .Where(method => !method.IsSpecialName
            && method.DeclaringType != typeof(object)
            && method.DeclaringType != typeof(ControllerBase)
            && !method.IsDefined(typeof(NonActionAttribute), inherit: true));

    private static bool DeclaresAccess(MemberInfo member) =>
        member.GetCustomAttributes(inherit: true).Any(attribute => attribute is IAuthorizeData or IAllowAnonymous);

    private static string Describe(Type controller, MethodInfo action) => $"{controller.FullName}.{action.Name}";

    [Fact]
    public void The_rules_see_the_controllers_of_every_service()
    {
        // A rule that finds nothing passes for the wrong reason.
        foreach (var assembly in ApiAssemblies)
        {
            Controllers.Count(controller => controller.Assembly.GetName().Name == assembly).ShouldBeGreaterThan(0, assembly);
        }

        Controllers.SelectMany(Actions).Count().ShouldBeGreaterThan(10);
    }

    /// <summary>One action with no access rule and one of each kind that declares one, to prove the detector can tell them apart.</summary>
    private sealed class SampleController : ControllerBase
    {
        [HttpGet("bare")]
        public OkResult Bare() => Ok();

        [HttpGet("signed-in"), Authorize]
        public OkResult SignedIn() => Ok();

        [HttpGet("permitted"), HasPermission("administration.basic.companies.company.view")]
        public OkResult Permitted() => Ok();

        [HttpGet("open"), AllowAnonymous]
        public OkResult Open() => Ok();

        [HttpGet("internal"), InternalEndpoint]
        public OkResult Internal() => Ok();

        [NonAction]
        public OkResult HelperNotAnEndpoint() => Ok();
    }

    [Fact]
    public void The_detector_finds_an_endpoint_without_a_rule_and_recognises_each_kind_of_rule()
    {
        var actions = Actions(typeof(SampleController)).ToList();

        actions.Select(action => action.Name).Order().ToList().ShouldBe(["Bare", "Internal", "Open", "Permitted", "SignedIn"], customMessage: "a [NonAction] method is not an endpoint");
        actions.Where(action => !DeclaresAccess(action)).Select(action => action.Name).ShouldBe(["Bare"]);
    }

    [Fact]
    public void Every_endpoint_declares_its_access_rule()
    {
        var undeclared = Controllers
            .SelectMany(controller => Actions(controller)
                .Where(action => !DeclaresAccess(action) && !DeclaresAccess(controller) && !DeclaresAccess(action.DeclaringType!))
                .Select(action => Describe(controller, action)))
            .ToList();

        undeclared.ShouldBeEmpty("Put [HasPermission(...)], [Authorize], [AllowAnonymous] or [InternalEndpoint] on the action or its controller.");
    }

    [Fact]
    public void Every_permission_a_controller_asks_for_is_in_the_catalog()
    {
        var known = PermissionManifests.All.SelectMany(manifest => manifest.PermissionCodes()).ToHashSet(StringComparer.Ordinal);

        var unknown = Controllers
            .SelectMany(controller => controller.GetCustomAttributes<HasPermissionAttribute>(inherit: true)
                .Concat(Actions(controller).SelectMany(action => action.GetCustomAttributes<HasPermissionAttribute>(inherit: true)))
                .Select(attribute => $"{controller.Name}: {attribute.Permission}"))
            .Where(entry => !known.Contains(entry[(entry.IndexOf(": ", StringComparison.Ordinal) + 2)..]))
            .Distinct()
            .ToList();

        unknown.ShouldBeEmpty("A permission that is not in a manifest can never be granted, so the endpoint could never be reached by anyone.");
    }

    [Fact]
    public void The_internal_surface_is_exactly_the_controllers_routed_under_internal()
    {
        static string Route(Type controller) => controller.GetCustomAttributes<RouteAttribute>(inherit: true).Select(route => route.Template).FirstOrDefault() ?? string.Empty;

        var routedInternally = Controllers.Where(controller => Route(controller).StartsWith("internal/", StringComparison.Ordinal)).Select(controller => controller.FullName).Order();
        var declaredInternal = Controllers.Where(controller => controller.IsDefined(typeof(InternalEndpointAttribute), inherit: true)).Select(controller => controller.FullName).Order();

        // [InternalEndpoint] makes an endpoint anonymous in ASP.NET Core terms because the internal API key guard in front of the router
        // decides who may call it, and that guard only covers /internal/**. On any other route it would be an open door.
        declaredInternal.ShouldBe(routedInternally, "[InternalEndpoint] belongs on a controller routed under internal/, and on no other");
    }

    [Fact]
    public void An_internal_endpoint_is_marked_on_the_controller_never_on_a_single_action()
    {
        var offenders = Controllers
            .SelectMany(controller => Actions(controller)
                .Where(action => action.IsDefined(typeof(InternalEndpointAttribute), inherit: false) && !controller.IsDefined(typeof(InternalEndpointAttribute), inherit: true))
                .Select(action => Describe(controller, action)))
            .ToList();

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void No_public_route_is_mixed_into_an_internal_controller()
    {
        var offenders = Controllers
            .Where(controller => controller.IsDefined(typeof(InternalEndpointAttribute), inherit: true))
            .SelectMany(controller => Actions(controller)
                .Select(action => (controller, action, Template: action.GetCustomAttributes<HttpMethodAttribute>(inherit: true).Select(verb => verb.Template).FirstOrDefault()))
                .Where(entry => entry.Template is { } template && template.StartsWith('/'))
                .Select(entry => Describe(entry.controller, entry.action)))
            .ToList();

        offenders.ShouldBeEmpty("An absolute action route would escape the internal/ prefix of its controller.");
    }

    [Fact]
    public void The_change_recorder_accounts_for_every_entity_of_Identitys_model()
    {
        using var context = new IdentityDesignTimeFactory().CreateDbContext([]);

        var tracked = AuthzChangeRecorder.TrackedTypes.ToHashSet();
        var ignored = AuthzChangeRecorder.IgnoredTypes.ToHashSet();
        var model = context.Model.GetEntityTypes().Select(entity => entity.ClrType).ToList();

        model.Where(type => !tracked.Contains(type) && !ignored.Contains(type)).Select(type => type.Name).ShouldBeEmpty(
            "A new entity either can change what someone may do (give AuthzChangeRecorder a handler for it) or cannot (list it in IgnoredTypes, with the reason).");

        tracked.Intersect(ignored).ShouldBeEmpty("An entity is either watched or ignored, not both.");
        tracked.Concat(ignored).Where(type => !model.Contains(type)).Select(type => type.Name).ShouldBeEmpty("The recorder names a type that is not in the model.");
    }
}
