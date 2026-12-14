using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

public interface IMenuService
{
    // Categories
    Task<List<MenuCategoryDto>> GetAllCategoriesAsync();
    Task<MenuCategoryDto?> GetCategoryByIdAsync(int id);
    Task<MenuCategoryDto> CreateCategoryAsync(CreateMenuCategoryDto dto);
    Task<MenuCategoryDto?> UpdateCategoryAsync(int id, UpdateMenuCategoryDto dto);
    Task<(bool success, string? error)> DeleteCategoryAsync(int id);

    // Menu Items
    Task<List<MenuItemDto>> GetAllMenuItemsAsync();
    Task<List<MenuItemDto>> GetAvailableMenuItemsAsync();
    Task<MenuItemDto?> GetMenuItemByIdAsync(int id);
    Task<(MenuItemDto? item, string? error)> CreateMenuItemAsync(CreateMenuItemDto dto);
    Task<(MenuItemDto? item, string? error)> UpdateMenuItemAsync(int id, UpdateMenuItemDto dto);
    Task<(bool success, string? error)> DeleteMenuItemAsync(int id);
    Task<bool> ToggleAvailabilityAsync(int id);

    // Modifiers
    Task<List<ModifierDto>> GetAllModifiersAsync();
    Task<(ModifierDto? modifier, string? error)> CreateModifierAsync(CreateModifierDto dto);
    Task<(ModifierDto? modifier, string? error)> UpdateModifierAsync(int id, UpdateModifierDto dto);
    Task<bool> DeleteModifierAsync(int id);
    Task<bool> AddModifierToMenuItemAsync(int menuItemId, int modifierId);
    Task<bool> RemoveModifierFromMenuItemAsync(int menuItemId, int modifierId);
}