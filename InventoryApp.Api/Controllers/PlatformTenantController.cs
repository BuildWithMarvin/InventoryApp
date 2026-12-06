using InventoryApp.Api.Data;
using InventoryApp.Api.Dtos;
using InventoryApp.Api.Models;
using InventoryApp.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace InventoryApp.Api.Controllers
{
    [Route("api/platform/tenants/{tenantId:int}")]
    [ApiController]
    [BindRouteTenant]
    public class PlatformTenantController : ControllerBase
    {
        private readonly InventoryDbContext _context;
        private readonly EntraOptions _entra;
        private readonly TimeProvider _time;

        public PlatformTenantController(InventoryDbContext context, TimeProvider time, IOptions<EntraOptions> entra)
        {
            _context = context;
            _entra = entra.Value;
            _time = time;
        }

        private ObjectResult Refuse(int status, string title) =>
            StatusCode(status, new ProblemDetails { Status = status, Title = title });

        private ObjectResult Clash(string title) => Refuse(StatusCodes.Status409Conflict, title);

        private bool IsCaller(Guid objectId) =>
            Guid.TryParse(User.FindFirst(InventoryClaims.EntraObject)?.Value, out var caller) && caller == objectId;

        [HttpGet]
        [Authorize(Policy = AdminPolicies.PlatformTenantsRead)]
        public async Task<ActionResult<TenantSummaryDto>> GetTenant()
        {
            var tenant = await _context.Tenants.SingleAsync(t => t.Id == _context.RequireTenantId());

            return Ok(TenantSummaryDto.FromEntity(tenant));
        }

        // How a Tenant Admin comes to exist: a Platform Admin maps an Entra identity (the object id of a user
        // or invited guest in the configured directory) to this tenant's TenantAdmin role. Until that row is
        // there, the person can sign in to Entra but is no administrator here.

        [HttpGet("administrators")]
        [Authorize(Policy = AdminPolicies.PlatformTenantsManage)]
        public async Task<ActionResult<IReadOnlyList<TenantAdminDto>>> ListAdministrators()
        {
            var admins = await _context.TenantAdmins.Include(a => a.Role).OrderBy(a => a.CreatedAt).ThenBy(a => a.Id).ToListAsync();

            return Ok(admins.Select(TenantAdminDto.FromEntity).ToList());
        }

        [HttpPost("administrators")]
        [Authorize(Policy = AdminPolicies.PlatformTenantsManage)]
        public async Task<ActionResult<TenantAdminDto>> AddAdministrator(CreateTenantAdminRequest request)
        {
            if (!_entra.Enabled)
                return Clash("Entra is not configured, so no administrator could sign in.");

            if (IsCaller(request.ObjectId!.Value))
                return Clash("You cannot map your own identity.");

            var role = await _context.Roles.Include(r => r.Permissions)
                .FirstOrDefaultAsync(r => r.Name == DefaultRoles.TenantAdmin && r.Scope == PermissionScope.Admin);

            if (role is null)
                return Clash("The tenant has no TenantAdmin role.");

            TenantAdmin admin;

            try
            {
                admin = new TenantAdmin(role, _entra.GetDirectoryId(), request.ObjectId!.Value, _time.GetUtcNow(), request.DisplayName);
            }
            catch (ArgumentException ex)
            {
                return Refuse(StatusCodes.Status400BadRequest, ex.Message);
            }

            // An identity administers one tenant, so look across all of them. The answer doesn't say which.
            var taken = await _context.TenantAdmins.IgnoreQueryFilters()
                .AnyAsync(a => a.EntraTenantId == admin.EntraTenantId && a.EntraObjectId == admin.EntraObjectId);

            if (taken)
                return Clash("This identity is already an administrator (of this or another tenant).");

            _context.TenantAdmins.Add(admin);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                return Clash("This identity is already an administrator (of this or another tenant).");
            }

            return Ok(TenantAdminDto.FromEntity(admin));
        }

        [HttpPost("administrators/{adminId:int}/activate")]
        [Authorize(Policy = AdminPolicies.PlatformTenantsManage)]
        public Task<ActionResult<TenantAdminDto>> ActivateAdministrator(int adminId) => SetAdministratorActive(adminId, true);

        [HttpPost("administrators/{adminId:int}/deactivate")]
        [Authorize(Policy = AdminPolicies.PlatformTenantsManage)]
        public Task<ActionResult<TenantAdminDto>> DeactivateAdministrator(int adminId) => SetAdministratorActive(adminId, false);

        private async Task<ActionResult<TenantAdminDto>> SetAdministratorActive(int adminId, bool active)
        {
            var admin = await _context.TenantAdmins.Include(a => a.Role).FirstOrDefaultAsync(a => a.Id == adminId);

            if (admin is null)
                return Refuse(StatusCodes.Status404NotFound, "Administrator not found.");

            if (active && IsCaller(admin.EntraObjectId))
                return Clash("You cannot activate your own mapping.");

            if (active)
                admin.Activate();
            else
                admin.Deactivate(_time.GetUtcNow());

            await _context.SaveChangesAsync();

            return Ok(TenantAdminDto.FromEntity(admin));
        }
    }
}
