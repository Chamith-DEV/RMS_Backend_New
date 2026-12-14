namespace RMS.Application.Services;

// The single catalogue of audit action codes. The filter dropdown (GET /api/audit-logs/actions)
// and the friendly labels come from here, so they cannot drift from what is written.
public static class AuditActions
{
    public const string ModuleStaff = "Staff";
    public const string ModuleAuth = "Auth";
    public const string ModuleOrders = "Orders";
    public const string ModulePayments = "Payments";
    public const string ModuleShifts = "Shifts";
    public const string ModuleExpenses = "Expenses";
    public const string ModuleStock = "Stock";
    public const string ModuleConfig = "Config";
    public const string ModuleWorkTime = "WorkTime";

    // Staff / security
    public const string StaffCreated = "STAFF_CREATED";
    public const string StaffUpdated = "STAFF_UPDATED";
    public const string StaffRoleChanged = "STAFF_ROLE_CHANGED";
    public const string StaffActivated = "STAFF_ACTIVATED";
    public const string StaffDeactivated = "STAFF_DEACTIVATED";
    public const string StaffPasswordReset = "STAFF_PASSWORD_RESET";
    public const string PasswordChanged = "PASSWORD_CHANGED";
    public const string LoginFailedRepeated = "LOGIN_FAILED_REPEATED";   // only written when LoginLockout:Enabled=false
    public const string AccountLocked = "ACCOUNT_LOCKED";
    public const string AccountUnlocked = "ACCOUNT_UNLOCKED";

    // Suppliers
    public const string SupplierCreated = "SUPPLIER_CREATED";
    public const string SupplierUpdated = "SUPPLIER_UPDATED";
    public const string SupplierDeactivated = "SUPPLIER_DEACTIVATED";
    public const string SupplierActivated = "SUPPLIER_ACTIVATED";

    // Orders and money
    public const string OrderCancelled = "ORDER_CANCELLED";
    public const string OrderItemVoided = "ORDER_ITEM_VOIDED";
    public const string OrderCustomerChanged = "ORDER_CUSTOMER_CHANGED";
    public const string PaymentTaken = "PAYMENT_TAKEN";
    public const string PaymentPartial = "PAYMENT_PARTIAL";
    public const string RefundCreated = "REFUND_CREATED";
    public const string DiscountApplied = "DISCOUNT_APPLIED";
    public const string DiscountRemoved = "DISCOUNT_REMOVED";
    public const string ShiftOpened = "SHIFT_OPENED";
    public const string ShiftClosed = "SHIFT_CLOSED";
    public const string CashMovementIn = "CASH_MOVEMENT_IN";
    public const string CashMovementOut = "CASH_MOVEMENT_OUT";
    public const string ExpenseCreated = "EXPENSE_CREATED";
    public const string ExpenseUpdated = "EXPENSE_UPDATED";
    public const string ExpenseVoided = "EXPENSE_VOIDED";

    // Stock
    public const string StockAdjusted = "STOCK_ADJUSTED";
    public const string GrnReversed = "GRN_REVERSED";

    // Reservations
    public const string ReservationBlockOverridden = "RESERVATION_BLOCK_OVERRIDDEN";
    public const string ReservationAutoNoShow = "RESERVATION_AUTO_NO_SHOW";

    // Work time
    public const string WorkClockIn = "WORK_CLOCK_IN";
    public const string WorkClockOut = "WORK_CLOCK_OUT";
    public const string WorkAdminClosed = "WORK_ADMIN_CLOSED";
    public const string WorkAdminCorrected = "WORK_ADMIN_CORRECTED";

    // Configuration
    public const string TaxRateChanged = "TAX_RATE_CHANGED";
    public const string SettingsChanged = "SETTINGS_CHANGED";
    public const string DiscountDefCreated = "DISCOUNT_DEF_CREATED";
    public const string DiscountDefUpdated = "DISCOUNT_DEF_UPDATED";
    public const string DiscountDefActivated = "DISCOUNT_DEF_ACTIVATED";
    public const string DiscountDefDeactivated = "DISCOUNT_DEF_DEACTIVATED";
    public const string DiscountDefDeleted = "DISCOUNT_DEF_DELETED";
    public const string MenuItemCreated = "MENU_ITEM_CREATED";
    public const string MenuItemPriceChanged = "MENU_ITEM_PRICE_CHANGED";
    public const string MenuItemAvailabilityChanged = "MENU_ITEM_AVAILABILITY_CHANGED";
    public const string MenuItemDeleted = "MENU_ITEM_DELETED";
    public const string TableCreated = "TABLE_CREATED";
    public const string TableUpdated = "TABLE_UPDATED";
    public const string TableDeleted = "TABLE_DELETED";
    public const string CategoryCreated = "CATEGORY_CREATED";
    public const string CategoryUpdated = "CATEGORY_UPDATED";
    public const string CategoryDeleted = "CATEGORY_DELETED";

