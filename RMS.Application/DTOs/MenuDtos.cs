namespace RMS.Application.DTOs;

// ---------------------------------------------------------------
// What the API returns — clean, no raw entity collections,
// station as a readable string not an integer enum value.
// ---------------------------------------------------------------

public class MenuCategoryDto
{
    public int CategoryID { get; set; }
    public string Name { get; set; } = string.Empty;
    public List<MenuItemDto> MenuItems { get; set; } = new();
}

public class MenuItemDto
{
    public int MenuItemID { get; set; }
    public int CategoryID { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public string Station { get; set; } = string.Empty;
    public bool IsAvailable { get; set; }
    public List<ModifierDto> AllowedModifiers { get; set; } = new();
}

public class ModifierDto
{
    public int ModifierID { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal ExtraPrice { get; set; }
    public string Station { get; set; } = string.Empty;
}

// ---------------------------------------------------------------
// What the API accepts for creating/updating — only the fields
// the caller is allowed to set. IDs are never accepted from
// the client on a create.
// ---------------------------------------------------------------

public class CreateMenuCategoryDto
{
    public string Name { get; set; } = string.Empty;
}

public class UpdateMenuCategoryDto
{
    public string Name { get; set; } = string.Empty;
}

public class CreateMenuItemDto
{
    public int CategoryID { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public string Station { get; set; } = "Kitchen"; // "Kitchen" or "Bar"
    public bool IsAvailable { get; set; } = true;
}

public class UpdateMenuItemDto
{
    public int CategoryID { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public string Station { get; set; } = "Kitchen";
    public bool IsAvailable { get; set; }
}

public class CreateModifierDto
{
    public string Name { get; set; } = string.Empty;
    public decimal ExtraPrice { get; set; }
    public string Station { get; set; } = "Kitchen";
}

public class UpdateModifierDto
{
    public string Name { get; set; } = string.Empty;
    public decimal ExtraPrice { get; set; }
    public string Station { get; set; } = "Kitchen";
}