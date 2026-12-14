using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

public interface IShiftService
{
    Task<(CashierShiftDto? shift, string? error)> OpenShiftAsync(
        OpenShiftDto dto, int staffID);

    // error.Code is CASH_DIFFERENCE_REASON_REQUIRED when the counted cash differs from
    // the expected cash and no reason was given; nothing is saved in that case.
    Task<(CashierShiftDto? shift, ErrorDto? error)> CloseShiftAsync(
        int shiftID, CloseShiftDto dto, int staffID, string? role);

    // Read-only: shows what closing with closingCash would produce. Same rules as close.
    // error.Code is SHIFT_NOT_FOUND or NOT_SHIFT_OWNER for those cases.
    Task<(ShiftClosePreviewDto? preview, ErrorDto? error)> GetClosePreviewAsync(
        int shiftID, decimal closingCash, int staffID, string? role);

    // Every open shift, oldest first. The caller must be an Admin.
    Task<List<OpenShiftSummaryDto>> GetOpenShiftsAsync();

    Task<(CashierShiftDto? shift, string? error)> GetCurrentShiftAsync(
        int staffID);

    // onlyStaffID limits the result to that staff member's own shifts (null = all).
    Task<CashierShiftDto?> GetShiftByIdAsync(int shiftID, int? onlyStaffID);

    Task<List<CashierShiftDto>> GetShiftHistoryAsync(
        DateOnly? startDate, DateOnly? endDate, int? onlyStaffID);

    // error.Code is NOT_SHIFT_OWNER when the caller neither owns the shift nor is Admin.
    Task<(CashMovementDto? movement, ErrorDto? error)> RecordCashMovementAsync(
        int shiftID, RecordCashMovementDto dto, int staffID, string? role);
}