    public sealed record ActionInfo(string Code, string Label, string Module);

    public static readonly IReadOnlyList<ActionInfo> All = new List<ActionInfo>
    {
        new(StaffCreated, "Staff created", ModuleStaff),
        new(StaffUpdated, "Staff details changed", ModuleStaff),
        new(StaffRoleChanged, "Staff role changed", ModuleStaff),
        new(StaffActivated, "Staff activated", ModuleStaff),
        new(StaffDeactivated, "Staff deactivated", ModuleStaff),
        new(StaffPasswordReset, "Password reset by admin", ModuleStaff),
        new(PasswordChanged, "Password changed by user", ModuleAuth),
        new(LoginFailedRepeated, "Repeated failed sign-ins", ModuleAuth),
        new(AccountLocked, "Account locked (too many failed sign-ins)", ModuleAuth),
        new(AccountUnlocked, "Account unlocked by admin", ModuleAuth),

        new(OrderCancelled, "Order cancelled", ModuleOrders),
        new(OrderItemVoided, "Order item voided", ModuleOrders),
        new(OrderCustomerChanged, "Order customer changed", ModuleOrders),
        new(ReservationBlockOverridden, "Reserved table used by Admin override", ModuleOrders),
        new(ReservationAutoNoShow, "Reservation marked no-show (automatic)", ModuleOrders),
        new(PaymentTaken, "Payment taken", ModulePayments),
        new(PaymentPartial, "Partial payment taken", ModulePayments),
        new(RefundCreated, "Refund created", ModulePayments),
        new(DiscountApplied, "Discount applied", ModulePayments),
        new(DiscountRemoved, "Discount removed", ModulePayments),
        new(ShiftOpened, "Shift opened", ModuleShifts),
        new(ShiftClosed, "Shift closed", ModuleShifts),
        new(CashMovementIn, "Cash in", ModuleShifts),
        new(CashMovementOut, "Cash out", ModuleShifts),
        new(ExpenseCreated, "Expense created", ModuleExpenses),
        new(ExpenseUpdated, "Expense edited", ModuleExpenses),
        new(ExpenseVoided, "Expense voided", ModuleExpenses),

        new(StockAdjusted, "Stock adjusted", ModuleStock),
        new(GrnReversed, "Goods receipt reversed", ModuleStock),
        new(SupplierCreated, "Supplier created", ModuleStock),
        new(SupplierUpdated, "Supplier edited", ModuleStock),
        new(SupplierDeactivated, "Supplier deactivated", ModuleStock),
        new(SupplierActivated, "Supplier activated", ModuleStock),

        new(WorkClockIn, "Clocked in", ModuleWorkTime),
        new(WorkClockOut, "Clocked out", ModuleWorkTime),
        new(WorkAdminClosed, "Work session closed by Admin", ModuleWorkTime),
        new(WorkAdminCorrected, "Work session corrected by Admin", ModuleWorkTime),

        new(TaxRateChanged, "Tax rate changed", ModuleConfig),
        new(SettingsChanged, "Restaurant settings changed", ModuleConfig),
        new(DiscountDefCreated, "Discount created", ModuleConfig),
        new(DiscountDefUpdated, "Discount edited", ModuleConfig),
        new(DiscountDefActivated, "Discount activated", ModuleConfig),
        new(DiscountDefDeactivated, "Discount deactivated", ModuleConfig),
        new(DiscountDefDeleted, "Discount deleted", ModuleConfig),
        new(MenuItemCreated, "Menu item created", ModuleConfig),
        new(MenuItemPriceChanged, "Menu item price changed", ModuleConfig),
        new(MenuItemAvailabilityChanged, "Menu item availability changed", ModuleConfig),
        new(MenuItemDeleted, "Menu item deleted", ModuleConfig),
        new(TableCreated, "Table created", ModuleConfig),
        new(TableUpdated, "Table edited", ModuleConfig),
        new(TableDeleted, "Table deleted", ModuleConfig),
        new(CategoryCreated, "Category created", ModuleConfig),
        new(CategoryUpdated, "Category edited", ModuleConfig),
        new(CategoryDeleted, "Category deleted", ModuleConfig),
    };

    private static readonly Dictionary<string, ActionInfo> ByCode = All.ToDictionary(a => a.Code);

    public static ActionInfo? Find(string code) => ByCode.TryGetValue(code, out var a) ? a : null;
}
