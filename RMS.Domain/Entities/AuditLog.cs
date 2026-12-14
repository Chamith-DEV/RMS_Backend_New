namespace RMS.Domain.DEntities
{
    public class AuditLog
    {
        public int AuditLogID { get; set; }

        // Null = the system itself (a background worker), shown as "System".
        public int? StaffID { get; set; }
        public Staff? Staff { get; set; }

        public string Module { get; set; } = string.Empty;
        public string ActionType { get; set; } = string.Empty;
        public string? EntityName { get; set; }
        public int? EntityID { get; set; }
        public string? OldValue { get; set; }
        public string? NewValue { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;

        public int? OrderID { get; set; }
        public Order? Order { get; set; }

        // ---- Added by AddAuditLogDetails. Rows are append-only (see RMSDbContext guard). ----
        // StaffID above is the actor. These snapshots survive a later rename, role change or deactivation.
        public string? ActorUsername { get; set; }
        public string? ActorRole { get; set; }

        // Short human-readable sentence. Never contains passwords, hashes, tokens, or customer phone/email.
        public string? Summary { get; set; }

        // Compact JSON (before/after of non-sensitive fields only), capped at DetailsMaxLength.
        public string? Details { get; set; }

        public string? ClientIp { get; set; }

        // Optional pointer to a related record (Order, Shift, ...). No foreign key on purpose.
        public string? CorrelationType { get; set; }
        public int? CorrelationID { get; set; }

        public const int ModuleMaxLength = 40;
        public const int ActionTypeMaxLength = 60;
        public const int EntityNameMaxLength = 60;
        public const int ActorUsernameMaxLength = 50;
        public const int ActorRoleMaxLength = 30;
        public const int SummaryMaxLength = 500;
        public const int DetailsMaxLength = 4000;
        public const int ClientIpMaxLength = 45;
        public const int CorrelationTypeMaxLength = 20;
    }
}
