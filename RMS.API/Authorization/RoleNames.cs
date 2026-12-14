namespace RMS.API.Authorization;

public static class RoleNames
{
    public const string Admin = "Admin";
    public const string Cashier = "Cashier";
    public const string Waiter = "Waiter";
    public const string KitchenStaff = "Kitchen Staff";
    public const string Storekeeper = "Storekeeper";

    public const string AdminOrCashier = "Admin,Cashier";
    public const string AdminCashierWaiter = "Admin,Cashier,Waiter";
    public const string AdminOrKitchenStaff = "Admin,Kitchen Staff";
    public const string AdminCashierKitchen = "Admin,Cashier,Kitchen Staff";
    public const string AdminOrStorekeeper = "Admin,Storekeeper";
}
