using RMS.Application.DTOs;
using RMS.Domain.DEntities;

namespace RMS.Application.Interfaces;

public interface ISettingsService
{
    // Untracked copy of the settings row; defaults when the row is missing.
    Task<RestaurantSettings> GetCurrentAsync();

    Task<SettingsDto> GetAsync();

    Task<(SettingsDto? settings, ErrorDto? error)> UpdateAsync(UpdateSettingsDto dto, int staffID);
}
