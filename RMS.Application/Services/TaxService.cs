using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class TaxService : ITaxService
{
    private readonly RMSDbContext _db;
    private readonly IAuditService _audit;

    public TaxService(RMSDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<TaxSettingDto?> GetActiveTaxRateAsync()
    {
        var setting = await _db.TaxSettings
            .Include(ts => ts.CreatedByStaff)
            .FirstOrDefaultAsync(ts => ts.IsActive);

        return setting == null ? null : MapToDto(setting);
    }

    public async Task<List<TaxSettingDto>> GetTaxHistoryAsync()
    {
        return await _db.TaxSettings
            .Include(ts => ts.CreatedByStaff)
            .OrderByDescending(ts => ts.EffectiveFrom)
            .Select(ts => MapToDto(ts))
            .ToListAsync();
    }

    public async Task<TaxImpactDto> GetImpactAsync()
    {
        var open = _db.Orders.AsNoTracking().Where(o => o.PaidAt == null && o.CancelledAt == null);

        return new TaxImpactDto
        {
            OpenOrdersWithoutSnapshot = await open.CountAsync(o => o.TaxName == null),
            OpenOrdersWithSnapshot = await open.CountAsync(o => o.TaxName != null),
            PartiallyPaidOrdersWithoutSnapshot = await open.CountAsync(o =>
                o.TaxName == null &&
                o.Payments.Any(p => p.PaymentStatus == PaymentStatus.Completed
                                 || p.PaymentStatus == PaymentStatus.Refunded))
        };
    }

    public async Task<(TaxSettingDto? setting, ErrorDto? error)> SetTaxRateAsync(
        SetTaxRateDto dto, int staffID)
    {
        static ErrorDto Invalid(string message) => new() { Message = message, Code = "VALIDATION_ERROR" };

        if (dto.Rate < 0 || dto.Rate > 100)
            return (null, Invalid("Tax rate must be between 0 and 100."));

        if (string.IsNullOrWhiteSpace(dto.Name))
            return (null, Invalid("Tax setting name is required."));

        var name = dto.Name.Trim();
        if (name.Length > 100)
            return (null, Invalid("Tax setting name must be at most 100 characters."));

        if (decimal.Round(dto.Rate, 2) != dto.Rate)
            return (null, Invalid("Tax rate can have at most 2 decimal places."));

        // Deactivate whatever is currently active
        var current = await _db.TaxSettings.FirstOrDefaultAsync(ts => ts.IsActive);
        if (current != null)
        {
            current.IsActive = false;
            current.DeactivatedAt = DateTime.UtcNow;
        }

        // Insert a new active rate — preserving the old one as history
        var newSetting = new TaxSetting
        {
            Name = name,
            Rate = dto.Rate,
            IsActive = true,
            EffectiveFrom = DateTime.UtcNow,
            CreatedByStaffID = staffID
        };

        _db.TaxSettings.Add(newSetting);

        // Entity is the (known) previous setting when there is one, otherwise the new setting is unknown
        // until saved: anchor to "TaxSetting" with no id and keep old/new in Details (single save).
        _audit.Record(new AuditEntry(AuditActions.TaxRateChanged, "TaxSetting", current?.TaxSettingID,
            current == null
                ? $"Tax set to {name} {AuditEntry.Money(dto.Rate)}%"
                : $"Tax changed from {current.Name} {AuditEntry.Money(current.Rate)}% to {name} {AuditEntry.Money(dto.Rate)}%")
        {
            Details = AuditEntry.D(
                ("old", current == null ? null : new { name = current.Name, rate = current.Rate }),
                ("new", new { name, rate = dto.Rate }))
        });
        await _db.SaveChangesAsync();

        // Reload with staff nav for the response
        var loaded = await _db.TaxSettings
            .Include(ts => ts.CreatedByStaff)
            .FirstOrDefaultAsync(ts => ts.TaxSettingID == newSetting.TaxSettingID);

        return (MapToDto(loaded!), null);
    }

    private static TaxSettingDto MapToDto(TaxSetting ts) => new()
    {
        TaxSettingID = ts.TaxSettingID,
        Name = ts.Name,
        Rate = ts.Rate,
        IsActive = ts.IsActive,
        EffectiveFrom = ts.EffectiveFrom,
        DeactivatedAt = ts.DeactivatedAt,
        CreatedByStaffName = ts.CreatedByStaff.Name
    };
}