namespace RMS.Domain.DEntities
{

    // One unified Staff/User table for every login — waiter, cashier, kitchen
    // staff, storekeeper, admin. What a staff member can do is entirely
    // determined by their RoleID, not by their C# type. This lets an admin
    // reassign someone's role without moving data between tables.
    public class Staff
    {
        public int StaffID { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public bool IsActive { get; set; } = true;

        // True after an admin sets/resets the password: the user may only call
        // change-password until they pick their own.
        public bool MustChangePassword { get; set; }

        // Null on rows that existed before staff management (unknown).
        public DateTime? CreatedAt { get; set; }

        // Tokens issued before this moment (whole-second precision) are rejected.
        // Null on rows whose password was never changed through the API.
        public DateTime? PasswordChangedAt { get; set; }

        public int RoleID { get; set; }
        public Role Role { get; set; } = null!;

        public ICollection<Reservation> ReservationsCreated { get; set; } = new List<Reservation>();
        public ICollection<Order> OrdersCreated { get; set; } = new List<Order>();
        public ICollection<KitchenTicket> KitchenTicketsAccepted { get; set; } = new List<KitchenTicket>();
        public ICollection<Payment> PaymentsProcessed { get; set; } = new List<Payment>();
        public ICollection<Payment> PaymentsCollected { get; set; } = new List<Payment>();
        public ICollection<GRN> GRNsReceived { get; set; } = new List<GRN>();
        public ICollection<StockIssue> StockIssuesCreated { get; set; } = new List<StockIssue>();
        public ICollection<StockAdjustment> StockAdjustmentsMade { get; set; } = new List<StockAdjustment>();
        public ICollection<AuditLog> AuditLogs { get; set; } = new List<AuditLog>();
        public ICollection<LoginLog> LoginLogs { get; set; } = new List<LoginLog>();
    }
}
