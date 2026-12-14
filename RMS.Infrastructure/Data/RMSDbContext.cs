using Microsoft.EntityFrameworkCore;
using RMS.Domain.DEntities;

namespace RMS.Infrastructure.Data;

public class RMSDbContext : DbContext
{
    public RMSDbContext(DbContextOptions<RMSDbContext> options) : base(options) { }

    // The audit log is append-only. This guard stops application code from updating or deleting
    // an audit row through EF. It does not touch plain SQL (e.g. deploy/go-live-data-reset.sql, run
    // by an administrator), EF migrations, or inserts. The database login also gets
    // DENY UPDATE, DELETE on dbo.AuditLogs (see INSTALL_BACKEND.md), which is the real protection.
    private void EnsureAuditLogIsAppendOnly()
    {
        foreach (var entry in ChangeTracker.Entries<AuditLog>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException(
                    "AuditLog rows are append-only and cannot be modified or deleted.");
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureAuditLogIsAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnsureAuditLogIsAppendOnly();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    // RBAC
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<Staff> Staff => Set<Staff>();

    // Customer / tables / reservations
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<RestaurantTable> RestaurantTables => Set<RestaurantTable>();
    public DbSet<Reservation> Reservations => Set<Reservation>();

    // Menu / modifiers
    public DbSet<MenuCategory> MenuCategories => Set<MenuCategory>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<Modifier> Modifiers => Set<Modifier>();
    public DbSet<MenuItemModifier> MenuItemModifiers => Set<MenuItemModifier>();
    public DbSet<OrderItemModifier> OrderItemModifiers => Set<OrderItemModifier>();

    // Discounts
    public DbSet<Discount> Discounts => Set<Discount>();
    public DbSet<DiscountMenuItem> DiscountMenuItems => Set<DiscountMenuItem>();
    public DbSet<OrderDiscount> OrderDiscounts => Set<OrderDiscount>();
    public DbSet<OrderItemDiscount> OrderItemDiscounts => Set<OrderItemDiscount>();

    // Orders
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<DineInOrder> DineInOrders => Set<DineInOrder>();
    public DbSet<TakeawayOrder> TakeawayOrders => Set<TakeawayOrder>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    // Kitchen / billing
    public DbSet<KitchenTicket> KitchenTickets => Set<KitchenTicket>();
    public DbSet<KitchenTicketItem> KitchenTicketItems => Set<KitchenTicketItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Refund> Refunds => Set<Refund>();

    // Inventory
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();
    public DbSet<GRN> GRNs => Set<GRN>();
    public DbSet<GRNItem> GRNItems => Set<GRNItem>();
    public DbSet<StockIssue> StockIssues => Set<StockIssue>();
    public DbSet<StockIssueItem> StockIssueItems => Set<StockIssueItem>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();

    // Audit
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<LoginLog> LoginLogs => Set<LoginLog>();
    public DbSet<LoginLockout> LoginLockouts => Set<LoginLockout>();

    // Tax
    public DbSet<TaxSetting> TaxSettings => Set<TaxSetting>();

    // GRN Reversals
    public DbSet<GrnReversal> GrnReversals => Set<GrnReversal>();
    public DbSet<GrnReversalItem> GrnReversalItems => Set<GrnReversalItem>();

    // Daily Order Counter
    public DbSet<DailyOrderCounter> DailyOrderCounters => Set<DailyOrderCounter>();

    // Daily KOT Counter
    public DbSet<DailyKOTCounter> DailyKOTCounters => Set<DailyKOTCounter>();

    // Invoice Counter
    public DbSet<InvoiceCounter> InvoiceCounters => Set<InvoiceCounter>();

    // Cashier Shifts
    public DbSet<CashierShift> CashierShifts => Set<CashierShift>();
    public DbSet<CashMovement> CashMovements => Set<CashMovement>();

    // Work time
    public DbSet<WorkSession> WorkSessions => Set<WorkSession>();

    // Expenses
    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();
    public DbSet<Expense> Expenses => Set<Expense>();

    // Restaurant settings (single row, Id = 1)
    public DbSet<RestaurantSettings> RestaurantSettings => Set<RestaurantSettings>();
    public DbSet<PrintJob> PrintJobs => Set<PrintJob>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // ---------------------------------------------------------------
        // ORDER: Table-Per-Type (TPT). DineInOrder / TakeawayOrder each
        // get their own table; OrderID is the shared PK/FK.
        // ---------------------------------------------------------------
        modelBuilder.Entity<Order>().ToTable("Orders");
        modelBuilder.Entity<DineInOrder>().ToTable("DineInOrders");
        modelBuilder.Entity<TakeawayOrder>().ToTable("TakeawayOrders");

        // ---------------------------------------------------------------
        // Explicit primary keys — EF Core convention expects 'Id' or
        // '[ClassName]ID'. Any entity using a different name needs this.
        // ---------------------------------------------------------------
        modelBuilder.Entity<MenuCategory>().HasKey(mc => mc.CategoryID);
        modelBuilder.Entity<RestaurantTable>().HasKey(rt => rt.TableID);
        modelBuilder.Entity<InventoryItem>().HasKey(i => i.ItemID);
        modelBuilder.Entity<GRN>().HasKey(g => g.GRNID);
        modelBuilder.Entity<GRNItem>().HasKey(gi => gi.GRNItemID);
        modelBuilder.Entity<StockIssue>().HasKey(s => s.StockIssueID);
        modelBuilder.Entity<StockIssueItem>().HasKey(si => si.StockIssueItemID);
        modelBuilder.Entity<StockAdjustment>().HasKey(sa => sa.AdjustmentID);
        modelBuilder.Entity<KitchenTicket>().HasKey(k => k.KOTID);
        modelBuilder.Entity<KitchenTicketItem>().HasKey(k => k.KitchenTicketItemID);

        // ---------------------------------------------------------------
        // Composite primary keys for pure bridge tables.
        // ---------------------------------------------------------------
        modelBuilder.Entity<RolePermission>().HasKey(rp => new { rp.RoleID, rp.PermissionID });
        modelBuilder.Entity<MenuItemModifier>().HasKey(mm => new { mm.MenuItemID, mm.ModifierID });
        modelBuilder.Entity<DiscountMenuItem>().HasKey(dm => new { dm.DiscountID, dm.MenuItemID });

        // ---------------------------------------------------------------
        // DailyOrderCounter — composite PK is just the business date.
        // One row per day, never deleted — permanent counter history.
        // ---------------------------------------------------------------
        modelBuilder.Entity<DailyOrderCounter>()
            .HasKey(d => d.BusinessDate);

        // ---------------------------------------------------------------
        // DailyKOTCounter — composite PK: BusinessDate + Station.
        // Kitchen and Bar have independent sequences per day.
        // ---------------------------------------------------------------
        modelBuilder.Entity<DailyKOTCounter>()
            .HasKey(d => new { d.BusinessDate, d.Station });

        // Year is a business value (2026, 2027...) set explicitly by InvoiceNumberService,
        // so it must not be an IDENTITY column.
        modelBuilder.Entity<InvoiceCounter>().HasKey(c => c.Year);
        modelBuilder.Entity<InvoiceCounter>().Property(c => c.Year).ValueGeneratedNever();
        modelBuilder.Entity<Payment>().Property(p => p.ReservationFee).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Order>().HasIndex(o => o.InvoiceNumber)
            .IsUnique()
            .HasFilter("[InvoiceNumber] != ''");
        modelBuilder.Entity<Reservation>().Property(r => r.ReservationFee).HasColumnType("decimal(10,2)");

        // ---------------------------------------------------------------
        // Staff has SIX relationships back to itself/other tables that
        // EF Core can't auto-wire (ambiguous FK direction), so each one
        // needs an explicit HasOne/WithMany + a distinct FK name.
        // ---------------------------------------------------------------
        modelBuilder.Entity<Payment>()
            .HasOne(p => p.ProcessedByStaff)
            .WithMany(s => s.PaymentsProcessed)
            .HasForeignKey(p => p.ProcessedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Payment>()
            .HasOne(p => p.CollectedByStaff)
            .WithMany(s => s.PaymentsCollected)
            .HasForeignKey(p => p.CollectedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<KitchenTicket>()
            .HasOne(k => k.AcceptedByStaff)
            .WithMany(s => s.KitchenTicketsAccepted)
            .HasForeignKey(k => k.AcceptedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Order>()
            .HasOne(o => o.CancelledByStaff)
            .WithMany()
            .HasForeignKey(o => o.CancelledByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Order>().Property(o => o.CancelReason).HasMaxLength(500);

        modelBuilder.Entity<RestaurantSettings>().Property(s => s.ReservationFee).HasColumnType("decimal(10,2)");

        // One live order per reservation, so its fee cannot be charged twice. The plain index is
        // declared too: without it EF would drop it in favour of the filtered one.
        modelBuilder.Entity<Order>().HasIndex(o => o.ReservationID);
        modelBuilder.Entity<Order>()
            .HasIndex(o => o.ReservationID, "UX_Orders_ReservationID_Live")
            .IsUnique()
            .HasFilter("[ReservationID] IS NOT NULL AND [CancelledAt] IS NULL");

        modelBuilder.Entity<OrderItem>()
            .HasOne(oi => oi.VoidedByStaff)
            .WithMany()
            .HasForeignKey(oi => oi.VoidedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Refund>()
            .HasOne(r => r.ApprovedByStaff)
            .WithMany()
            .HasForeignKey(r => r.ApprovedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);


        // GrnReversal cascade path fixes
        modelBuilder.Entity<GrnReversal>()
            .HasOne(r => r.GRN)
            .WithMany()
            .HasForeignKey(r => r.GRNID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<GrnReversal>()
            .HasOne(r => r.ReversedByStaff)
            .WithMany()
            .HasForeignKey(r => r.ReversedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<GrnReversalItem>()
            .HasOne(ri => ri.Reversal)
            .WithMany(r => r.Items)
            .HasForeignKey(ri => ri.ReversalID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<GrnReversalItem>()
            .HasOne(ri => ri.Item)
            .WithMany()
            .HasForeignKey(ri => ri.ItemID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<GrnReversalItem>()
            .Property(ri => ri.QuantityReversed)
            .HasColumnType("decimal(10,3)");

        modelBuilder.Entity<GrnReversal>().HasKey(r => r.ReversalID);
        modelBuilder.Entity<GrnReversalItem>().HasKey(ri => ri.GrnReversalItemID);


        // ---------------------------------------------------------------
        // Money fields — explicit decimal precision.
        // ---------------------------------------------------------------
        modelBuilder.Entity<MenuItem>().Property(m => m.Price).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Modifier>().Property(m => m.ExtraPrice).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<OrderItemModifier>().Property(m => m.PriceAtOrder).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Discount>().Property(d => d.Value).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Discount>().Property(d => d.MinOrderAmount).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<OrderDiscount>().Property(od => od.AmountApplied).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Refund>().Property(r => r.Amount).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Order>().Property(o => o.TotalAmount).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Order>().Property(o => o.Subtotal).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Order>().Property(o => o.ItemDiscountTotal).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Order>().Property(o => o.OrderDiscountTotal).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Order>().Property(o => o.TaxRate).HasColumnType("decimal(5,2)");
        modelBuilder.Entity<Order>().Property(o => o.TaxAmount).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Order>().Property(o => o.ReservationFee).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<OrderItem>().Property(oi => oi.UnitPrice).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Payment>().Property(p => p.Amount).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Payment>().Property(p => p.TaxAmount).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Payment>().Property(p => p.DiscountAmount).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<InventoryItem>().Property(i => i.StockQuantity).HasColumnType("decimal(10,3)");
        modelBuilder.Entity<InventoryItem>().Property(i => i.ReorderLevel).HasColumnType("decimal(10,3)");
        modelBuilder.Entity<GRNItem>().Property(i => i.Quantity).HasColumnType("decimal(10,3)");
        modelBuilder.Entity<GRNItem>().Property(i => i.UnitCost).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<StockIssueItem>().Property(i => i.Quantity).HasColumnType("decimal(10,3)");
        modelBuilder.Entity<StockAdjustment>().Property(a => a.QuantityChange).HasColumnType("decimal(10,3)");

        // ---------------------------------------------------------------
        // Concurrency tokens — see RestaurantTable.RowVersion /
        // InventoryItem.RowVersion / Order.RowVersion for why these exist.
        // ---------------------------------------------------------------
        modelBuilder.Entity<RestaurantTable>().Property(t => t.RowVersion).IsRowVersion();
        modelBuilder.Entity<InventoryItem>().Property(i => i.RowVersion).IsRowVersion();
        modelBuilder.Entity<Order>().Property(o => o.RowVersion).IsRowVersion();

        // ---------------------------------------------------------------
        // Unique constraints.
        // ---------------------------------------------------------------
        modelBuilder.Entity<RestaurantTable>().HasIndex(t => t.TableNumber).IsUnique();
        modelBuilder.Entity<MenuItem>().HasIndex(m => new { m.CategoryID, m.Name }).IsUnique();
        modelBuilder.Entity<Staff>().HasIndex(s => s.Username).IsUnique();
        modelBuilder.Entity<InventoryItem>().HasIndex(i => i.ItemCode).IsUnique();
        modelBuilder.Entity<KitchenTicketItem>().HasIndex(k => new { k.KOTID, k.OrderItemID }).IsUnique();

        // ---------------------------------------------------------------
        // FK indexes — queried constantly, not auto-indexed by SQL Server.
        // ---------------------------------------------------------------
        modelBuilder.Entity<Reservation>().HasIndex(r => r.TableID);
        modelBuilder.Entity<Reservation>().HasIndex(r => r.CustomerID);
        modelBuilder.Entity<Order>().HasIndex(o => o.CreatedByStaffID);
        modelBuilder.Entity<Order>().HasIndex(o => o.CustomerID);
        modelBuilder.Entity<DineInOrder>().HasIndex(o => o.TableID);
        modelBuilder.Entity<OrderItem>().HasIndex(oi => oi.OrderID);
        modelBuilder.Entity<OrderItem>().HasIndex(oi => oi.MenuItemID);
        modelBuilder.Entity<KitchenTicket>().HasIndex(k => k.OrderID);
        modelBuilder.Entity<Payment>().HasIndex(p => p.OrderID);

        // Report indexes: every report filters by a date range on these columns.
        // Payments/Refunds/OrderDiscounts carry the columns the report queries read, so the
        // range scan is answered from the index alone (no lookups into the table).
        modelBuilder.Entity<Payment>().HasIndex(p => p.PaymentDate)
            .IncludeProperties(p => new { p.PaymentStatus, p.OrderID, p.Amount, p.TaxAmount,
                                          p.DiscountAmount, p.ReservationFee, p.PaymentMethod });
        modelBuilder.Entity<Refund>().HasIndex(r => r.RefundDate)
            .IncludeProperties(r => new { r.PaymentID, r.Amount });
        modelBuilder.Entity<Order>().HasIndex(o => o.PaidAt);
        modelBuilder.Entity<OrderDiscount>().HasIndex(od => od.AppliedAt)
            .IncludeProperties(od => new { od.DiscountID, od.AmountApplied });
        modelBuilder.Entity<OrderItem>().HasIndex(oi => oi.VoidedAt);
        modelBuilder.Entity<AuditLog>().HasIndex(a => a.StaffID);
        modelBuilder.Entity<AuditLog>().HasIndex(a => a.OrderID);
        modelBuilder.Entity<AuditLog>(e =>
        {
            e.Property(a => a.Module).HasMaxLength(AuditLog.ModuleMaxLength);
            e.Property(a => a.ActionType).HasMaxLength(AuditLog.ActionTypeMaxLength);
            e.Property(a => a.EntityName).HasMaxLength(AuditLog.EntityNameMaxLength);
            e.Property(a => a.ActorUsername).HasMaxLength(AuditLog.ActorUsernameMaxLength);
            e.Property(a => a.ActorRole).HasMaxLength(AuditLog.ActorRoleMaxLength);
            e.Property(a => a.Summary).HasMaxLength(AuditLog.SummaryMaxLength);
            e.Property(a => a.Details).HasMaxLength(AuditLog.DetailsMaxLength);
            e.Property(a => a.ClientIp).HasMaxLength(AuditLog.ClientIpMaxLength);
            e.Property(a => a.CorrelationType).HasMaxLength(AuditLog.CorrelationTypeMaxLength);

            // Review screens read newest first, filtered by actor, action, entity or correlation.
            e.HasIndex(a => a.Timestamp).IsDescending();
            e.HasIndex(a => new { a.StaffID, a.Timestamp }).IsDescending(false, true);
            e.HasIndex(a => new { a.ActionType, a.Timestamp }).IsDescending(false, true);
            e.HasIndex(a => new { a.EntityName, a.EntityID });
            e.HasIndex(a => new { a.CorrelationType, a.CorrelationID });
        });
        modelBuilder.Entity<LoginLog>().HasIndex(l => l.StaffID);

        modelBuilder.Entity<LoginLockout>(e =>
        {
            e.HasKey(l => l.UsernameKey);
            e.Property(l => l.UsernameKey).HasMaxLength(LoginLockout.MaxKeyLength).ValueGeneratedNever();
            e.Property(l => l.RowVersion).IsRowVersion();
        });

        // ---------------------------------------------------------------
        // Restrict deletes on financial/history tables — never let a
        // parent delete silently wipe money or audit records.
        // ---------------------------------------------------------------
        modelBuilder.Entity<Payment>()
            .HasOne(p => p.Order)
            .WithMany(o => o.Payments)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<AuditLog>()
            .HasOne(a => a.Order)
            .WithMany(o => o.AuditLogs)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<KitchenTicketItem>()
            .HasOne(kti => kti.OrderItem)
            .WithMany(oi => oi.KitchenTicketItems)
            .OnDelete(DeleteBehavior.Restrict);

        // ---------------------------------------------------------------
        // TaxSetting — only one active rate allowed at a time.
        // Staff FK needs explicit wiring to avoid multiple cascade paths.
        // ---------------------------------------------------------------
        modelBuilder.Entity<TaxSetting>()
            .HasOne(ts => ts.CreatedByStaff)
            .WithMany()
            .HasForeignKey(ts => ts.CreatedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<TaxSetting>()
            .Property(ts => ts.Rate)
            .HasColumnType("decimal(5,2)");

        modelBuilder.Entity<Order>()
            .Property(o => o.TaxName)
            .HasMaxLength(100);

        modelBuilder.Entity<TaxSetting>()
            .HasIndex(ts => ts.IsActive)
            .IsUnique()
            .HasFilter("[IsActive] = 1");

        // Phone is the customer's natural key. The length cap is required: SQL Server cannot
        // index nvarchar(max).
        modelBuilder.Entity<Customer>()
            .Property(c => c.Phone)
            .HasMaxLength(30);
        modelBuilder.Entity<Customer>()
            .HasIndex(c => c.Phone)
            .IsUnique();

        // ---------------------------------------------------------------
        // OrderItemDiscount
        // ---------------------------------------------------------------
        modelBuilder.Entity<OrderItemDiscount>()
            .HasOne(d => d.OrderItem)
            .WithMany(oi => oi.ItemDiscounts)
            .HasForeignKey(d => d.OrderItemID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<OrderItemDiscount>()
            .HasOne(d => d.Discount)
            .WithMany()
            .HasForeignKey(d => d.DiscountID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<OrderItemDiscount>()
            .HasOne(d => d.AppliedByStaff)
            .WithMany()
            .HasForeignKey(d => d.AppliedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<OrderItemDiscount>()
            .Property(d => d.AmountApplied)
            .HasColumnType("decimal(10,2)");

        // ---------------------------------------------------------------
        // CashierShift / CashMovement
        // ---------------------------------------------------------------
        modelBuilder.Entity<CashierShift>().HasKey(cs => cs.ShiftID);

        modelBuilder.Entity<CashierShift>()
            .HasOne(cs => cs.Staff)
            .WithMany()
            .HasForeignKey(cs => cs.StaffID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CashierShift>()
            .HasOne(cs => cs.ClosedByStaff)
            .WithMany()
            .HasForeignKey(cs => cs.ClosedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        // One open shift per cashier. 0 = ShiftStatus.Open.
        modelBuilder.Entity<CashierShift>()
            .HasIndex(cs => cs.StaffID)
            .IsUnique()
            .HasFilter("[Status] = 0");

        modelBuilder.Entity<CashierShift>()
            .Property(cs => cs.OpeningCash).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<CashierShift>()
            .Property(cs => cs.ClosingCash).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<CashierShift>()
            .Property(cs => cs.ExpectedCash).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<CashierShift>()
            .Property(cs => cs.CashDifference).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<CashierShift>()
            .Property(cs => cs.DifferenceReason).HasMaxLength(500);

        modelBuilder.Entity<Payment>()
            .HasOne(p => p.Shift)
            .WithMany(s => s.Payments)
            .HasForeignKey(p => p.ShiftID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CashMovement>()
            .HasOne(cm => cm.Shift)
            .WithMany(cs => cs.CashMovements)
            .HasForeignKey(cm => cm.ShiftID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CashMovement>()
            .HasOne(cm => cm.RecordedByStaff)
            .WithMany()
            .HasForeignKey(cm => cm.RecordedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CashMovement>()
            .Property(cm => cm.Amount).HasColumnType("decimal(10,2)");

        // ---------------------------------------------------------------
        // Work time
        // ---------------------------------------------------------------
        modelBuilder.Entity<WorkSession>(w =>
        {
            w.ToTable(t => t.HasCheckConstraint(
                "CK_WorkSessions_ClockOut", "[ClockOutAt] IS NULL OR [ClockOutAt] >= [ClockInAt]"));
            w.HasKey(x => x.WorkSessionID);
            w.Property(x => x.Note).HasMaxLength(WorkSession.NoteMaxLength);

            w.HasOne(x => x.Staff).WithMany()
                .HasForeignKey(x => x.StaffID).OnDelete(DeleteBehavior.Restrict);
            w.HasOne(x => x.ClosedByStaff).WithMany()
                .HasForeignKey(x => x.ClosedByStaffID).OnDelete(DeleteBehavior.Restrict);
            w.HasOne(x => x.AdminChangedByStaff).WithMany()
                .HasForeignKey(x => x.AdminChangedByStaffID).OnDelete(DeleteBehavior.Restrict);

            // One open session per person.
            w.HasIndex(x => x.StaffID, "UX_WorkSessions_StaffID_Open")
                .IsUnique()
                .HasFilter("[ClockOutAt] IS NULL");
            w.HasIndex(x => new { x.StaffID, x.ClockInAt });
            w.HasIndex(x => x.ClockInAt);
        });

        // ---------------------------------------------------------------
        // Expense Management
        // ---------------------------------------------------------------
        modelBuilder.Entity<ExpenseCategory>().HasKey(ec => ec.ExpenseCategoryID);

        modelBuilder.Entity<ExpenseCategory>().HasData(
            new ExpenseCategory { ExpenseCategoryID = 1, Name = "Utilities",   Description = "Electricity, water, internet bills", IsActive = true },
            new ExpenseCategory { ExpenseCategoryID = 2, Name = "Supplies",    Description = "Kitchen and cleaning supplies",      IsActive = true },
            new ExpenseCategory { ExpenseCategoryID = 3, Name = "Maintenance", Description = "Equipment and building repairs",     IsActive = true },
            new ExpenseCategory { ExpenseCategoryID = 4, Name = "Staff",       Description = "Wages, overtime, staff meals",       IsActive = true },
            new ExpenseCategory { ExpenseCategoryID = 5, Name = "Marketing",   Description = "Advertising and promotions",         IsActive = true },
            new ExpenseCategory { ExpenseCategoryID = 6, Name = "Other",       Description = "Miscellaneous expenses",             IsActive = true });

        modelBuilder.Entity<Expense>()
            .HasOne(e => e.ExpenseCategory)
            .WithMany(ec => ec.Expenses)
            .HasForeignKey(e => e.ExpenseCategoryID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Expense>()
            .HasOne(e => e.CreatedByStaff)
            .WithMany()
            .HasForeignKey(e => e.CreatedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Expense>()
            .HasOne(e => e.VoidedByStaff)
            .WithMany()
            .HasForeignKey(e => e.VoidedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Expense>()
            .Property(e => e.Amount)
            .HasColumnType("decimal(10,2)");

        // ---------------------------------------------------------------
        // RestaurantSettings — single row with Id = 1. The Id is a fixed
        // business value, so it must not be an IDENTITY column.
        // ---------------------------------------------------------------
        modelBuilder.Entity<RestaurantSettings>(e =>
        {
            e.ToTable("RestaurantSettings");
            e.HasKey(s => s.Id);
            e.Property(s => s.Id).ValueGeneratedNever();
            e.Property(s => s.RestaurantName).IsRequired().HasMaxLength(100);
            e.Property(s => s.ReceiptFormat).IsRequired().HasMaxLength(20);
            e.Property(s => s.KotFormat).IsRequired().HasMaxLength(20);
            e.Property(s => s.KitchenPrinterName).HasMaxLength(260);
            e.Property(s => s.BarPrinterName).HasMaxLength(260);
            e.Property(s => s.ReceiptPrinterName).HasMaxLength(260);
            e.HasOne<Staff>()
                .WithMany()
                .HasForeignKey(s => s.UpdatedByStaffID)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasData(new RestaurantSettings
            {
                Id = 1,
                KitchenMode = KitchenMode.Display,
                AutoPrintKot = false,
                AutoPrintReceipt = false,
                RestaurantName = "My Restaurant",
                ReceiptFormat = "Thermal80mm",
                KotFormat = "Thermal80mm",
                PrintFromServer = false,
                UpdatedAt = null,
                UpdatedByStaffID = null
            });
        });

        // ---------------------------------------------------------------
        // Suppliers: bounded text, one supplier per name.
        // ---------------------------------------------------------------
        modelBuilder.Entity<Supplier>(e =>
        {
            e.Property(s => s.Name).IsRequired().HasMaxLength(Supplier.NameMaxLength);
            e.Property(s => s.ContactPerson).HasMaxLength(Supplier.ContactMaxLength);
            e.Property(s => s.Phone).HasMaxLength(Supplier.PhoneMaxLength);
            e.Property(s => s.Email).HasMaxLength(Supplier.EmailMaxLength);
            e.Property(s => s.Address).HasMaxLength(Supplier.AddressMaxLength);
            e.Property(s => s.Notes).HasMaxLength(Supplier.NotesMaxLength);
            e.HasIndex(s => s.Name).IsUnique();
        });
        modelBuilder.Entity<GRN>().Property(g => g.SupplierName).HasMaxLength(Supplier.NameMaxLength);

        // ---------------------------------------------------------------
        // PrintJobs — the server print queue. Restrict (not cascade): tickets and
        // payments are never deleted by the application.
        // ---------------------------------------------------------------
        modelBuilder.Entity<PrintJob>(e =>
        {
            e.Property(j => j.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(j => j.Target).HasConversion<string>().HasMaxLength(20);
            e.Property(j => j.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(j => j.LastError).HasMaxLength(PrintJob.ErrorMaxLength);

            e.HasOne(j => j.KitchenTicket).WithMany()
                .HasForeignKey(j => j.KOTID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(j => j.Payment).WithMany()
                .HasForeignKey(j => j.PaymentID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(j => j.OrderItem).WithMany()
                .HasForeignKey(j => j.OrderItemID).OnDelete(DeleteBehavior.Restrict);

            // One automatic job per ticket (and per cancel slip) and per payment, and one void
            // slip per voided item on a ticket. Reprints are not limited.
            e.HasIndex(j => new { j.Type, j.KOTID }).IsUnique()
                .HasFilter("[KOTID] IS NOT NULL AND [IsReprint] = 0 AND [OrderItemID] IS NULL");
            // OrderItemID first, so it also serves the foreign key and the KOTID index stays.
            e.HasIndex(j => new { j.OrderItemID, j.KOTID }).IsUnique()
                .HasFilter("[OrderItemID] IS NOT NULL AND [IsReprint] = 0");
            e.HasIndex(j => new { j.Type, j.PaymentID }).IsUnique()
                .HasFilter("[PaymentID] IS NOT NULL AND [IsReprint] = 0");
            e.HasIndex(j => j.Status);
            e.HasIndex(j => j.CreatedAt);
        });

        // Seed a default zero-rate so the system works immediately
        // even before an admin configures a real tax rate.
        modelBuilder.Entity<TaxSetting>().HasData(new TaxSetting
        {
            TaxSettingID = 1,
            Name = "Default (No Tax)",
            Rate = 0.00m,
            IsActive = true,
            EffectiveFrom = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            CreatedByStaffID = 1 // seeded Admin user
        });


        // ---------------------------------------------------------------
        // Multi-path cascade fixes — SQL Server blocks any table that has
        // two separate cascade routes leading to the same parent table.
        // Every FK that creates a second path gets Restrict here.
        // ---------------------------------------------------------------

        // OrderDiscounts touches both Orders and Staff directly
        modelBuilder.Entity<OrderDiscount>()
            .HasOne(od => od.Order)
            .WithMany()
            .HasForeignKey(od => od.OrderID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<OrderDiscount>()
            .HasOne(od => od.Discount)
            .WithMany(d => d.OrderDiscounts)
            .HasForeignKey(od => od.DiscountID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<OrderDiscount>()
            .HasOne(od => od.AppliedByStaff)
            .WithMany()
            .HasForeignKey(od => od.AppliedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        // OrderItems touches Orders (cascade) and Staff (via VoidedByStaff)
        modelBuilder.Entity<OrderItem>()
            .HasOne(oi => oi.Order)
            .WithMany(o => o.OrderItems)
            .HasForeignKey(oi => oi.OrderID)
            .OnDelete(DeleteBehavior.Restrict);

        // KitchenTicketItems touches KitchenTickets→Orders and OrderItems→Orders
        modelBuilder.Entity<KitchenTicketItem>()
            .HasOne(kti => kti.KitchenTicket)
            .WithMany(kt => kt.Items)
            .HasForeignKey(kti => kti.KOTID)
            .OnDelete(DeleteBehavior.Restrict);

        // Payments touches Orders and Staff twice (Processed + Collected)
        modelBuilder.Entity<Payment>()
            .HasOne(p => p.Order)
            .WithMany(o => o.Payments)
            .HasForeignKey(p => p.OrderID)
            .OnDelete(DeleteBehavior.Restrict);

        // Refunds touches Payments→Orders and Staff
        modelBuilder.Entity<Refund>()
            .HasOne(r => r.Payment)
            .WithMany()
            .HasForeignKey(r => r.PaymentID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Refund>()
            .HasOne(r => r.Shift)
            .WithMany(s => s.Refunds)
            .HasForeignKey(r => r.ShiftID)
            .OnDelete(DeleteBehavior.Restrict);

        // AuditLogs touches Orders and Staff
        modelBuilder.Entity<AuditLog>()
            .HasOne(a => a.Order)
            .WithMany(o => o.AuditLogs)
            .HasForeignKey(a => a.OrderID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<AuditLog>()
            .HasOne(a => a.Staff)
            .WithMany(s => s.AuditLogs)
            .HasForeignKey(a => a.StaffID)
            .OnDelete(DeleteBehavior.Restrict);

        // OrderItemModifiers touches OrderItems→Orders and Modifiers
        modelBuilder.Entity<OrderItemModifier>()
            .HasOne(oim => oim.OrderItem)
            .WithMany(oi => oi.Modifiers)
            .HasForeignKey(oim => oim.OrderItemID)
            .OnDelete(DeleteBehavior.Restrict);

        // ---------------------------------------------------------------
        // Inventory cascade path fixes — SQL Server blocks multiple
        // cascade paths to the same table. These child tables have two
        // parent FKs so we restrict both and handle cleanup in code.
        // ---------------------------------------------------------------
        modelBuilder.Entity<GRNItem>()
            .HasOne(gi => gi.GRN)
            .WithMany(g => g.Items)
            .HasForeignKey(gi => gi.GRNID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<GRNItem>()
            .HasOne(gi => gi.Item)
            .WithMany(i => i.GRNItems)
            .HasForeignKey(gi => gi.ItemID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<StockIssueItem>()
            .HasOne(si => si.StockIssue)
            .WithMany(s => s.Items)
            .HasForeignKey(si => si.StockIssueID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<StockIssueItem>()
            .HasOne(si => si.Item)
            .WithMany(i => i.StockIssueItems)
            .HasForeignKey(si => si.ItemID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<StockAdjustment>()
            .HasOne(sa => sa.Item)
            .WithMany(i => i.StockAdjustments)
            .HasForeignKey(sa => sa.ItemID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<StockAdjustment>()
            .HasOne(sa => sa.AdjustedByStaff)
            .WithMany()
            .HasForeignKey(sa => sa.AdjustedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<GRN>()
            .HasOne(g => g.ReceivedByStaff)
            .WithMany(s => s.GRNsReceived)
            .HasForeignKey(g => g.ReceivedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<StockIssue>()
            .HasOne(si => si.IssuedByStaff)
            .WithMany(s => s.StockIssuesCreated)
            .HasForeignKey(si => si.IssuedByStaffID)
            .OnDelete(DeleteBehavior.Restrict);

        // Tables, customers and menu items that have history must not be deletable
        // through a cascade; the services reject those deletes with a business error.
        modelBuilder.Entity<DineInOrder>()
            .HasOne(o => o.Table)
            .WithMany(t => t.DineInOrders)
            .HasForeignKey(o => o.TableID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Reservation>()
            .HasOne(r => r.Table)
            .WithMany(t => t.Reservations)
            .HasForeignKey(r => r.TableID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Reservation>()
            .HasOne(r => r.Customer)
            .WithMany(c => c.Reservations)
            .HasForeignKey(r => r.CustomerID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<OrderItem>()
            .HasOne(oi => oi.MenuItem)
            .WithMany(mi => mi.OrderItems)
            .HasForeignKey(oi => oi.MenuItemID)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<MenuItem>()
            .HasOne(mi => mi.Category)
            .WithMany(c => c.MenuItems)
            .HasForeignKey(mi => mi.CategoryID)
            .OnDelete(DeleteBehavior.Restrict);

        // ---------------------------------------------------------------
        // Seed data — Roles and Staff with real bcrypt hashed passwords.
        // These are development/test accounts only.
        // ---------------------------------------------------------------
        modelBuilder.Entity<Role>().HasData(
            new Role { RoleID = 1, RoleName = "Admin" },
            new Role { RoleID = 2, RoleName = "Cashier" },
            new Role { RoleID = 3, RoleName = "Waiter" },
            new Role { RoleID = 4, RoleName = "Kitchen Staff" },
            new Role { RoleID = 5, RoleName = "Storekeeper" }
        );

        modelBuilder.Entity<Staff>().HasData(
            new Staff
            {
                StaffID = 1,
                Name = "Admin User",
                Username = "admin",
                PasswordHash = "$2a$12$Xx8qAELf3P4Ze2ISSV7Y3usp37gSCVsXASRKTYmoXdaKHLhnhbO96",
                IsActive = true,
                RoleID = 1
            },
            new Staff
            {
                StaffID = 2,
                Name = "Cashier User",
                Username = "cashier",
                PasswordHash = "$2a$12$eGaf3KtVv4f4v9ihDk96puHIZebxanU0xlYxMjNyVjzwT2WgqaV06",
                IsActive = true,
                RoleID = 2
            },
            new Staff
            {
                StaffID = 3,
                Name = "Waiter User",
                Username = "waiter",
                PasswordHash = "$2a$12$Nyj8pZkl9TEesu7hsoUWx.3h4r1nKyRcGYrh98X4SmltgWCYhH2iS",
                IsActive = true,
                RoleID = 3
            },
            new Staff
            {
                StaffID = 4,
                Name = "Kitchen User",
                Username = "kitchen",
                PasswordHash = "$2a$12$PCTKqFHejeqmAWtz.XNxV.H.D2o./Ho4HAugvbi9xduQuMiX/dtWa",
                IsActive = true,
                RoleID = 4
            }
        );

        modelBuilder.Entity<MenuCategory>().HasData(
            new MenuCategory { CategoryID = 1, Name = "Starters" },
            new MenuCategory { CategoryID = 2, Name = "Mains" },
            new MenuCategory { CategoryID = 3, Name = "Beverages" }
        );

        modelBuilder.Entity<MenuItem>().HasData(
            new MenuItem
            {
                MenuItemID = 1,
                CategoryID = 2,
                Name = "Chicken Fried Rice",
                Price = 850.00m,
                Station = Station.Kitchen,
                IsAvailable = true
            },
            new MenuItem
            {
                MenuItemID = 2,
                CategoryID = 2,
                Name = "Grilled Fish",
                Price = 1200.00m,
                Station = Station.Kitchen,
                IsAvailable = true
            },
            new MenuItem
            {
                MenuItemID = 3,
                CategoryID = 3,
                Name = "Iced Tea",
                Price = 350.00m,
                Station = Station.Bar,
                IsAvailable = false
            }
        );

        modelBuilder.Entity<RestaurantTable>().HasData(
            new RestaurantTable { TableID = 1, TableNumber = "T1", Section = "Main Hall", Status = TableStatus.Available },
            new RestaurantTable { TableID = 2, TableNumber = "T2", Section = "Main Hall", Status = TableStatus.Available },
            new RestaurantTable { TableID = 3, TableNumber = "T3", Section = "Outdoor", Status = TableStatus.Available }
        );
    }
}