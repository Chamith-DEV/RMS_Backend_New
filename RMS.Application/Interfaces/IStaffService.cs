using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

// error.Code: VALIDATION_ERROR, INVALID_ROLE, WEAK_PASSWORD, NOT_FOUND, USERNAME_TAKEN,
// CANNOT_MODIFY_SELF, LAST_ADMIN.
public interface IStaffService
{
    Task<(List<StaffDetailDto>? items, ErrorDto? error)> ListAsync(string? role, bool? isActive);
    Task<StaffDetailDto?> GetAsync(int id);
    Task<(StaffDetailDto? staff, ErrorDto? error)> CreateAsync(CreateStaffDto dto);
    Task<(StaffDetailDto? staff, ErrorDto? error)> UpdateAsync(int id, UpdateStaffDto dto, int actingStaffId);
    Task<(StaffDetailDto? staff, ErrorDto? error)> SetActiveAsync(int id, bool isActive, int actingStaffId);
    Task<ErrorDto?> ResetPasswordAsync(int id, ResetStaffPasswordDto dto);

    // Clears the failed-sign-in lock. wasLocked is false when the account had no active lock (still success).
    // error.Code: NOT_FOUND.
    Task<(bool wasLocked, ErrorDto? error)> UnlockAsync(int id);
}
