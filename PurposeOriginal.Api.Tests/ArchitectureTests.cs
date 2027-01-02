using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Features.Auth;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Locations;
using PurposeOriginal.Api.Features.Ofe.Content;
using PurposeOriginal.Api.Features.Ofe.Events;
using PurposeOriginal.Api.Features.Ofe.Models;
using PurposeOriginal.Api.Features.Ofe.Tickets;
using PurposeOriginal.Api.Features.Ofe.Volunteers;
using PurposeOriginal.Api.Features.Partners;
using PurposeOriginal.Api.Features.Payments;
using PurposeOriginal.Api.Features.Subscribers;

namespace PurposeOriginal.Api.Tests;

/// <summary>The four house rules from the README, checked by reflection on every build.</summary>
public class ArchitectureTests
{
    private static readonly Assembly Api = typeof(Program).Assembly;

    private static readonly Type[] Controllers = Api.GetTypes()
        .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
        .ToArray();

    /// <summary>
    /// Everything public must be listed here on purpose. Adding a public endpoint means adding it to this list in the same change.
    /// </summary>
    private static readonly HashSet<string> ApprovedAnonymous =
    [
        $"{nameof(AuthController)}.{nameof(AuthController.Login)}",
        nameof(EventsController),
        nameof(VolunteersController),
        nameof(SubscribersController),
        nameof(LocationsController),
        nameof(FilesController),
        nameof(ModelApplicationsController),
        nameof(TicketOrdersController),
        nameof(PaystackWebhookController),
        nameof(AnnouncementsController),
        nameof(GalleryController),
        nameof(PartnerEnquiriesController),
    ];

    [Fact]
    public void Rule1_only_approved_endpoints_allow_anonymous_access()
    {
        var anonymous = new List<string>();
        foreach (var controller in Controllers)
        {
            if (controller.GetCustomAttribute<AllowAnonymousAttribute>(inherit: true) is not null)
                anonymous.Add(controller.Name);

            anonymous.AddRange(Actions(controller)
                .Where(m => m.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
                .Select(m => $"{controller.Name}.{m.Name}"));
        }

        Assert.Empty(anonymous.Except(ApprovedAnonymous));
    }

    [Fact]
    public void Rule2_admin_controllers_inherit_the_base_and_live_under_api_admin()
    {
        foreach (var controller in Controllers)
        {
            var route = controller.GetCustomAttribute<RouteAttribute>()?.Template ?? "";
            var isAdminByName = controller.Name.StartsWith("Admin", StringComparison.Ordinal);
            var isAdminByRoute = route.StartsWith("api/admin", StringComparison.OrdinalIgnoreCase);

            if (isAdminByName || isAdminByRoute)
            {
                Assert.True(typeof(AdminControllerBase).IsAssignableFrom(controller),
                    $"{controller.Name} must inherit AdminControllerBase.");
                Assert.True(isAdminByRoute, $"{controller.Name} must be routed under api/admin/ (is '{route}').");
                Assert.True(isAdminByName, $"{controller.Name} is under api/admin/ so its name must start with Admin.");
            }
        }
    }

    [Fact]
    public void Rule3_controllers_never_accept_or_return_domain_entities()
    {
        var offenders = new List<string>();
        foreach (var controller in Controllers)
        foreach (var action in Actions(controller))
        {
            var types = action.GetParameters().Select(p => p.ParameterType).Append(action.ReturnType);
            offenders.AddRange(types.SelectMany(Flatten).Where(IsDomainEntity)
                .Select(t => $"{controller.Name}.{action.Name} uses {t.Name}"));
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void Rule4_controllers_do_not_take_the_database_context()
    {
        var offenders = Controllers
            .Where(c => c.GetConstructors().SelectMany(ctor => ctor.GetParameters())
                .Any(p => typeof(DbContext).IsAssignableFrom(p.ParameterType)))
            .Select(c => c.Name);

        Assert.Empty(offenders);
    }

    private static IEnumerable<MethodInfo> Actions(Type controller) =>
        controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName && m.GetCustomAttribute<NonActionAttribute>() is null);

    /// <summary>Unwraps Task&lt;T&gt;, ActionResult&lt;T&gt;, lists, arrays and so on.</summary>
    private static IEnumerable<Type> Flatten(Type type)
    {
        yield return type;
        if (type.IsArray)
            foreach (var t in Flatten(type.GetElementType()!)) yield return t;
        if (type.IsGenericType)
            foreach (var arg in type.GetGenericArguments())
            foreach (var t in Flatten(arg)) yield return t;
    }

    /// <summary>Domain classes are entities; Domain enums (statuses used as filters) are fine.</summary>
    private static bool IsDomainEntity(Type t) =>
        !t.IsEnum && t.Namespace?.StartsWith("PurposeOriginal.Api.Domain", StringComparison.Ordinal) == true;
}
