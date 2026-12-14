using System.Globalization;
using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class ShiftService : IShiftService
{
    private readonly RMSDbContext _db;
    private readonly IBusinessClock _clock;
    private readonly IAuditService _audit;

    public ShiftService(RMSDbContext db, IBusinessClock clock, IAuditService audit)
    {
        _db = db;
        _clock = clock;
        _audit = audit;
    }

    public const string AlreadyOpenMessage = "You already have an open shift. " +
                                             "Close your current shift before opening a new one.";

    private static bool IsAdmin(string? role) =>
        string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase);

    public async Task<(CashierShiftDto? shift, string? error)> OpenShiftAsync(
        OpenShiftDto dto, int staffID)
    {
        var existingOpen = await _db.CashierShifts
            .AnyAsync(s => s.StaffID == staffID && s.Status == ShiftStatus.Open);

        if (existingOpen)
            return (null, AlreadyOpenMessage);

        if (dto.OpeningCash < 0)
            return (null, "Opening cash cannot be negative.");

        var shift = new CashierShift
        {
            StaffID = staffID,
            OpeningCash = dto.OpeningCash,
            OpenedAt = DateTime.UtcNow,
            Status = ShiftStatus.Open,
            Notes = dto.Notes
        };

        _db.CashierShifts.Add(shift);

        // The audit row needs the new ShiftID: save, record, save again, in one transaction (low-frequency path).
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (SqlErrors.IsUniqueViolation(ex))
        {
            // Two requests raced past the check above; the filtered unique index stopped the second.
            _db.Entry(shift).State = EntityState.Detached;
            return (null, AlreadyOpenMessage);
        }

        _audit.Record(new AuditEntry(AuditActions.ShiftOpened, "Shift", shift.ShiftID,
            $"Opened shift #{shift.ShiftID} with opening cash {AuditEntry.Money(shift.OpeningCash)}")
        {
            Details = AuditEntry.D(("openingCash", shift.OpeningCash)),
            CorrelationType = "Shift", CorrelationId = shift.ShiftID
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return (await LoadShiftDtoAsync(shift.ShiftID), null);
    }

    public const int DifferenceReasonMaxLength = 500;

    public async Task<(CashierShiftDto? shift, ErrorDto? error)> CloseShiftAsync(
        int shiftID, CloseShiftDto dto, int staffID, string? role)
    {
        // Lock the shift row first: a second close waits here and then sees it already closed.
        await using var tx = await _db.Database.BeginTransactionAsync();
        await _db.Database
            .SqlQuery<int>($"SELECT ShiftID AS Value FROM CashierShifts WITH (UPDLOCK, ROWLOCK) WHERE ShiftID = {shiftID}")
            .ToListAsync();
        _db.ChangeTracker.Clear();

        var (shift, error) = await LoadShiftForCloseAsync(
            shiftID, dto.ClosingCash, staffID, role, tracking: true);
        if (error != null)
            return (null, error);   // leaving without a commit rolls back and releases the lock

        var (expectedCash, cashDifference) = CalculateCloseFigures(shift!, dto.ClosingCash);

        // Fall back to Notes when no dedicated reason was sent (older clients).
        var reason = !string.IsNullOrWhiteSpace(dto.DifferenceReason)
            ? dto.DifferenceReason.Trim()
            : !string.IsNullOrWhiteSpace(dto.Notes)
                ? dto.Notes.Trim()
                : null;

        if (cashDifference != 0 && reason == null)
            return (null, new ErrorDto
            {
                Message = $"Cash difference is {cashDifference.ToString("0.00", CultureInfo.InvariantCulture)}. " +
                          "Enter a reason to close the shift.",
                Code = "CASH_DIFFERENCE_REASON_REQUIRED"
            });

        if (reason != null && reason.Length > DifferenceReasonMaxLength)
            return (null, new ErrorDto
            {
                Message = $"Difference reason cannot exceed {DifferenceReasonMaxLength} characters."
            });

        shift!.ClosingCash = dto.ClosingCash;
        shift.ExpectedCash = expectedCash;
        shift.CashDifference = cashDifference;
        shift.DifferenceReason = reason;
        shift.ClosedAt = DateTime.UtcNow;
        shift.ClosedByStaffID = staffID;
        shift.Status = ShiftStatus.Closed;

        if (dto.Notes != null)
            shift.Notes = dto.Notes;

        _audit.Record(new AuditEntry(AuditActions.ShiftClosed, "Shift", shiftID,
            $"Closed shift #{shiftID}: expected {AuditEntry.Money(expectedCash)}, counted " +
            $"{AuditEntry.Money(dto.ClosingCash)}, difference {AuditEntry.Money(cashDifference)}" +
            (reason == null ? "" : $" ({reason})"))
        {
            Details = AuditEntry.D(("expectedCash", expectedCash), ("closingCash", dto.ClosingCash),
                ("cashDifference", cashDifference), ("reason", reason),
                ("shiftOwnerStaffId", shift.StaffID)),
            CorrelationType = "Shift", CorrelationId = shiftID
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return (await LoadShiftDtoAsync(shift.ShiftID), null);
    }

    public async Task<(ShiftClosePreviewDto? preview, ErrorDto? error)> GetClosePreviewAsync(
        int shiftID, decimal closingCash, int staffID, string? role)
    {
        var (shift, error) = await LoadShiftForCloseAsync(
            shiftID, closingCash, staffID, role, tracking: false);
        if (error != null)
            return (null, error);

        var (expectedCash, cashDifference) = CalculateCloseFigures(shift!, closingCash);

        return (new ShiftClosePreviewDto
        {
            ExpectedCash = expectedCash,
            ClosingCash = closingCash,
            CashDifference = cashDifference,
            ReasonRequired = cashDifference != 0
        }, null);
    }

    // Loads a shift with everything the cash count needs and applies the close rules
    // (exists, still open, caller owns it or is Admin, closing cash not negative).
    private async Task<(CashierShift? shift, ErrorDto? error)> LoadShiftForCloseAsync(
        int shiftID, decimal closingCash, int staffID, string? role, bool tracking)
    {
        var query = _db.CashierShifts
            .Include(s => s.CashMovements)
            .Include(s => s.Payments)
            .Include(s => s.Refunds)
                .ThenInclude(r => r.Payment)
            .AsQueryable();

        if (!tracking)
            query = query.AsNoTracking();

        var shift = await query.FirstOrDefaultAsync(s => s.ShiftID == shiftID);

        if (shift == null)
            return (null, new ErrorDto { Message = "Shift not found.", Code = "SHIFT_NOT_FOUND" });

        if (shift.Status == ShiftStatus.Closed)
            return (null, new ErrorDto { Message = "This shift is already closed.", Code = "SHIFT_ALREADY_CLOSED" });

        if (shift.StaffID != staffID && !IsAdmin(role))
            return (null, new ErrorDto
            {
                Message = "You can only close your own shift.",
                Code = "NOT_SHIFT_OWNER"
            });

        if (closingCash < 0)
            return (null, new ErrorDto { Message = "Closing cash cannot be negative." });

        return (shift, null);
    }

    // Requires CashMovements, Payments and Refunds(+Payment) to be loaded.
    private static (decimal expectedCash, decimal cashDifference) CalculateCloseFigures(
        CashierShift shift, decimal closingCash)
    {
        var (cashSales, cashIn, cashOut, cashRefunds) = CashFigures(shift);

        var expectedCash = shift.OpeningCash + cashSales + cashIn - cashOut - cashRefunds;

        return (expectedCash, closingCash - expectedCash);
    }

    // What moved cash in or out of the drawer. Card and QR payments do not.
    private static (decimal sales, decimal cashIn, decimal cashOut, decimal refunds) CashFigures(CashierShift shift)
    {
        var cashSales = shift.Payments
            .Where(p => p.PaymentMethod == PaymentMethod.Cash
                        && (p.PaymentStatus == PaymentStatus.Completed
                            || p.PaymentStatus == PaymentStatus.Refunded))
            .Sum(p => p.Amount);

        var cashIn = shift.CashMovements
            .Where(m => m.Direction == CashMovementDirection.In)
            .Sum(m => m.Amount);

        var cashOut = shift.CashMovements
            .Where(m => m.Direction == CashMovementDirection.Out)
            .Sum(m => m.Amount);

        var cashRefunds = shift.Refunds
            .Where(r => r.Payment.PaymentMethod == PaymentMethod.Cash)
            .Sum(r => r.Amount);

        return (cashSales, cashIn, cashOut, cashRefunds);
    }

    public async Task<List<OpenShiftSummaryDto>> GetOpenShiftsAsync()
    {
        var shifts = await _db.CashierShifts.AsNoTracking()
            .Include(s => s.Staff)
            .Include(s => s.CashMovements)
            .Include(s => s.Payments)
            .Include(s => s.Refunds)
                .ThenInclude(r => r.Payment)
            .AsSplitQuery()
            .Where(s => s.Status == ShiftStatus.Open)
            .OrderBy(s => s.OpenedAt)
            .ToListAsync();

        return shifts.Select(shift =>
        {
            var figures = CashFigures(shift);
            return new OpenShiftSummaryDto
            {
                ShiftID = shift.ShiftID,
                StaffID = shift.StaffID,
                StaffName = shift.Staff.Name,
                OpenedAt = shift.OpenedAt,
                OpeningCash = shift.OpeningCash,
                TotalCashSales = figures.sales,
                TotalCashIn = figures.cashIn,
                TotalCashOut = figures.cashOut,
                TotalCashRefunds = figures.refunds,
                ExpectedCashSoFar = CalculateCloseFigures(shift, 0m).expectedCash
            };
        }).ToList();
    }

    public async Task<(CashierShiftDto? shift, string? error)> GetCurrentShiftAsync(
        int staffID)
    {
        var shift = await _db.CashierShifts
            .FirstOrDefaultAsync(s => s.StaffID == staffID && s.Status == ShiftStatus.Open);

        if (shift == null)
            return (null, "No open shift found for this staff member.");

        return (await LoadShiftDtoAsync(shift.ShiftID), null);
    }

    // onlyStaffID limits the lookup to that staff member's own shifts (null = any shift).
    public async Task<CashierShiftDto?> GetShiftByIdAsync(int shiftID, int? onlyStaffID)
    {
        var exists = await _db.CashierShifts
            .AnyAsync(s => s.ShiftID == shiftID
                           && (onlyStaffID == null || s.StaffID == onlyStaffID));

        return exists ? await LoadShiftDtoAsync(shiftID) : null;
    }

    public async Task<List<CashierShiftDto>> GetShiftHistoryAsync(
        DateOnly? startDate, DateOnly? endDate, int? onlyStaffID)
    {
        var query = _db.CashierShifts.AsQueryable();

        if (onlyStaffID.HasValue)
            query = query.Where(s => s.StaffID == onlyStaffID.Value);

        if (startDate.HasValue)
        {
            var (utcStart, _) = _clock.ToUtcRange(startDate.Value, startDate.Value);
            query = query.Where(s => s.OpenedAt >= utcStart);
        }

        if (endDate.HasValue)
        {
            var (_, utcEndExclusive) = _clock.ToUtcRange(endDate.Value, endDate.Value);
            query = query.Where(s => s.OpenedAt < utcEndExclusive);
        }

        var shifts = await query
            .OrderByDescending(s => s.OpenedAt)
            .ToListAsync();

        var result = new List<CashierShiftDto>();
        foreach (var shift in shifts)
            result.Add(await LoadShiftDtoAsync(shift.ShiftID));

        return result;
    }

    public async Task<(CashMovementDto? movement, ErrorDto? error)> RecordCashMovementAsync(
        int shiftID, RecordCashMovementDto dto, int staffID, string? role)
    {
        var shift = await _db.CashierShifts.FindAsync(shiftID);
        if (shift == null)
            return (null, new ErrorDto { Message = "Shift not found." });

        if (shift.StaffID != staffID && !IsAdmin(role))
            return (null, new ErrorDto
            {
                Message = "You can only record cash movements on your own shift.",
                Code = "NOT_SHIFT_OWNER"
            });

        if (shift.Status == ShiftStatus.Closed)
            return (null, new ErrorDto { Message = "Cannot record cash movement on a closed shift." });

        if (!Enum.TryParse<CashMovementDirection>(
                dto.Direction, ignoreCase: true, out var direction)
            || !Enum.IsDefined(direction))
            return (null, new ErrorDto { Message = "Invalid direction. Use 'In' or 'Out'." });

        if (dto.Amount <= 0)
            return (null, new ErrorDto { Message = "Amount must be greater than zero." });

        if (string.IsNullOrWhiteSpace(dto.Reason))
            return (null, new ErrorDto { Message = "A reason is required for cash movements." });

        var movement = new CashMovement
        {
            ShiftID = shiftID,
            RecordedByStaffID = staffID,
            Direction = direction,
            Amount = dto.Amount,
            Reason = dto.Reason,
            RecordedAt = DateTime.UtcNow
        };

        _db.CashMovements.Add(movement);
        // Anchored to the (known) shift so the row is written in the same single save.
        _audit.Record(new AuditEntry(
            direction == CashMovementDirection.In ? AuditActions.CashMovementIn : AuditActions.CashMovementOut,
            "Shift", shiftID,
            $"Cash {direction.ToString().ToLowerInvariant()} {AuditEntry.Money(dto.Amount)} on shift #{shiftID}: {dto.Reason}")
        {
            Details = AuditEntry.D(("direction", direction.ToString()), ("amount", dto.Amount), ("reason", dto.Reason)),
            CorrelationType = "Shift", CorrelationId = shiftID
        });
        await _db.SaveChangesAsync();

        var staff = await _db.Staff.FindAsync(staffID);

        return (new CashMovementDto
        {
            CashMovementID = movement.CashMovementID,
            ShiftID = movement.ShiftID,
            Direction = movement.Direction.ToString(),
            Amount = movement.Amount,
            Reason = movement.Reason,
            RecordedByStaffName = staff!.Name,
            RecordedAt = movement.RecordedAt
        }, null);
    }

    private async Task<CashierShiftDto> LoadShiftDtoAsync(int shiftID)
    {
        var shift = await _db.CashierShifts
            .Include(s => s.Staff)
            .Include(s => s.CashMovements)
                .ThenInclude(m => m.RecordedByStaff)
            .Include(s => s.Payments)
            .Include(s => s.Refunds)
                .ThenInclude(r => r.Payment)
            .FirstOrDefaultAsync(s => s.ShiftID == shiftID);

        var cashSales = shift!.Payments
            .Where(p => p.PaymentMethod == PaymentMethod.Cash
                        && (p.PaymentStatus == PaymentStatus.Completed
                            || p.PaymentStatus == PaymentStatus.Refunded))
            .Sum(p => p.Amount);

        var cardSales = shift.Payments
            .Where(p => p.PaymentMethod == PaymentMethod.Card
                        && (p.PaymentStatus == PaymentStatus.Completed
                            || p.PaymentStatus == PaymentStatus.Refunded))
            .Sum(p => p.Amount);

        var qrSales = shift.Payments
            .Where(p => p.PaymentMethod == PaymentMethod.QR
                        && (p.PaymentStatus == PaymentStatus.Completed
                            || p.PaymentStatus == PaymentStatus.Refunded))
            .Sum(p => p.Amount);

        var cashIn = shift.CashMovements
            .Where(m => m.Direction == CashMovementDirection.In)
            .Sum(m => m.Amount);

        var cashOut = shift.CashMovements
            .Where(m => m.Direction == CashMovementDirection.Out)
            .Sum(m => m.Amount);

        var cashRefunds = shift.Refunds
            .Where(r => r.Payment.PaymentMethod == PaymentMethod.Cash)
            .Sum(r => r.Amount);

        var totalRefunds = shift.Refunds.Sum(r => r.Amount);

        return new CashierShiftDto
        {
            ShiftID = shift.ShiftID,
            StaffID = shift.StaffID,
            StaffName = shift.Staff.Name,
            OpenedAt = shift.OpenedAt,
            ClosedAt = shift.ClosedAt,
            OpeningCash = shift.OpeningCash,
            ClosingCash = shift.ClosingCash,
            ExpectedCash = shift.ExpectedCash,
            CashDifference = shift.CashDifference,
            Status = shift.Status.ToString(),
            Notes = shift.Notes,
            DifferenceReason = shift.DifferenceReason,
            TotalCashSales = cashSales,
            TotalCardSales = cardSales,
            TotalQRSales = qrSales,
            TotalSales = cashSales + cardSales + qrSales,
            TotalCashIn = cashIn,
            TotalCashOut = cashOut,
            TotalCashRefunds = cashRefunds,
            TotalRefunds = totalRefunds,
            CashMovements = shift.CashMovements
                .OrderBy(m => m.RecordedAt)
                .Select(m => new CashMovementDto
                {
                    CashMovementID = m.CashMovementID,
                    ShiftID = m.ShiftID,
                    Direction = m.Direction.ToString(),
                    Amount = m.Amount,
                    Reason = m.Reason,
                    RecordedByStaffName = m.RecordedByStaff.Name,
                    RecordedAt = m.RecordedAt
                }).ToList()
        };
    }
}
