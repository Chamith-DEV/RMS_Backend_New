using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RMS.API.Authorization;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Application.Services;
using System.Security.Claims;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = RoleNames.AdminOrStorekeeper)]
public class InventoryController : ControllerBase
{
    private readonly IInventoryService _inventoryService;
    private readonly ISupplierService _supplierService;

    public InventoryController(
        IInventoryService inventoryService,
        ISupplierService supplierService)
    {
        _inventoryService = inventoryService;
        _supplierService = supplierService;
    }

    private int GetStaffID() =>
        int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

    // ---------------------------------------------------------------
    // SUPPLIERS
    // ---------------------------------------------------------------

    [HttpGet("suppliers")]
    [ProducesResponseType<List<SupplierDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSuppliers() =>
        Ok(await _supplierService.GetAllAsync());

    [HttpPost("suppliers")]
    [ProducesResponseType<SupplierDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateSupplier(CreateSupplierDto dto) =>
        SupplierResult(await _supplierService.CreateAsync(dto));

    [HttpPut("suppliers/{id}")]
    [ProducesResponseType<SupplierDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateSupplier(int id, CreateSupplierDto dto) =>
        SupplierResult(await _supplierService.UpdateAsync(id, dto));

    [HttpPatch("suppliers/{id}/deactivate")]
    [ProducesResponseType<SupplierDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeactivateSupplier(int id) =>
        SupplierResult(await _supplierService.SetActiveAsync(id, false));

    [HttpPatch("suppliers/{id}/activate")]
    [ProducesResponseType<SupplierDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ActivateSupplier(int id) =>
        SupplierResult(await _supplierService.SetActiveAsync(id, true));

    private IActionResult SupplierResult((SupplierDto? supplier, ErrorDto? error) result) =>
        result.error == null ? Ok(result.supplier)
        : result.error.Code == "SUPPLIER_NOT_FOUND" ? NotFound(result.error)
        : BadRequest(result.error);

    // ---------------------------------------------------------------
    // INVENTORY ITEMS
    // ---------------------------------------------------------------

    [HttpGet("items/low-stock")]
    [ProducesResponseType<List<InventoryItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetLowStockItems([FromQuery] bool includeInactive = false) =>
        Ok(await _inventoryService.GetLowStockItemsAsync(includeInactive));

    [HttpGet("items/{id}")]
    [ProducesResponseType<InventoryItemDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetItem(int id)
    {
        var item = await _inventoryService.GetItemByIdAsync(id);
        if (item == null) return NotFound();
        return Ok(item);
    }

    [HttpPost("items")]
    [ProducesResponseType<InventoryItemDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateItem(CreateInventoryItemDto dto)
    {
        var (item, error) = await _inventoryService.CreateItemAsync(dto);
        if (error != null) return BadRequest(error);
        return Ok(item);
    }

    [HttpPut("items/{id}")]
    [ProducesResponseType<InventoryItemDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateItem(int id, UpdateInventoryItemDto dto)
    {
        var (item, error) = await _inventoryService.UpdateItemAsync(id, dto);
        if (error != null) return BadRequest(error);
        if (item == null) return NotFound();

        return Ok(item);
    }

    [HttpGet("items")]
    [ProducesResponseType<List<InventoryItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetItems([FromQuery] bool includeInactive = false) =>
    Ok(await _inventoryService.GetAllItemsAsync(includeInactive));

    [HttpPatch("items/{id}/deactivate")]
    [ProducesResponseType<MessageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Deactivate(int id)
    {
        var (success, error) = await _inventoryService.SetActiveStatusAsync(id, false);
        if (error != null) return BadRequest(error);
        return Ok(new { message = "Item deactivated." });
    }

    [HttpPatch("items/{id}/reactivate")]
    [ProducesResponseType<MessageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Reactivate(int id)
    {
        var (success, error) = await _inventoryService.SetActiveStatusAsync(id, true);
        if (error != null) return BadRequest(error);
        return Ok(new { message = "Item reactivated." });
    }

    // ---------------------------------------------------------------
    // GRN
    // ---------------------------------------------------------------

    [HttpGet("grn")]
    [ProducesResponseType<List<GrnDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetGrns() =>
        Ok(await _inventoryService.GetAllGrnsAsync());

    [HttpGet("grn/{id}")]
    [ProducesResponseType<GrnDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetGrn(int id)
    {
        var grn = await _inventoryService.GetGrnByIdAsync(id);
        if (grn == null) return NotFound();
        return Ok(grn);
    }

    [HttpPost("grn")]
    [ProducesResponseType<GrnDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateGrn(CreateGrnDto dto)
    {
        var (grn, error) = await _inventoryService.CreateGrnAsync(dto, GetStaffID());
        if (error != null) return BadRequest(error);

        return Ok(grn);
    }

    // POST /api/inventory/grn/{id}/reverse
    // Full or partial reversal of a GRN.
    // No history is deleted — a compensating StockAdjustment is created
    // per item and a GrnReversal record links back to the original GRN.
    [HttpPost("grn/{id}/reverse")]
    [ProducesResponseType<GrnReversalDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ReverseGrn(int id, CreateGrnReversalDto dto)
    {
        var (reversal, error) = await _inventoryService.ReverseGrnAsync(id, dto, GetStaffID());

        if (error != null) return BadRequest(error);

        return Ok(reversal);
    }

    // GET /api/inventory/grn/{id}/reversals
    // Shows all reversals ever applied to a specific GRN —
    // full audit trail.
    [HttpGet("grn/{id}/reversals")]
    [ProducesResponseType<List<GrnReversalDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetReversals(int id) =>
        Ok(await _inventoryService.GetReversalsByGrnAsync(id));

    // ---------------------------------------------------------------
    // STOCK ISSUE
    // ---------------------------------------------------------------

    [HttpGet("stock-issues")]
    [ProducesResponseType<List<StockIssueDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStockIssues() =>
        Ok(await _inventoryService.GetAllStockIssuesAsync());

    [HttpPost("stock-issues")]
    [ProducesResponseType<StockIssueDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateStockIssue(CreateStockIssueDto dto)
    {
        var (issue, error) = await _inventoryService.CreateStockIssueAsync(dto, GetStaffID());
        if (error != null) return BadRequest(error);

        return Ok(issue);
    }

    // ---------------------------------------------------------------
    // STOCK ADJUSTMENT
    // ---------------------------------------------------------------

    [HttpGet("items/{itemId}/adjustments")]
    [ProducesResponseType<List<StockAdjustmentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAdjustments(int itemId) =>
        Ok(await _inventoryService.GetAdjustmentsByItemAsync(itemId));

    [HttpPost("adjustments")]
    [ProducesResponseType<StockAdjustmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateAdjustment(CreateStockAdjustmentDto dto)
    {
        var (adjustment, error) = await _inventoryService.CreateAdjustmentAsync(dto, GetStaffID());
        if (error != null) return BadRequest(error);

        return Ok(adjustment);
    }
}
