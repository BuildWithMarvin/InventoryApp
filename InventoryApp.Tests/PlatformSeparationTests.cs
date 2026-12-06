using System.Net;
using System.Net.Http.Json;
using InventoryApp.Api.Dtos;
using InventoryApp.Api.Models;
using InventoryApp.Api.Security;
using Microsoft.EntityFrameworkCore;

[Trait("Category", "Integration")]
[Collection("Integration Tests")]
public class PlatformSeparationTests : EntraTestBase
{
    private const string NoSession = "00000000-0000-0000-0000-000000000001";

    public PlatformSeparationTests(DatabaseFixture databaseFixture)
        : base(databaseFixture)
    {
    }

    public static IEnumerable<object[]> RemovedOperationalRoutes() =>
    [
        ["GET", "/devices"],
        ["POST", "/devices"],
        ["POST", "/devices/1/enrollment-code"],
        ["POST", "/devices/1/activate"],
        ["POST", "/devices/1/deactivate"],
        ["GET", "/employees"],
        ["POST", "/employees"],
        ["PUT", "/employees/1"],
        ["PUT", "/employees/1/roles"],
        ["PUT", "/employees/1/pin"],
        ["POST", "/employees/1/activate"],
        ["POST", "/employees/1/deactivate"],
        ["GET", "/sessions"],
        ["POST", $"/sessions/{NoSession}/revoke"],
        ["PUT", "/require-pin"],
        ["GET", "/roles"],
        ["GET", "/products"],
    ];

    public static IEnumerable<object[]> AdministratorRoutes() =>
        AdministrationTests.AdminEndpoints()
            .Concat(AdministrationTests.PlatformEndpoints())
            .Append(["GET", "/api/admin/me"]);

    private static object? BodyFor(string method) => method is "POST" or "PUT" ? new { } : null;

    private string DualIdentityToken(TenantAdmin admin) =>
        EntraTestTokens.Create(Time.GetUtcNow(), objectId: admin.EntraObjectId, directoryId: admin.EntraTenantId,
            roles: [EntraTestTokens.PlatformAdminRole]);

    [Theory]
    [MemberData(nameof(RemovedOperationalRoutes))]
    public async Task APlatformAdmin_HasNoOperationalRoute_AndNothingChanges(string method, string tail)
    {
        var anna = await CreateEmployeeAsync("Anna", "A-1");
        var token = PlatformAdminToken();

        var response = await SendAsync(new HttpMethod(method), $"/api/platform/tenants/{TenantId}{tail}", BodyFor(method), token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(await Context.Devices.AnyAsync());
        Assert.Single(await Context.Employees.ToListAsync());
        var employee = await Context.Employees.Include(e => e.EmployeeRoles).ThenInclude(r => r.Role).SingleAsync(e => e.Id == anna.Id);
        Assert.True(employee.IsActive);
        Assert.False(employee.HasPin);
        Assert.Equal([DefaultRoles.WarehouseEmployee], employee.EmployeeRoles.Select(r => r.Role!.Name));
        Assert.False((await Context.Tenants.SingleAsync(t => t.Id == TenantId)).RequirePin);
    }

    [Fact]
    public async Task APlatformAdmin_CannotReachTheTenantAdministratorRoutes_OrInventory()
    {
        var token = PlatformAdminToken();

        foreach (var (method, url) in new[] { ("GET", "/api/admin/employees"), ("GET", "/api/admin/devices"), ("GET", "/api/admin/sessions"), ("PUT", "/api/admin/tenant/require-pin"), ("GET", "/api/admin/roles") })
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(new HttpMethod(method), url, BodyFor(method), token)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync("/api/products/ANY", token));
    }

    [Fact]
    public async Task APlatformAdmin_StillManagesTenants_AndTheTenantResponseHasNoPinSetting()
    {
        var token = PlatformAdminToken();

        Assert.Equal(HttpStatusCode.OK, await StatusAsync("/api/platform/tenants", token));
        var tenant = await SendAsync(HttpMethod.Get, $"/api/platform/tenants/{TenantId}", token: token);

        Assert.Equal(HttpStatusCode.OK, tenant.StatusCode);
        var body = await tenant.Content.ReadAsStringAsync();
        Assert.DoesNotContain("requirePin", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Tenant.Name, body);
    }

