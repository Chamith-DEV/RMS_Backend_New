namespace RMS.Domain.DEntities
{
    // A Role is created/edited by Admins at runtime (e.g. "Waiter", "Cashier",
    // "Kitchen Staff", "Storekeeper", "Manager", "Admin"). Not hardcoded in
    // code, because the audit log requirements call for "Role changes" and
    // "Permission updates" as live admin actions.
    public class Role
    {
        public int RoleID { get; set; }
        public string RoleName { get; set; } = string.Empty;

        public ICollection<Staff> Staff { get; set; } = new List<Staff>();
        public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
    }

    // A single capability, e.g. "CanVoidOrder", "CanApplyDiscount", "CanAccessInventory".
    public class Permission
    {
        public int PermissionID { get; set; }
        public string PermissionName { get; set; } = string.Empty;
        public string? Module { get; set; }

        public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
    }

    // Bridge table resolving the many-to-many between Role and Permission.
    public class RolePermission
    {
        public int RoleID { get; set; }
        public Role Role { get; set; } = null!;

        public int PermissionID { get; set; }
        public Permission Permission { get; set; } = null!;
    }
}
