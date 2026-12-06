using System.Reflection;
using InventoryApp.Api.Controllers;
using InventoryApp.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace InventoryApp.Tests.Unit;

[Trait("Category", "Unit")]
public class PlatformSeparationGuardrailTests
{
    private static readonly string[] ExpectedPlatformRoutes =
    [
        "GET api/platform/tenants",
        "POST api/platform/tenants",
        "PUT api/platform/tenants/{id:int}",
        "POST api/platform/tenants/{id:int}/activate",
        "POST api/platform/tenants/{id:int}/deactivate",
        "GET api/platform/tenants/{tenantId:int}",
        "GET api/platform/tenants/{tenantId:int}/administrators",
        "POST api/platform/tenants/{tenantId:int}/administrators",
        "POST api/platform/tenants/{tenantId:int}/administrators/{adminId:int}/activate",
        "POST api/platform/tenants/{tenantId:int}/administrators/{adminId:int}/deactivate",
    ];

    private static IEnumerable<string> PlatformRoutes() =>
        typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .Select(t => (Type: t, Prefix: t.GetCustomAttribute<RouteAttribute>()?.Template))
            .Where(c => c.Prefix is not null && c.Prefix.StartsWith("api/platform"))
            .SelectMany(c => c.Type
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>())
                .SelectMany(h => h.HttpMethods.Select(method =>
                    $"{method} {c.Prefix}{(string.IsNullOrEmpty(h.Template) ? "" : "/" + h.Template)}")));

    [Fact]
    public void PlatformPermissions_AreExactlyTenantsReadAndManage()
    {
        Assert.Equal(
            new[] { PlatformPermissions.TenantsManage, PlatformPermissions.TenantsRead }.Order(),
            PlatformPermissions.All.Order());
    }

    [Fact]
    public void NoPlatformPermission_NamesAnOperationalArea()
    {
        string[] operational = ["Device", "Employee", "Session", "Pin", "Role", "Enroll", "Product", "Stock", "Location"];

        Assert.DoesNotContain(PlatformPermissions.All, p => operational.Any(o => p.Contains(o, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void ThePlatformPolicies_AreExactlyTheTwoTenantOnes()
    {
        var platform = AdminPolicies.All.Where(p => p.StartsWith(AdminPolicies.PlatformAdminPrefix));

        Assert.Equal(
            new[] { AdminPolicies.PlatformTenantsManage, AdminPolicies.PlatformTenantsRead }.Order(),
            platform.Order());
    }

    [Fact]
    public void ThePlatformRoutes_AreExactlyTheTenantAndAdministratorRoutes()
    {
        Assert.Equal(ExpectedPlatformRoutes.Order(), PlatformRoutes().Order());
    }

    [Fact]
    public void ThePlatformTenantController_HasNoShareOfTheTenantManagementCode()
    {
        Assert.False(typeof(TenantManagementController).IsAssignableFrom(typeof(PlatformTenantController)));
        Assert.False(typeof(TenantManagementController).IsAssignableFrom(typeof(PlatformController)));
    }
}
