using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class MenuService : IMenuService
{
    private readonly RMSDbContext _db;
    private readonly IAuditService _audit;

    public MenuService(RMSDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    // ---------------------------------------------------------------
    // CATEGORIES
    // ---------------------------------------------------------------

    public async Task<List<MenuCategoryDto>> GetAllCategoriesAsync()
    {
        return await _db.MenuCategories
            .Include(c => c.MenuItems)
                .ThenInclude(mi => mi.AllowedModifiers)
                    .ThenInclude(mim => mim.Modifier)
            .Select(c => MapCategoryToDto(c))
            .ToListAsync();
    }

    public async Task<MenuCategoryDto?> GetCategoryByIdAsync(int id)
    {
        var category = await _db.MenuCategories
            .Include(c => c.MenuItems)
                .ThenInclude(mi => mi.AllowedModifiers)
                    .ThenInclude(mim => mim.Modifier)
            .FirstOrDefaultAsync(c => c.CategoryID == id);

        return category == null ? null : MapCategoryToDto(category);
    }

    public async Task<MenuCategoryDto> CreateCategoryAsync(CreateMenuCategoryDto dto)
    {
        var category = new MenuCategory
        {
            Name = dto.Name
        };

        _db.MenuCategories.Add(category);
        await _db.SaveChangesAsync();

        // Tier B: best effort, after the change is saved.
        await _audit.RecordBestEffortAsync(new AuditEntry(AuditActions.CategoryCreated, "MenuCategory",
            category.CategoryID, $"Created category {category.Name}"));

        return new MenuCategoryDto
        {
            CategoryID = category.CategoryID,
            Name = category.Name,
            MenuItems = new()
        };
    }

    public async Task<MenuCategoryDto?> UpdateCategoryAsync(int id, UpdateMenuCategoryDto dto)
    {
        var category = await _db.MenuCategories.FindAsync(id);
        if (category == null) return null;

        var oldCategoryName = category.Name;
        category.Name = dto.Name;
        await _db.SaveChangesAsync();

        await _audit.RecordBestEffortAsync(new AuditEntry(AuditActions.CategoryUpdated, "MenuCategory", id,
            $"Renamed category {oldCategoryName} to {category.Name}")
        {
            Details = AuditEntry.D(("name", new { before = oldCategoryName, after = category.Name }))
        });

        return new MenuCategoryDto
        {
            CategoryID = category.CategoryID,
            Name = category.Name,
            MenuItems = new()
        };
    }

    public const string InvalidStationMessage = StationParser.InvalidMessage;
    public const string CategoryHasItemsMessage =
        "Cannot delete a category that still has menu items.";
    public const string MenuItemHasHistoryMessage =
        "Cannot delete a menu item that has been ordered. Use toggle-availability to hide it instead.";
    public const string MenuItemInDiscountMessage =
        "Cannot delete a menu item that a discount is limited to. Remove it from the discount, " +
        "or hide the item instead.";

    // success false with a null error means the category was not found.
    public async Task<(bool success, string? error)> DeleteCategoryAsync(int id)
    {
        var category = await _db.MenuCategories.FindAsync(id);
        if (category == null) return (false, null);

        if (await _db.MenuItems.AnyAsync(mi => mi.CategoryID == id))
            return (false, CategoryHasItemsMessage);

        _db.MenuCategories.Remove(category);
        await _db.SaveChangesAsync();
        await _audit.RecordBestEffortAsync(new AuditEntry(AuditActions.CategoryDeleted, "MenuCategory", id,
            $"Deleted category {category.Name}"));
        return (true, null);
    }

    // ---------------------------------------------------------------
    // MENU ITEMS
    // ---------------------------------------------------------------

    public async Task<List<MenuItemDto>> GetAllMenuItemsAsync()
    {
        return await _db.MenuItems
            .Include(mi => mi.Category)
            .Include(mi => mi.AllowedModifiers)
                .ThenInclude(mim => mim.Modifier)
            .Select(mi => MapMenuItemToDto(mi))
            .ToListAsync();
    }

    public async Task<List<MenuItemDto>> GetAvailableMenuItemsAsync()
    {
        return await _db.MenuItems
            .Include(mi => mi.Category)
            .Include(mi => mi.AllowedModifiers)
                .ThenInclude(mim => mim.Modifier)
            .Where(mi => mi.IsAvailable)
            .Select(mi => MapMenuItemToDto(mi))
            .ToListAsync();
    }

    public async Task<MenuItemDto?> GetMenuItemByIdAsync(int id)
    {
        var item = await _db.MenuItems
            .Include(mi => mi.Category)
            .Include(mi => mi.AllowedModifiers)
                .ThenInclude(mim => mim.Modifier)
            .FirstOrDefaultAsync(mi => mi.MenuItemID == id);

        return item == null ? null : MapMenuItemToDto(item);
    }



    private static string? ValidateNameAndPrice(string? name, decimal price, string priceLabel)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Name is required.";
        if (price < 0)
            return $"{priceLabel} cannot be negative.";
        return null;
    }

    public async Task<(MenuItemDto? item, string? error)> CreateMenuItemAsync(CreateMenuItemDto dto)
    {
        var inputError = ValidateNameAndPrice(dto.Name, dto.Price, "Price");
        if (inputError != null)
            return (null, inputError);

        if (!StationParser.TryParse(dto.Station, out var station))
            return (null, StationParser.InvalidMessage);

        var item = new MenuItem
        {
            CategoryID = dto.CategoryID,
            Name = dto.Name,
            Description = dto.Description,
            Price = dto.Price,
            Station = station,
            IsAvailable = dto.IsAvailable
        };

        _db.MenuItems.Add(item);

        // The audit row needs the new MenuItemID: save, record, save again, in one transaction.
        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            await _db.SaveChangesAsync();
            _audit.Record(new AuditEntry(AuditActions.MenuItemCreated, "MenuItem", item.MenuItemID,
                $"Created menu item {item.Name} at {AuditEntry.Money(item.Price)}")
            {
                Details = AuditEntry.D(("name", item.Name), ("price", item.Price),
                    ("available", item.IsAvailable), ("categoryId", item.CategoryID))
            });
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        }

        // Reload with category for the response
        return (await GetMenuItemByIdAsync(item.MenuItemID), null);
    }

    public async Task<(MenuItemDto? item, string? error)> UpdateMenuItemAsync(int id, UpdateMenuItemDto dto)
    {
        var item = await _db.MenuItems.FindAsync(id);
        if (item == null) return (null, null);

        var inputError = ValidateNameAndPrice(dto.Name, dto.Price, "Price");
        if (inputError != null)
            return (null, inputError);

        if (!StationParser.TryParse(dto.Station, out var station))
            return (null, StationParser.InvalidMessage);

        var oldPrice = item.Price;
        var wasAvailable = item.IsAvailable;

        item.CategoryID = dto.CategoryID;
        item.Name = dto.Name;
        item.Description = dto.Description;
        item.Price = dto.Price;
        item.Station = station;
        item.IsAvailable = dto.IsAvailable;

        if (oldPrice != item.Price)
            _audit.Record(new AuditEntry(AuditActions.MenuItemPriceChanged, "MenuItem", id,
                $"Price of {item.Name} changed from {AuditEntry.Money(oldPrice)} to {AuditEntry.Money(item.Price)}")
            {
                Details = AuditEntry.D(("price", new { before = oldPrice, after = item.Price }))
            });
        if (wasAvailable != item.IsAvailable)
            _audit.Record(new AuditEntry(AuditActions.MenuItemAvailabilityChanged, "MenuItem", id,
                $"{item.Name} marked {(item.IsAvailable ? "available" : "unavailable")}")
            {
                Details = AuditEntry.D(("available", new { before = wasAvailable, after = item.IsAvailable }))
            });

        await _db.SaveChangesAsync();
        return (await GetMenuItemByIdAsync(id), null);
    }

    // success false with a null error means the menu item was not found.
    public async Task<(bool success, string? error)> DeleteMenuItemAsync(int id)
    {
        var item = await _db.MenuItems.FindAsync(id);
        if (item == null) return (false, null);

        if (await _db.OrderItems.AnyAsync(oi => oi.MenuItemID == id))
            return (false, MenuItemHasHistoryMessage);

        // Deleting it would shrink the restriction, and an empty one means every item.
        if (await _db.DiscountMenuItems.AnyAsync(d => d.MenuItemID == id))
            return (false, MenuItemInDiscountMessage);

        _db.MenuItems.Remove(item);
        _audit.Record(new AuditEntry(AuditActions.MenuItemDeleted, "MenuItem", id,
            $"Deleted menu item {item.Name} ({AuditEntry.Money(item.Price)})"));
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<bool> ToggleAvailabilityAsync(int id)
    {
        var item = await _db.MenuItems.FindAsync(id);
        if (item == null) return false;

        // Flips true→false or false→true
        item.IsAvailable = !item.IsAvailable;
        _audit.Record(new AuditEntry(AuditActions.MenuItemAvailabilityChanged, "MenuItem", id,
            $"{item.Name} marked {(item.IsAvailable ? "available" : "unavailable")}")
        {
            Details = AuditEntry.D(("available", new { before = !item.IsAvailable, after = item.IsAvailable }))
        });
        await _db.SaveChangesAsync();
        return true;
    }

    // ---------------------------------------------------------------
    // MODIFIERS
    // ---------------------------------------------------------------

    public async Task<List<ModifierDto>> GetAllModifiersAsync()
    {
        return await _db.Modifiers
            .Select(m => new ModifierDto
            {
                ModifierID = m.ModifierID,
                Name = m.Name,
                ExtraPrice = m.ExtraPrice,
                Station = m.Station.ToString()
            })
            .ToListAsync();
    }

    public async Task<(ModifierDto? modifier, string? error)> CreateModifierAsync(CreateModifierDto dto)
    {
        var inputError = ValidateNameAndPrice(dto.Name, dto.ExtraPrice, "Extra price");
        if (inputError != null)
            return (null, inputError);

        if (!StationParser.TryParse(dto.Station, out var station))
            return (null, StationParser.InvalidMessage);

        var modifier = new Modifier
        {
            Name = dto.Name,
            ExtraPrice = dto.ExtraPrice,
            Station = station
        };

        _db.Modifiers.Add(modifier);
        await _db.SaveChangesAsync();

        return (new ModifierDto
        {
            ModifierID = modifier.ModifierID,
            Name = modifier.Name,
            ExtraPrice = modifier.ExtraPrice,
            Station = modifier.Station.ToString()
        }, null);
    }

    public async Task<(ModifierDto? modifier, string? error)> UpdateModifierAsync(int id, UpdateModifierDto dto)
    {
        var modifier = await _db.Modifiers.FindAsync(id);
        if (modifier == null) return (null, null);

        var inputError = ValidateNameAndPrice(dto.Name, dto.ExtraPrice, "Extra price");
        if (inputError != null)
            return (null, inputError);

        if (!StationParser.TryParse(dto.Station, out var station))
            return (null, StationParser.InvalidMessage);

        modifier.Name = dto.Name;
        modifier.ExtraPrice = dto.ExtraPrice;
        modifier.Station = station;

        await _db.SaveChangesAsync();

        return (new ModifierDto
        {
            ModifierID = modifier.ModifierID,
            Name = modifier.Name,
            ExtraPrice = modifier.ExtraPrice,
            Station = modifier.Station.ToString()
        }, null);
    }

    public async Task<bool> DeleteModifierAsync(int id)
    {
        var modifier = await _db.Modifiers.FindAsync(id);
        if (modifier == null) return false;

        _db.Modifiers.Remove(modifier);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> AddModifierToMenuItemAsync(int menuItemId, int modifierId)
    {
        // Check it doesn't already exist
        var exists = await _db.MenuItemModifiers
            .AnyAsync(m => m.MenuItemID == menuItemId && m.ModifierID == modifierId);
        if (exists) return false;

        _db.MenuItemModifiers.Add(new MenuItemModifier
        {
            MenuItemID = menuItemId,
            ModifierID = modifierId
        });

        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> RemoveModifierFromMenuItemAsync(int menuItemId, int modifierId)
    {
        var link = await _db.MenuItemModifiers
            .FirstOrDefaultAsync(m => m.MenuItemID == menuItemId && m.ModifierID == modifierId);
        if (link == null) return false;

        _db.MenuItemModifiers.Remove(link);
        await _db.SaveChangesAsync();
        return true;
    }

    // ---------------------------------------------------------------
    // MAPPING HELPERS — keeps Select() calls readable above
    // ---------------------------------------------------------------

    private static MenuCategoryDto MapCategoryToDto(MenuCategory c) => new()
    {
        CategoryID = c.CategoryID,
        Name = c.Name,
        MenuItems = c.MenuItems.Select(mi => MapMenuItemToDto(mi)).ToList()
    };

    private static MenuItemDto MapMenuItemToDto(MenuItem mi) => new()
    {
        MenuItemID = mi.MenuItemID,
        CategoryID = mi.CategoryID,
        CategoryName = mi.Category?.Name ?? string.Empty,
        Name = mi.Name,
        Description = mi.Description,
        Price = mi.Price,
        Station = mi.Station.ToString(),
        IsAvailable = mi.IsAvailable,
        AllowedModifiers = mi.AllowedModifiers
            .Select(mim => new ModifierDto
            {
                ModifierID = mim.Modifier.ModifierID,
                Name = mim.Modifier.Name,
                ExtraPrice = mim.Modifier.ExtraPrice,
                Station = mim.Modifier.Station.ToString()
            }).ToList()
    };
}