    [Fact]
    public async Task APlatformAdmin_CanRestoreATenantsAdministration_ByAssigningANewAdministrator()
    {
        var lost = await CreateTenantAdminAsync();
        var lostToken = TokenFor(lost);
        var token = PlatformAdminToken();
        var replacement = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.OK, await StatusAsync("/api/admin/employees", lostToken));

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/platform/tenants/{TenantId}/administrators/{lost.Id}/deactivate", token: token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/platform/tenants/{TenantId}/administrators", new { objectId = replacement }, token)).StatusCode);

        var replacementToken = EntraTestTokens.Create(Time.GetUtcNow(), objectId: replacement);
        Assert.Equal(HttpStatusCode.OK, await StatusAsync("/api/admin/employees", replacementToken));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync("/api/admin/devices", replacementToken));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync("/api/admin/employees", lostToken));
    }

    [Fact]
    public async Task ATenantAdmin_KeepsEveryAdministrationEndpoint_OfItsOwnTenant()
    {
        var token = TokenFor(await CreateTenantAdminAsync());

        foreach (var url in new[] { "/api/admin/me", "/api/admin/tenant", "/api/admin/devices", "/api/admin/employees", "/api/admin/sessions", "/api/admin/roles", "/api/admin/permissions" })
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(url, token));

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, "/api/admin/tenant/require-pin", new { required = false }, token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, "/api/admin/devices", new { name = "PDA" }, token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, "/api/admin/employees", new { name = "Tom", badgeBarcode = "T-1" }, token)).StatusCode);
    }

    [Theory]
    [MemberData(nameof(AdministratorRoutes))]
    public async Task AnIdentityThatIsPlatformAdminAndActiveTenantAdmin_IsRefusedEverywhere(string method, string url)
    {
        var admin = await CreateTenantAdminAsync();

        var response = await SendAsync(new HttpMethod(method), url, BodyFor(method), DualIdentityToken(admin));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ADualIdentity_CannotCreateATenant_NorReadOne_AndNothingIsWritten()
    {
        var admin = await CreateTenantAdminAsync();
        var token = DualIdentityToken(admin);

        var created = await SendAsync(HttpMethod.Post, "/api/platform/tenants", new { name = "New" }, token);

        Assert.Equal(HttpStatusCode.Forbidden, created.StatusCode);
        await using var noTenant = CreateContextWithoutTenant();
        Assert.False(await noTenant.Tenants.AnyAsync(t => t.Name == "New"));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync("/api/platform/tenants", token));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync($"/api/platform/tenants/{TenantId}", token));
    }

    [Fact]
    public async Task EachHalfOfTheIdentity_WorksAlone()
    {
        var admin = await CreateTenantAdminAsync();

        Assert.Equal(HttpStatusCode.OK, await StatusAsync("/api/admin/me", TokenFor(admin)));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync("/api/platform/tenants", PlatformAdminToken()));
    }

    [Fact]
    public async Task AnInactiveMapping_DoesNotMakeAPlatformAdminADualIdentity_UntilItIsActivated()
    {
        var admin = await CreateTenantAdminAsync(active: false);
        var token = DualIdentityToken(admin);

        Assert.Equal(HttpStatusCode.OK, await StatusAsync("/api/platform/tenants", token));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync("/api/admin/employees", token));

        await SetMappingActiveAsync(admin, true);
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync("/api/platform/tenants", token));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync("/api/admin/me", token));

        await SetMappingActiveAsync(admin, false);
        Assert.Equal(HttpStatusCode.OK, await StatusAsync("/api/platform/tenants", token));
    }

    [Fact]
    public async Task AnActiveMapping_InAnInactiveTenant_StillMakesTheIdentityDual()
    {
        var admin = await CreateTenantAdminAsync();
        await SetTenantActiveAsync(Tenant, false);

        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync("/api/platform/tenants", DualIdentityToken(admin)));
    }

    [Fact]
    public async Task APlatformAdmin_CannotMapItsOwnIdentity()
    {
        var self = Guid.NewGuid();
        var token = PlatformAdminToken(self);

        var own = await SendAsync(HttpMethod.Post, $"/api/platform/tenants/{TenantId}/administrators", new { objectId = self }, token);

        Assert.Equal(HttpStatusCode.Conflict, own.StatusCode);
        Assert.False(await Context.TenantAdmins.AnyAsync());

        var other = await SendAsync(HttpMethod.Post, $"/api/platform/tenants/{TenantId}/administrators", new { objectId = Guid.NewGuid() }, token);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Fact]
    public async Task APlatformAdmin_CannotActivateItsOwnMapping()
    {
        var self = Guid.NewGuid();
        var mine = await CreateTenantAdminAsync(objectId: self, active: false);
        var someoneElses = await CreateTenantAdminAsync(active: false);
        var token = PlatformAdminToken(self);

        var own = await SendAsync(HttpMethod.Post, $"/api/platform/tenants/{TenantId}/administrators/{mine.Id}/activate", token: token);

        Assert.Equal(HttpStatusCode.Conflict, own.StatusCode);
        Assert.False((await Context.TenantAdmins.SingleAsync(a => a.Id == mine.Id)).IsActive);

        var other = await SendAsync(HttpMethod.Post, $"/api/platform/tenants/{TenantId}/administrators/{someoneElses.Id}/activate", token: token);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }
}
