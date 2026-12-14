using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

public interface ITaxService
{
    Task<TaxSettingDto?> GetActiveTaxRateAsync();
    Task<List<TaxSettingDto>> GetTaxHistoryAsync();
    // error.Code is VALIDATION_ERROR.
    Task<(TaxSettingDto? setting, ErrorDto? error)> SetTaxRateAsync(
        SetTaxRateDto dto, int staffID);
    Task<TaxImpactDto> GetImpactAsync();
}
