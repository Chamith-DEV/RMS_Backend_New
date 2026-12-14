using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

// error.Code: DISCOUNT_NOT_FOUND, DISCOUNT_IN_USE, INVALID_DISCOUNT_CATEGORY,
// INVALID_DISCOUNT_TYPE, VALIDATION_ERROR.
public interface IDiscountService
{
    Task<List<DiscountDto>> GetAllAsync();
    Task<DiscountDto?> GetByIdAsync(int id);
    Task<(DiscountDto? discount, ErrorDto? error)> CreateAsync(CreateDiscountDto dto);
    Task<(DiscountDto? discount, ErrorDto? error)> UpdateAsync(int id, UpdateDiscountDto dto);
    Task<(DiscountDto? discount, ErrorDto? error)> ToggleActiveAsync(int id);
    Task<(bool success, ErrorDto? error)> DeleteAsync(int id);
}
