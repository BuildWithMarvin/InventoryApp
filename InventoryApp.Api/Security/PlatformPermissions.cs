namespace InventoryApp.Api.Security
{
    /// <summary>
    /// What a Platform Admin may do. Deliberately a separate, explicit list: it is not a database role
    /// and never mixes with the tenant permission catalog (<see cref="Permissions"/>).
    ///
    /// Decisions D8 and D19: a Platform Admin manages tenants and their administrators, nothing
    /// operational: no employees, devices, enrollment, PINs, sessions, roles or inventory. A test keeps
    /// it that way.
    /// </summary>
    public static class PlatformPermissions
    {
        public const string TenantsRead = "Platform.Tenants.Read";
        public const string TenantsManage = "Platform.Tenants.Manage";

        public static IReadOnlyList<string> All { get; } =
        [
            TenantsRead,
            TenantsManage,
        ];
    }
}
