using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

public interface IInventoryService
{
    // Suppliers

    // Inventory Items
    Task<List<InventoryItemDto>> GetAllItemsAsync(bool includeInactive = false);
    Task<List<InventoryItemDto>> GetLowStockItemsAsync(bool includeInactive = false);
    Task<InventoryItemDto?> GetItemByIdAsync(int id);
    Task<(InventoryItemDto? item, ErrorDto? error)> CreateItemAsync(CreateInventoryItemDto dto);
    Task<(InventoryItemDto? item, ErrorDto? error)> UpdateItemAsync(int id, UpdateInventoryItemDto dto);

    // GRN — stock IN
    Task<List<GrnDto>> GetAllGrnsAsync();
    Task<GrnDto?> GetGrnByIdAsync(int id);
    Task<(GrnDto? grn, ErrorDto? error)> CreateGrnAsync(CreateGrnDto dto, int staffID);

    // Stock Issue — stock OUT
    Task<List<StockIssueDto>> GetAllStockIssuesAsync();
    Task<(StockIssueDto? issue, ErrorDto? error)> CreateStockIssueAsync(
        CreateStockIssueDto dto, int staffID);

    // Stock Adjustment — corrections
    Task<List<StockAdjustmentDto>> GetAdjustmentsByItemAsync(int itemId);
    Task<(StockAdjustmentDto? adjustment, ErrorDto? error)> CreateAdjustmentAsync(
        CreateStockAdjustmentDto dto, int staffID);

    Task<(bool success, ErrorDto? error)> SetActiveStatusAsync(int id, bool isActive);

    // GRN Reversal
    Task<(GrnReversalDto? reversal, ErrorDto? error)> ReverseGrnAsync(
        int grnId, CreateGrnReversalDto dto, int staffID);
    Task<List<GrnReversalDto>> GetReversalsByGrnAsync(int grnId);
}