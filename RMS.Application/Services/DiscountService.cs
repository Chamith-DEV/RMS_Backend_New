using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class DiscountService : IDiscountService
{
    private readonly RMSDbContext _db;
    private readonly IBusinessClock _clock;
    private readonly IAuditService _audit;

    public DiscountService(RMSDbContext db, IBusinessClock clock, IAuditService audit)
    {
        _db = db;
        _clock = clock;
        _audit = audit;
    }

    public async Task<List<DiscountDto>> GetAllAsync()
    {
        var today = _clock.CurrentBusinessDate();
        var discounts = await WithItems().ToListAsync();
        return discounts.Select(d => MapToDto(d, today)).ToList();
    }

    public async Task<DiscountDto?> GetByIdAsync(int id)
    {
        var today = _clock.CurrentBusinessDate();
        var discount = await WithItems().FirstOrDefaultAsync(d => d.DiscountID == id);
        return discount == null ? null : MapToDto(discount, today);
    }

    private IQueryable<Discount> WithItems() =>
        _db.Discounts.Include(d => d.ScopedMenuItems).ThenInclude(s => s.MenuItem);

    // The chosen menu items, or null when one of them does not exist.
    private async Task<List<MenuItem>?> FindMenuItemsAsync(List<int> ids)
    {
        var wanted = ids.Distinct().ToList();
        var found = await _db.MenuItems.Where(m => wanted.Contains(m.MenuItemID)).ToListAsync();
        return found.Count == wanted.Count ? found : null;
    }

    private static ErrorDto UnknownMenuItem() =>
        Err("VALIDATION_ERROR", "One of the selected menu items no longer exists.");

    private static string ItemName(DiscountMenuItem s) => s.MenuItem?.Name ?? $"#{s.MenuItemID}";

    private static IEnumerable<DiscountMenuItem> ByName(Discount d) => d.ScopedMenuItems.OrderBy(ItemName);

    private static List<string> ItemNames(Discount d) => ByName(d).Select(ItemName).ToList();

    private const int MaxName = 100;
    private const int MaxBankName = 100;

    private static ErrorDto Err(string code, string message) => new() { Code = code, Message = message };
    private static ErrorDto NotFound() => Err("DISCOUNT_NOT_FOUND", "Discount not found.");

    // Shared by create and update. Existing checks and messages keep their text and order;
    // the new name / category-condition rules come first (name) and last (conditions).
    // Reads never validate, so old rows that break these rules still load.
    private static ErrorDto? Validate(
        string? name, string? categoryText, string? typeText, decimal value,
        DateOnly? validFrom, DateOnly? validTo, string? bankName, int? minQuantity,
        out string cleanName, out DiscountCategory category, out DiscountType type, out string? cleanBank)
    {
        cleanName = name?.Trim() ?? string.Empty;
        cleanBank = bankName?.Trim();
        category = default;
        type = default;

        if (cleanName.Length == 0)
            return Err("VALIDATION_ERROR", "Discount name is required.");
        if (cleanName.Length > MaxName)
            return Err("VALIDATION_ERROR", $"Discount name must be at most {MaxName} characters.");

        if (validFrom.HasValue && validTo.HasValue && validTo < validFrom)
            return Err("VALIDATION_ERROR", "Valid To date cannot be earlier than Valid From date.");

        if (!Enum.TryParse(categoryText, ignoreCase: true, out category) || !Enum.IsDefined(category))
            return Err("INVALID_DISCOUNT_CATEGORY",
                "Invalid discount category. Use Seasonal, BankCard, Quantity, or Manual.");

        if (!Enum.TryParse(typeText, ignoreCase: true, out type) || !Enum.IsDefined(type))
            return Err("INVALID_DISCOUNT_TYPE", "Invalid discount type. Use Percentage or FixedAmount.");

        if (value <= 0)
            return Err("VALIDATION_ERROR", "Discount value must be greater than zero.");

        if (type == DiscountType.Percentage && value > 100)
            return Err("VALIDATION_ERROR", "A percentage discount cannot exceed 100.");

        if (category == DiscountCategory.BankCard && string.IsNullOrWhiteSpace(cleanBank))
            return Err("VALIDATION_ERROR", "Bank name is required for a bank card discount.");
        if (cleanBank is { Length: > MaxBankName })
            return Err("VALIDATION_ERROR", $"Bank name must be at most {MaxBankName} characters.");

        if (category == DiscountCategory.Quantity && !(minQuantity > 0))
            return Err("VALIDATION_ERROR", "Minimum quantity must be greater than zero for a quantity discount.");

        return null;
    }

    public async Task<(DiscountDto? discount, ErrorDto? error)> CreateAsync(CreateDiscountDto dto)
    {
        var invalid = Validate(dto.Name, dto.DiscountCategory, dto.DiscountType, dto.Value,
            dto.ValidFrom, dto.ValidTo, dto.BankName, dto.MinQuantity,
            out var name, out var category, out var type, out var bankName);
        if (invalid != null) return (null, invalid);

        var items = await FindMenuItemsAsync(dto.MenuItemIDs ?? new());
        if (items == null) return (null, UnknownMenuItem());

        var discount = new Discount
        {
            ScopedMenuItems = items
                .Select(m => new DiscountMenuItem { MenuItemID = m.MenuItemID, MenuItem = m }).ToList(),
            Name = name,
            DiscountCategory = category,
            DiscountType = type,
            Value = dto.Value,
            ValidFrom = dto.ValidFrom,
            ValidTo = dto.ValidTo,
            BankName = bankName,
            MinQuantity = dto.MinQuantity,
            MinOrderAmount = dto.MinOrderAmount,
            IsActive = dto.IsActive
        };

        _db.Discounts.Add(discount);

        // The audit row needs the new DiscountID: save, record, save again, in one transaction.
        await using var tx = await _db.Database.BeginTransactionAsync();
        await _db.SaveChangesAsync();
        _audit.Record(new AuditEntry(AuditActions.DiscountDefCreated, "Discount", discount.DiscountID,
            $"Created discount {discount.Name} ({DescribeValue(discount)})")
        {
            Details = AuditEntry.D(("name", discount.Name), ("category", discount.DiscountCategory.ToString()),
                ("type", discount.DiscountType.ToString()), ("value", discount.Value),
                ("active", discount.IsActive), ("menuItems", ItemNames(discount)))
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return (MapToDto(discount, _clock.CurrentBusinessDate()), null);
    }

    private static string DescribeValue(Discount d) =>
        d.DiscountType == DiscountType.Percentage
            ? $"{AuditEntry.Money(d.Value)}%"
            : AuditEntry.Money(d.Value);

    public async Task<(DiscountDto? discount, ErrorDto? error)> UpdateAsync(int id, UpdateDiscountDto dto)
    {
        var discount = await WithItems().FirstOrDefaultAsync(d => d.DiscountID == id);
        if (discount == null)
            return (null, NotFound());

        var invalid = Validate(dto.Name, dto.DiscountCategory, dto.DiscountType, dto.Value,
            dto.ValidFrom, dto.ValidTo, dto.BankName, dto.MinQuantity,
            out var name, out var category, out var type, out var bankName);
        if (invalid != null) return (null, invalid);

        List<MenuItem>? items = null;
        if (dto.MenuItemIDs != null)
        {
            items = await FindMenuItemsAsync(dto.MenuItemIDs);
            if (items == null) return (null, UnknownMenuItem());
        }
        var itemsBefore = ItemNames(discount);

        var before = new
        {
            name = discount.Name, type = discount.DiscountType.ToString(), value = discount.Value,
            validFrom = discount.ValidFrom?.ToString("yyyy-MM-dd"), validTo = discount.ValidTo?.ToString("yyyy-MM-dd"),
            minQuantity = discount.MinQuantity, minOrderAmount = discount.MinOrderAmount
        };
        var wasActive = discount.IsActive;

        discount.Name = name;
        discount.DiscountCategory = category;
        discount.DiscountType = type;
        discount.Value = dto.Value;
        discount.ValidFrom = dto.ValidFrom;
        discount.ValidTo = dto.ValidTo;
        discount.BankName = bankName;
        discount.MinQuantity = dto.MinQuantity;
        discount.MinOrderAmount = dto.MinOrderAmount;
        discount.IsActive = dto.IsActive;

        if (items != null)
        {
            foreach (var gone in discount.ScopedMenuItems.Where(s => items.All(m => m.MenuItemID != s.MenuItemID)).ToList())
                discount.ScopedMenuItems.Remove(gone);
            foreach (var added in items.Where(m => discount.ScopedMenuItems.All(s => s.MenuItemID != m.MenuItemID)))
                discount.ScopedMenuItems.Add(new DiscountMenuItem
                    { DiscountID = id, MenuItemID = added.MenuItemID, MenuItem = added });
        }

        _audit.Record(new AuditEntry(AuditActions.DiscountDefUpdated, "Discount", id,
            $"Edited discount {discount.Name} ({DescribeValue(discount)})")
        {
            Details = AuditEntry.D(
                ("before", before),
                ("after", new
                {
                    name = discount.Name, type = discount.DiscountType.ToString(), value = discount.Value,
                    validFrom = discount.ValidFrom?.ToString("yyyy-MM-dd"), validTo = discount.ValidTo?.ToString("yyyy-MM-dd"),
                    minQuantity = discount.MinQuantity, minOrderAmount = discount.MinOrderAmount
                }),
                ("menuItems", new { before = itemsBefore, after = ItemNames(discount) }))
        });
        if (wasActive != discount.IsActive)
            _audit.Record(new AuditEntry(
                discount.IsActive ? AuditActions.DiscountDefActivated : AuditActions.DiscountDefDeactivated,
                "Discount", id,
                $"{(discount.IsActive ? "Activated" : "Deactivated")} discount {discount.Name}"));

        await _db.SaveChangesAsync();
        return (MapToDto(discount, _clock.CurrentBusinessDate()), null);
    }

    public async Task<(DiscountDto? discount, ErrorDto? error)> ToggleActiveAsync(int id)
    {
        var discount = await WithItems().FirstOrDefaultAsync(d => d.DiscountID == id);
        if (discount == null)
            return (null, NotFound());

        discount.IsActive = !discount.IsActive;
        _audit.Record(new AuditEntry(
            discount.IsActive ? AuditActions.DiscountDefActivated : AuditActions.DiscountDefDeactivated,
            "Discount", id,
            $"{(discount.IsActive ? "Activated" : "Deactivated")} discount {discount.Name}"));
        await _db.SaveChangesAsync();
        return (MapToDto(discount, _clock.CurrentBusinessDate()), null);
    }

    public async Task<(bool success, ErrorDto? error)> DeleteAsync(int id)
    {
        var discount = await _db.Discounts.FindAsync(id);
        if (discount == null)
            return (false, NotFound());

        var inOrderDiscount = await _db.OrderDiscounts.AnyAsync(od => od.DiscountID == id);
        if (inOrderDiscount)
            return (false, Err("DISCOUNT_IN_USE", "Cannot delete a discount that has been applied to orders."));

        var inItemDiscount = await _db.OrderItemDiscounts.AnyAsync(d => d.DiscountID == id);
        if (inItemDiscount)
            return (false, Err("DISCOUNT_IN_USE", "Cannot delete a discount that has been applied to order items."));

        _db.Discounts.Remove(discount);
        _audit.Record(new AuditEntry(AuditActions.DiscountDefDeleted, "Discount", id,
            $"Deleted discount {discount.Name} ({DescribeValue(discount)})"));
        await _db.SaveChangesAsync();
        return (true, null);
    }

    private static DiscountDto MapToDto(Discount d, DateOnly today) => new()
    {
        DiscountID = d.DiscountID,
        Name = d.Name,
        DiscountCategory = d.DiscountCategory.ToString(),
        DiscountType = d.DiscountType.ToString(),
        Value = d.Value,
        ValidFrom = d.ValidFrom,
        ValidTo = d.ValidTo,
        IsExpired = d.ValidTo.HasValue && d.ValidTo.Value < today,
        BankName = d.BankName,
        MinQuantity = d.MinQuantity,
        MinOrderAmount = d.MinOrderAmount,
        IsActive = d.IsActive,
        // The two lists are in the same order.
        MenuItemIDs = ByName(d).Select(s => s.MenuItemID).ToList(),
        MenuItemNames = ItemNames(d)
    };
}
