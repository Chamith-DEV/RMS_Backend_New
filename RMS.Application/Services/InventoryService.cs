using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class InventoryService : IInventoryService
{
    public const string SupplierInactiveMessage = "This supplier is inactive. Choose an active supplier.";

    private readonly RMSDbContext _db;
    private readonly IAuditService _audit;
    private readonly IStockAlertNotifier _alerts;
    private readonly ILogger<InventoryService> _logger;

    public InventoryService(RMSDbContext db, IAuditService audit,
        IStockAlertNotifier alerts, ILogger<InventoryService> logger)
    {
        _db = db;
        _audit = audit;
        _alerts = alerts;
        _logger = logger;
    }

    // ---------------------------------------------------------------
    // INVENTORY ITEMS
    // ---------------------------------------------------------------

    public async Task<List<InventoryItemDto>> GetAllItemsAsync(bool includeInactive = false)
    {
        var query = _db.InventoryItems.Include(i => i.Supplier).AsQueryable();
        if (!includeInactive)
            query = query.Where(i => i.IsActive);

        return await query.Select(i => MapItemToDto(i)).ToListAsync();
    }

    public async Task<List<InventoryItemDto>> GetLowStockItemsAsync(bool includeInactive = false)
    {
        // With includeInactive, inactive items below their level are listed too (isLowStock false).
        var query = _db.InventoryItems
            .Include(i => i.Supplier)
            .Where(includeInactive ? StockRules.BelowLevel : StockRules.Low);

        // Biggest shortfall first, then by name.
        return await query
            .OrderByDescending(i => i.ReorderLevel - i.StockQuantity)
            .ThenBy(i => i.Name)
            .Select(i => MapItemToDto(i))
            .ToListAsync();
    }

    public async Task<InventoryItemDto?> GetItemByIdAsync(int id)
    {
        var item = await _db.InventoryItems
            .Include(i => i.Supplier)
            .FirstOrDefaultAsync(i => i.ItemID == id);

        return item == null ? null : MapItemToDto(item);
    }

    public async Task<(InventoryItemDto? item, ErrorDto? error)> CreateItemAsync(
        CreateInventoryItemDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Name))
            return (null, Fail("VALIDATION_ERROR", "Name is required."));
        if (dto.ReorderLevel < 0)
            return (null, Fail("VALIDATION_ERROR", "Reorder level cannot be negative."));

        var supplier = await _db.Suppliers.FindAsync(dto.SupplierID);
        if (supplier == null)
            return (null, Fail("SUPPLIER_NOT_FOUND", $"Supplier {dto.SupplierID} not found."));
        if (!supplier.IsActive)
            return (null, Fail("SUPPLIER_INACTIVE", SupplierInactiveMessage));

        var codeExists = await _db.InventoryItems.AnyAsync(i => i.ItemCode == dto.ItemCode);
        if (codeExists)
            return (null, Fail("ITEM_CODE_TAKEN", $"Item code '{dto.ItemCode}' already exists."));

        var item = new InventoryItem
        {
            ItemCode = dto.ItemCode,
            Name = dto.Name,
            Category = dto.Category,
            UnitOfMeasure = dto.UnitOfMeasure,
            ReorderLevel = dto.ReorderLevel,
            StockQuantity = 0, // starts at 0, GRNs increase this
            SupplierID = dto.SupplierID
        };

        _db.InventoryItems.Add(item);
        await _db.SaveChangesAsync();

        await NotifyCrossingsAsync([item.ItemID], wasLow: []);

        return (await GetItemByIdAsync(item.ItemID), null);
    }

    public async Task<(InventoryItemDto? item, ErrorDto? error)> UpdateItemAsync(
        int id, UpdateInventoryItemDto dto)
    {
        var item = await _db.InventoryItems.FindAsync(id);
        if (item == null) return (null, Fail("ITEM_NOT_FOUND", "Item not found."));

        if (string.IsNullOrWhiteSpace(dto.Name))
            return (null, Fail("VALIDATION_ERROR", "Name is required."));
        if (dto.ReorderLevel < 0)
            return (null, Fail("VALIDATION_ERROR", "Reorder level cannot be negative."));

        var supplier = await _db.Suppliers.FindAsync(dto.SupplierID);
        if (supplier == null) return (null, Fail("SUPPLIER_NOT_FOUND", $"Supplier {dto.SupplierID} not found."));
        // An item already linked to an inactive supplier can still be edited.
        if (!supplier.IsActive && dto.SupplierID != item.SupplierID)
            return (null, Fail("SUPPLIER_INACTIVE", SupplierInactiveMessage));

        // History rows hold quantities and unit costs without a unit of their own, so changing
        // the unit would silently re-read them. A change of case or spacing is not a new unit.
        if (!SameUnit(item.UnitOfMeasure, dto.UnitOfMeasure) && await HasStockOrHistoryAsync(item))
            return (null, Fail("UNIT_CHANGE_NOT_ALLOWED",
                $"The unit of '{item.Name}' cannot change because it has stock or stock history. " +
                "Create a new item for the new unit and deactivate this one."));

        var wasLow = LowIdsOf(item);

        item.Name = dto.Name;
        item.Category = dto.Category;
        item.UnitOfMeasure = dto.UnitOfMeasure;
        item.ReorderLevel = dto.ReorderLevel;
        item.SupplierID = dto.SupplierID;

        await _db.SaveChangesAsync();
        await NotifyCrossingsAsync([id], wasLow);
        return (await GetItemByIdAsync(id), null);
    }

    // ---------------------------------------------------------------
    // GRN REVERSAL
    // ---------------------------------------------------------------

    public async Task<(GrnReversalDto? reversal, ErrorDto? error)> ReverseGrnAsync(
        int grnId, CreateGrnReversalDto dto, int staffID)
    {
        if (string.IsNullOrWhiteSpace(dto.Reason))
            return (null, Fail("REASON_REQUIRED", "A reason is required for a GRN reversal."));

        // One transaction for the reversal header, lines, adjustments and stock changes.
        // Leaving without CommitAsync (any early return or exception) rolls everything back.
        await using var tx = await _db.Database.BeginTransactionAsync();

        // Lock the GRN row first so two reversals of the same GRN cannot both pass the
        // "remaining quantity" check, then lock its items in ID order (avoids deadlocks).
        var grnLocked = await _db.Database
            .SqlQuery<int>($"SELECT GRNID AS Value FROM GRNs WITH (UPDLOCK, ROWLOCK) WHERE GRNID = {grnId}")
            .ToListAsync();
        if (grnLocked.Count == 0)
            return (null, Fail("GRN_NOT_FOUND", $"GRN {grnId} not found."));

        var grnItemIds = await _db.GRNItems
            .Where(gi => gi.GRNID == grnId)
            .Select(gi => gi.ItemID)
            .ToListAsync();
        await LockItemsAsync(grnItemIds);
        var wasLow = await LowAmongAsync(grnItemIds);

        // Read everything that decides the outcome only after the locks are held.
        _db.ChangeTracker.Clear();

        var grn = await _db.GRNs
            .Include(g => g.Items)
                .ThenInclude(gi => gi.Item)
            .FirstOrDefaultAsync(g => g.GRNID == grnId);

        if (grn == null)
            return (null, Fail("GRN_NOT_FOUND", $"GRN {grnId} not found."));

        // Check this GRN hasn't already been fully reversed
        var existingReversals = await _db.GrnReversals
            .Include(r => r.Items)
            .Where(r => r.GRNID == grnId)
            .ToListAsync();

        // Build a map of already-reversed quantities per item
        var alreadyReversed = existingReversals
            .SelectMany(r => r.Items)
            .GroupBy(ri => ri.ItemID)
            .ToDictionary(g => g.Key, g => g.Sum(ri => ri.QuantityReversed));

        // Determine which items to reverse and by how much
        // If no Items specified in the request — reverse everything not yet reversed
        List<(GRNItem grnItem, decimal quantityToReverse)> toReverse;

        if (!dto.Items.Any())
        {
            // Full reversal of everything remaining
            toReverse = grn.Items
                .Select(gi =>
                {
                    var reversed = alreadyReversed.GetValueOrDefault(gi.ItemID, 0m);
                    var remaining = gi.Quantity - reversed;
                    return (grnItem: gi, quantityToReverse: remaining);
                })
                .Where(x => x.quantityToReverse > 0)
                .ToList();

            if (!toReverse.Any())
                return (null, Fail("ALREADY_FULLY_REVERSED", "This GRN has already been fully reversed."));
        }
        else
        {
            // Partial reversal — validate each requested item/quantity
            toReverse = new List<(GRNItem, decimal)>();

            foreach (var requestItem in dto.Items)
            {
                var grnItem = grn.Items.FirstOrDefault(gi => gi.ItemID == requestItem.ItemID);
                if (grnItem == null)
                    return (null, Fail("ITEM_NOT_IN_GRN",
                        $"Item {requestItem.ItemID} was not part of GRN {grnId}."));

                if (requestItem.QuantityToReverse <= 0)
                    return (null, Fail("INVALID_QUANTITY",
                        $"Quantity to reverse for item {requestItem.ItemID} must be greater than zero."));

                var reversed = alreadyReversed.GetValueOrDefault(requestItem.ItemID, 0m);
                var remaining = grnItem.Quantity - reversed;

                if (requestItem.QuantityToReverse > remaining)
                    return (null, Fail("INVALID_QUANTITY",
                        $"Cannot reverse {requestItem.QuantityToReverse} of '{grnItem.Item.Name}'. " +
                        $"Only {remaining} {grnItem.Item.UnitOfMeasure} remain unreversed."));

                toReverse.Add((grnItem, requestItem.QuantityToReverse));
            }
        }

        // Validate stock won't go negative from this reversal
        foreach (var (grnItem, qty) in toReverse)
        {
            var currentStock = grnItem.Item.StockQuantity;
            if (currentStock < qty)
                return (null, Fail("INSUFFICIENT_STOCK",
                    $"Cannot reverse {qty} {grnItem.Item.UnitOfMeasure} of " +
                    $"'{grnItem.Item.Name}' — current stock is only {currentStock}. " +
                    $"Correct the stock level first via a Stock Adjustment if needed."));
        }

        // All validations passed — create the reversal record
        var reversal = new GrnReversal
        {
            GRNID = grnId,
            ReversedByStaffID = staffID,
            Reason = dto.Reason,
            ReversedAt = DateTime.UtcNow
        };

        _db.GrnReversals.Add(reversal);
        await _db.SaveChangesAsync(); // get ReversalID

        var reversalItems = new List<GrnReversalItem>();

        foreach (var (grnItem, qty) in toReverse)
        {
            // Record the reversal line
            var reversalItem = new GrnReversalItem
            {
                ReversalID = reversal.ReversalID,
                ItemID = grnItem.ItemID,
                QuantityReversed = qty
            };
            _db.GrnReversalItems.Add(reversalItem);
            reversalItems.Add(reversalItem);

            // Write a compensating StockAdjustment — this is the same
            // "never delete history, always compensate" pattern used
            // by the Refund entity for payments. The StockAdjustment
            // row is the actual stock movement; GrnReversalItem is
            // the audit record explaining WHY it happened.
            var adjustment = new StockAdjustment
            {
                ItemID = grnItem.ItemID,
                AdjustedByStaffID = staffID,
                QuantityChange = -qty, // negative = stock removed
                Reason = $"GRN Reversal #{reversal.ReversalID} — {dto.Reason}",
                AdjustmentDate = DateTime.UtcNow
            };
            _db.StockAdjustments.Add(adjustment);

            // Decrease the actual stock quantity
            grnItem.Item.StockQuantity -= qty;
        }

        // Tier A: recorded with the reversal in the same final save/transaction (ReversalID is known).
        var supplierName = grn.SupplierName ?? await _db.Suppliers.AsNoTracking()
            .Where(s => s.SupplierID == grn.SupplierID).Select(s => s.Name).FirstOrDefaultAsync();
        var reversedTotal = toReverse.Sum(x => x.quantityToReverse * x.grnItem.UnitCost);
        _audit.Record(new AuditEntry(AuditActions.GrnReversed, "GrnReversal", reversal.ReversalID,
            $"Reversed goods receipt #{grnId} from {supplierName ?? "supplier #" + grn.SupplierID}: " +
            $"value {AuditEntry.Money(reversedTotal)}. Reason: {dto.Reason.Trim()}")
        {
            Details = AuditEntry.D(("grnId", grnId), ("supplier", supplierName),
                ("totalValue", reversedTotal), ("reason", dto.Reason.Trim()),
                ("lines", toReverse.Count)),
            CorrelationType = "GRN", CorrelationId = grnId
        });

        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        await NotifyCrossingsAsync(grnItemIds, wasLow);

        // Build the response DTO
        var staff = await _db.Staff.FindAsync(staffID);

        var responseItems = new List<GrnReversalItemDto>();
        foreach (var (grnItem, qty) in toReverse)
        {
            responseItems.Add(new GrnReversalItemDto
            {
                ItemID = grnItem.ItemID,
                ItemName = grnItem.Item.Name,
                ItemCode = grnItem.Item.ItemCode,
                UnitOfMeasure = grnItem.Item.UnitOfMeasure,
                QuantityReversed = qty,
                StockQuantityAfter = grnItem.Item.StockQuantity
            });
        }

        return (new GrnReversalDto
        {
            ReversalID = reversal.ReversalID,
            OriginalGRNID = grnId,
            ReversedByStaffName = staff!.Name,
            Reason = dto.Reason,
            ReversedAt = reversal.ReversedAt,
            Items = responseItems
        }, null);
    }

    public async Task<List<GrnReversalDto>> GetReversalsByGrnAsync(int grnId)
    {
        var reversals = await _db.GrnReversals
            .Include(r => r.ReversedByStaff)
            .Include(r => r.Items)
                .ThenInclude(ri => ri.Item)
            .Where(r => r.GRNID == grnId)
            .OrderByDescending(r => r.ReversedAt)
            .ToListAsync();

        return reversals.Select(r => new GrnReversalDto
        {
            ReversalID = r.ReversalID,
            OriginalGRNID = r.GRNID,
            ReversedByStaffName = r.ReversedByStaff.Name,
            Reason = r.Reason,
            ReversedAt = r.ReversedAt,
            Items = r.Items.Select(ri => new GrnReversalItemDto
            {
                ItemID = ri.ItemID,
                ItemName = ri.Item.Name,
                ItemCode = ri.Item.ItemCode,
                UnitOfMeasure = ri.Item.UnitOfMeasure,
                QuantityReversed = ri.QuantityReversed,
                StockQuantityAfter = ri.Item.StockQuantity
            }).ToList()
        }).ToList();
    }

    // ---------------------------------------------------------------
    // GRN — STOCK IN
    // ---------------------------------------------------------------

    public async Task<List<GrnDto>> GetAllGrnsAsync()
    {
        return await _db.GRNs
            .Include(g => g.Supplier)
            .Include(g => g.ReceivedByStaff)
            .Include(g => g.Items)
                .ThenInclude(gi => gi.Item)
            .OrderByDescending(g => g.ReceivedDate)
            .Select(g => MapGrnToDto(g))
            .ToListAsync();
    }

    public async Task<GrnDto?> GetGrnByIdAsync(int id)
    {
        var grn = await _db.GRNs
            .Include(g => g.Supplier)
            .Include(g => g.ReceivedByStaff)
            .Include(g => g.Items)
                .ThenInclude(gi => gi.Item)
            .FirstOrDefaultAsync(g => g.GRNID == id);

        return grn == null ? null : MapGrnToDto(grn);
    }

    public async Task<(GrnDto? grn, ErrorDto? error)> CreateGrnAsync(
        CreateGrnDto dto, int staffID)
    {
        // Cheap checks that need no database read.
        if (!dto.Items.Any())
            return (null, Fail("VALIDATION_ERROR", "GRN must have at least one item."));

        foreach (var itemDto in dto.Items)
        {
            if (itemDto.Quantity <= 0)
                return (null, Fail("INVALID_QUANTITY", $"Quantity for item {itemDto.ItemID} must be greater than zero."));
            if (itemDto.UnitCost < 0)
                return (null, Fail("VALIDATION_ERROR", $"Unit cost for item {itemDto.ItemID} cannot be negative."));
        }

        // Duplicate lines are rejected rather than merged: they may carry different unit costs.
        var duplicate = dto.Items.GroupBy(i => i.ItemID).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null)
            return (null, Fail("VALIDATION_ERROR", $"Item {duplicate.Key} appears more than once. Combine it into a single line."));

        // One transaction: validate against locked rows, then save header, lines and stock increases.
        // Leaving without CommitAsync (any early return or exception) saves nothing.
        await using var tx = await _db.Database.BeginTransactionAsync();

        await LockItemsAsync(dto.Items.Select(i => i.ItemID));
        _db.ChangeTracker.Clear();
        var wasLow = await LowAmongAsync(dto.Items.Select(i => i.ItemID).ToList());

        var supplier = await _db.Suppliers.FindAsync(dto.SupplierID);
        if (supplier == null)
            return (null, Fail("SUPPLIER_NOT_FOUND", $"Supplier {dto.SupplierID} not found."));
        if (!supplier.IsActive)
            return (null, Fail("SUPPLIER_INACTIVE", SupplierInactiveMessage));

        var itemIds = dto.Items.Select(i => i.ItemID).ToList();
        var items = await _db.InventoryItems
            .Where(i => itemIds.Contains(i.ItemID))
            .ToDictionaryAsync(i => i.ItemID);

        foreach (var itemDto in dto.Items)
        {
            if (!items.TryGetValue(itemDto.ItemID, out var inventoryItem))
                return (null, Fail("ITEM_NOT_FOUND", $"Inventory item {itemDto.ItemID} not found."));
            if (!inventoryItem.IsActive)
                return (null, Fail("ITEM_INACTIVE", $"'{inventoryItem.Name}' is inactive. Reactivate it first."));
        }

        var grn = new GRN
        {
            SupplierID = dto.SupplierID,
            SupplierName = supplier.Name,
            ReceivedByStaffID = staffID,
            ReceivedDate = DateTime.UtcNow,
            Notes = dto.Notes
        };

        _db.GRNs.Add(grn);
        await _db.SaveChangesAsync(); // get GRNID

        foreach (var itemDto in dto.Items)
        {
            _db.GRNItems.Add(new GRNItem
            {
                GRNID = grn.GRNID,
                ItemID = itemDto.ItemID,
                Quantity = itemDto.Quantity,
                UnitCost = itemDto.UnitCost
            });

            // Increase stock quantity
            items[itemDto.ItemID].StockQuantity += itemDto.Quantity;
        }

        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        await NotifyCrossingsAsync(itemIds, wasLow);

        return (await GetGrnByIdAsync(grn.GRNID), null);
    }

    // Takes exclusive row locks on the given items for the rest of the current transaction.
    // Always in ItemID order so two callers touching overlapping items cannot deadlock.
    private async Task LockItemsAsync(IEnumerable<int> itemIds)
    {
        foreach (var id in itemIds.Distinct().OrderBy(i => i))
        {
            await _db.Database
                .SqlQuery<int>($"SELECT ItemID AS Value FROM InventoryItems WITH (UPDLOCK, ROWLOCK) WHERE ItemID = {id}")
                .ToListAsync();
        }
    }

    // ---------------------------------------------------------------
    // STOCK ISSUE — STOCK OUT
    // ---------------------------------------------------------------

    public async Task<List<StockIssueDto>> GetAllStockIssuesAsync()
    {
        return await _db.StockIssues
            .Include(s => s.IssuedByStaff)
            .Include(s => s.Items)
                .ThenInclude(si => si.Item)
            .OrderByDescending(s => s.IssuedDate)
            .Select(s => MapStockIssueToDto(s))
            .ToListAsync();
    }

    public async Task<(StockIssueDto? issue, ErrorDto? error)> CreateStockIssueAsync(
        CreateStockIssueDto dto, int staffID)
    {
        if (!Enum.TryParse<Department>(dto.Department, ignoreCase: true, out var dept)
            || !Enum.IsDefined(dept))
            return (null, Fail("VALIDATION_ERROR", "Invalid department. Use Kitchen, Bar, or Other."));

        if (!dto.Items.Any())
            return (null, Fail("VALIDATION_ERROR", "Stock issue must have at least one item."));

        foreach (var itemDto in dto.Items)
            if (itemDto.Quantity <= 0)
                return (null, Fail("INVALID_QUANTITY", $"Quantity for item {itemDto.ItemID} must be greater than zero."));

        // Merge duplicate ItemID lines so stock is checked against each item's total request.
        var lines = dto.Items
            .GroupBy(i => i.ItemID)
            .Select(g => (ItemID: g.Key, Quantity: g.Sum(i => i.Quantity)))
            .OrderBy(l => l.ItemID)
            .ToList();

        // One transaction: check stock against locked rows, then save the issue, lines and
        // stock decreases. Leaving without CommitAsync (early return or exception) saves nothing.
        await using var tx = await _db.Database.BeginTransactionAsync();

        await LockItemsAsync(lines.Select(l => l.ItemID));
        _db.ChangeTracker.Clear();
        var wasLow = await LowAmongAsync(lines.Select(l => l.ItemID).ToList());

        var itemIds = lines.Select(l => l.ItemID).ToList();
        var items = await _db.InventoryItems
            .Where(i => itemIds.Contains(i.ItemID))
            .ToDictionaryAsync(i => i.ItemID);

        // Validate all items have sufficient stock before touching anything
        foreach (var line in lines)
        {
            if (!items.TryGetValue(line.ItemID, out var item))
                return (null, Fail("ITEM_NOT_FOUND", $"Inventory item {line.ItemID} not found."));

            if (!item.IsActive)
                return (null, Fail("ITEM_INACTIVE", $"'{item.Name}' is inactive. Reactivate it first."));

            if (item.StockQuantity < line.Quantity)
                return (null, Fail("INSUFFICIENT_STOCK", $"Insufficient stock for '{item.Name}'. " +
                    $"Available: {item.StockQuantity} {item.UnitOfMeasure}, " +
                    $"Requested: {line.Quantity}."));
        }

        var stockIssue = new StockIssue
        {
            Department = dept,
            IssuedByStaffID = staffID,
            IssuedDate = DateTime.UtcNow
        };

        _db.StockIssues.Add(stockIssue);
        await _db.SaveChangesAsync(); // get StockIssueID

        foreach (var line in lines)
        {
            _db.StockIssueItems.Add(new StockIssueItem
            {
                StockIssueID = stockIssue.StockIssueID,
                ItemID = line.ItemID,
                Quantity = line.Quantity
            });

            // Decrease stock quantity
            items[line.ItemID].StockQuantity -= line.Quantity;
        }

        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        await NotifyCrossingsAsync(itemIds, wasLow);

        // Reload the full issue with includes
        var result = await _db.StockIssues
            .Include(s => s.IssuedByStaff)
            .Include(s => s.Items)
                .ThenInclude(si => si.Item)
            .FirstOrDefaultAsync(s => s.StockIssueID == stockIssue.StockIssueID);

        return (MapStockIssueToDto(result!), null);
    }

    // ---------------------------------------------------------------
    // STOCK ADJUSTMENT — CORRECTIONS
    // ---------------------------------------------------------------

    public async Task<(bool success, ErrorDto? error)> SetActiveStatusAsync(int id, bool isActive)
    {
        var item = await _db.InventoryItems.FindAsync(id);
        if (item == null) return (false, Fail("ITEM_NOT_FOUND", "Item not found."));

        var wasLow = LowIdsOf(item);
        item.IsActive = isActive;
        await _db.SaveChangesAsync();
        await NotifyCrossingsAsync([id], wasLow);
        return (true, null);
    }

    public async Task<List<StockAdjustmentDto>> GetAdjustmentsByItemAsync(int itemId)
    {
        return await _db.StockAdjustments
            .Include(a => a.AdjustedByStaff)
            .Include(a => a.Item)
            .Where(a => a.ItemID == itemId)
            .OrderByDescending(a => a.AdjustmentDate)
            .Select(a => MapAdjustmentToDto(a))
            .ToListAsync();
    }

    public async Task<(StockAdjustmentDto? adjustment, ErrorDto? error)> CreateAdjustmentAsync(
        CreateStockAdjustmentDto dto, int staffID)
    {
        if (dto.QuantityChange == 0)
            return (null, Fail("INVALID_QUANTITY", "Adjustment quantity cannot be zero."));

        // One transaction on a locked row, like stock issue and GRN: a change made at the same
        // moment waits, then this one is checked against the new quantity.
        await using var tx = await _db.Database.BeginTransactionAsync();
        await LockItemsAsync([dto.ItemID]);
        _db.ChangeTracker.Clear();

        var item = await _db.InventoryItems.FindAsync(dto.ItemID);
        if (item == null)
            return (null, Fail("ITEM_NOT_FOUND", $"Inventory item {dto.ItemID} not found."));

        var newQuantity = item.StockQuantity + dto.QuantityChange;
        if (newQuantity < 0)
            return (null, Fail("INSUFFICIENT_STOCK", $"Adjustment would result in negative stock " +
                $"({item.StockQuantity} + ({dto.QuantityChange}) = {newQuantity})."));

        var adjustment = new StockAdjustment
        {
            ItemID = dto.ItemID,
            AdjustedByStaffID = staffID,
            QuantityChange = dto.QuantityChange,
            Reason = dto.Reason,
            AdjustmentDate = DateTime.UtcNow
        };

        _db.StockAdjustments.Add(adjustment);
        var wasLow = LowIdsOf(item);
        var quantityBefore = item.StockQuantity;
        item.StockQuantity = newQuantity;

        // Tier A, anchored to the (known) inventory item: one save, written with the adjustment.
        _audit.Record(new AuditEntry(AuditActions.StockAdjusted, "InventoryItem", item.ItemID,
            $"Stock of {item.Name} adjusted from {quantityBefore} to {newQuantity} {item.UnitOfMeasure}" +
            (string.IsNullOrWhiteSpace(dto.Reason) ? "" : $": {dto.Reason.Trim()}"))
        {
            Details = AuditEntry.D(("item", item.Name), ("before", quantityBefore), ("after", newQuantity),
                ("change", dto.QuantityChange), ("reason", dto.Reason?.Trim())),
            CorrelationType = "InventoryItem", CorrelationId = item.ItemID
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        await NotifyCrossingsAsync([item.ItemID], wasLow);

        var staff = await _db.Staff.FindAsync(staffID);

        return (new StockAdjustmentDto
        {
            AdjustmentID = adjustment.AdjustmentID,
            ItemID = item.ItemID,
            ItemName = item.Name,
            AdjustedByStaffName = staff!.Name,
            QuantityChange = adjustment.QuantityChange,
            Reason = adjustment.Reason,
            AdjustmentDate = adjustment.AdjustmentDate
        }, null);
    }

    private static ErrorDto Fail(string code, string message) => new() { Code = code, Message = message };

    private static bool SameUnit(string a, string? b)
    {
        static string Plain(string? unit) => string.Concat((unit ?? "").Where(c => !char.IsWhiteSpace(c)));
        return Plain(a).Equals(Plain(b), StringComparison.OrdinalIgnoreCase);
    }

    private async Task<bool> HasStockOrHistoryAsync(InventoryItem item) =>
        item.StockQuantity != 0
        || await _db.GRNItems.AnyAsync(x => x.ItemID == item.ItemID)
        || await _db.StockIssueItems.AnyAsync(x => x.ItemID == item.ItemID)
        || await _db.StockAdjustments.AnyAsync(x => x.ItemID == item.ItemID)
        || await _db.GrnReversalItems.AnyAsync(x => x.ItemID == item.ItemID);

    // ---------------------------------------------------------------
    // LOW STOCK ALERTS
    // ---------------------------------------------------------------

    private static HashSet<int> LowIdsOf(InventoryItem item) =>
        StockRules.IsLow(item) ? [item.ItemID] : [];

    private async Task<HashSet<int>> LowAmongAsync(IReadOnlyCollection<int> itemIds) =>
        (await _db.InventoryItems.AsNoTracking()
            .Where(i => itemIds.Contains(i.ItemID))
            .Where(StockRules.Low)
            .Select(i => i.ItemID)
            .ToListAsync())
        .ToHashSet();

    // Call after the change is committed. Sends only for items that crossed. The stock is already
    // saved, so a failure here is logged and never turns the request into an error.
    private async Task NotifyCrossingsAsync(IReadOnlyCollection<int> itemIds, HashSet<int> wasLow)
    {
        try
        {
            var items = await _db.InventoryItems.AsNoTracking()
                .Include(i => i.Supplier)
                .Where(i => itemIds.Contains(i.ItemID))
                .ToListAsync();

            foreach (var item in items)
            {
                var isLow = StockRules.IsLow(item);
                if (isLow == wasLow.Contains(item.ItemID)) continue;

                if (isLow) await _alerts.LowAsync(MapItemToDto(item));
                else await _alerts.ClearedAsync(item.ItemID);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Low-stock alert failed after the stock change was saved.");
        }
    }

    // ---------------------------------------------------------------
    // MAPPING HELPERS
    // ---------------------------------------------------------------

    private static InventoryItemDto MapItemToDto(InventoryItem i) => new()
    {
        ItemID = i.ItemID,
        ItemCode = i.ItemCode,
        Name = i.Name,
        Category = i.Category,
        UnitOfMeasure = i.UnitOfMeasure,
        StockQuantity = i.StockQuantity,
        ReorderLevel = i.ReorderLevel,
        IsLowStock = StockRules.IsLow(i),
        Shortfall = Math.Max(0m, i.ReorderLevel - i.StockQuantity),
        SupplierID = i.SupplierID,
        SupplierName = i.Supplier.Name,
        IsActive = i.IsActive
    };

    private static GrnDto MapGrnToDto(GRN g) => new()
    {
        GRNID = g.GRNID,
        SupplierID = g.SupplierID,
        SupplierName = g.SupplierName ?? g.Supplier.Name,
        ReceivedByStaffName = g.ReceivedByStaff.Name,
        ReceivedDate = g.ReceivedDate,
        Notes = g.Notes,
        Items = g.Items.Select(gi => new GrnItemDto
        {
            GRNItemID = gi.GRNItemID,
            ItemID = gi.ItemID,
            ItemName = gi.Item.Name,
            ItemCode = gi.Item.ItemCode,
            UnitOfMeasure = gi.Item.UnitOfMeasure,
            Quantity = gi.Quantity,
            UnitCost = gi.UnitCost,
            LineTotal = gi.Quantity * gi.UnitCost
        }).ToList(),
        TotalCost = g.Items.Sum(gi => gi.Quantity * gi.UnitCost)
    };

    private static StockIssueDto MapStockIssueToDto(StockIssue s) => new()
    {
        StockIssueID = s.StockIssueID,
        Department = s.Department.ToString(),
        IssuedByStaffName = s.IssuedByStaff.Name,
        IssuedDate = s.IssuedDate,
        Items = s.Items.Select(si => new StockIssueItemDto
        {
            StockIssueItemID = si.StockIssueItemID,
            ItemID = si.ItemID,
            ItemName = si.Item.Name,
            ItemCode = si.Item.ItemCode,
            UnitOfMeasure = si.Item.UnitOfMeasure,
            Quantity = si.Quantity
        }).ToList()
    };

    private static StockAdjustmentDto MapAdjustmentToDto(StockAdjustment a) => new()
    {
        AdjustmentID = a.AdjustmentID,
        ItemID = a.ItemID,
        ItemName = a.Item.Name,
        AdjustedByStaffName = a.AdjustedByStaff.Name,
        QuantityChange = a.QuantityChange,
        Reason = a.Reason,
        AdjustmentDate = a.AdjustmentDate
    };
}