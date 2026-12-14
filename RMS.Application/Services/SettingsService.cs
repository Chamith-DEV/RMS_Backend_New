using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class SettingsService : ISettingsService
{
    private readonly RMSDbContext _db;
    private readonly IAuditService _audit;

    // Must match the RMS.API.Documents.ReceiptFormat enum names.
    public static readonly string[] AllowedFormats = { "Thermal80mm", "Thermal58mm", "A4" };

    private const int RestaurantNameMaxLength = 100;
    private const decimal MaxReservationFee = 99_999_999.99m;   // decimal(10,2)

    public SettingsService(RMSDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<RestaurantSettings> GetCurrentAsync()
    {
        return await _db.RestaurantSettings
                   .AsNoTracking()
                   .FirstOrDefaultAsync(s => s.Id == RestaurantSettings.SingletonId)
               ?? new RestaurantSettings();
    }

    public async Task<SettingsDto> GetAsync() => MapToDto(await GetCurrentAsync());

    public async Task<(SettingsDto? settings, ErrorDto? error)> UpdateAsync(
        UpdateSettingsDto dto, int staffID)
    {
        // Names only: Enum.TryParse would also accept "1" or "0".
        var modeName = MatchAllowed(dto.KitchenMode, Enum.GetNames<KitchenMode>());
        if (modeName == null)
            return (null, Validation(
                $"Invalid kitchenMode. Use {string.Join(" or ", Enum.GetNames<KitchenMode>())}."));

        var receiptFormat = MatchAllowed(dto.ReceiptFormat, AllowedFormats);
        if (receiptFormat == null)
            return (null, Validation(
                $"Invalid receiptFormat. Use {string.Join(", ", AllowedFormats)}."));

        var kotFormat = MatchAllowed(dto.KotFormat, AllowedFormats);
        if (kotFormat == null)
            return (null, Validation(
                $"Invalid kotFormat. Use {string.Join(", ", AllowedFormats)}."));

        var name = dto.RestaurantName?.Trim();
        if (string.IsNullOrEmpty(name))
            return (null, Validation("Restaurant name is required."));
        if (name.Length > RestaurantNameMaxLength)
            return (null, Validation(
                $"Restaurant name must be {RestaurantNameMaxLength} characters or fewer."));

        if (dto.ReservationFee is { } fee
            && (fee < 0 || fee > MaxReservationFee || decimal.Round(fee, 2) != fee))
            return (null, new ErrorDto
            {
                Message = "The reservation fee must be 0 or more, with at most 2 decimal places.",
                Code = "RESERVATION_FEE_INVALID"
            });

        var settings = await _db.RestaurantSettings
            .FirstOrDefaultAsync(s => s.Id == RestaurantSettings.SingletonId);
        if (settings == null)
        {
            settings = new RestaurantSettings { Id = RestaurantSettings.SingletonId };
            _db.RestaurantSettings.Add(settings);
        }

        var printFromServer = dto.PrintFromServer ?? settings.PrintFromServer;
        if (printFromServer && (receiptFormat == "A4" || kotFormat == "A4"))
            return (null, new ErrorDto
            {
                Message = "Server printing supports 80 mm and 58 mm paper only. Change the paper size or turn it off.",
                Code = "SERVER_PRINT_FORMAT_UNSUPPORTED"
            });

        // Audit: only the fields that actually change, with before/after (none of them is sensitive).
        var newMode = Enum.Parse<KitchenMode>(modeName);
        var changes = new Dictionary<string, object?>();
        void Diff<T>(string key, T before, T after)
        {
            if (!EqualityComparer<T>.Default.Equals(before, after))
                changes[key] = new { before, after };
        }
        Diff("kitchenMode", settings.KitchenMode.ToString(), modeName);
        Diff("autoPrintKot", settings.AutoPrintKot, dto.AutoPrintKot);
        Diff("autoPrintReceipt", settings.AutoPrintReceipt, dto.AutoPrintReceipt);
        Diff("restaurantName", settings.RestaurantName, name);
        Diff("receiptFormat", settings.ReceiptFormat, receiptFormat);
        Diff("kotFormat", settings.KotFormat, kotFormat);
        Diff("printFromServer", settings.PrintFromServer, printFromServer);
        var reservationFee = dto.ReservationFee ?? settings.ReservationFee;
        Diff("reservationFee", settings.ReservationFee, reservationFee);
        if (changes.Count > 0)
            _audit.Record(new AuditEntry(AuditActions.SettingsChanged, "RestaurantSettings",
                RestaurantSettings.SingletonId,
                $"Settings changed: {string.Join(", ", changes.Keys)}")
            {
                Details = changes
            });

        settings.KitchenMode = newMode;
        settings.AutoPrintKot = dto.AutoPrintKot;
        settings.AutoPrintReceipt = dto.AutoPrintReceipt;
        settings.RestaurantName = name;
        settings.ReceiptFormat = receiptFormat;
        settings.KotFormat = kotFormat;
        var turnedOff = settings.PrintFromServer && !printFromServer;
        settings.PrintFromServer = printFromServer;
        settings.ReservationFee = reservationFee;
        settings.UpdatedAt = DateTime.UtcNow;
        settings.UpdatedByStaffID = staffID;

        await _db.SaveChangesAsync();

        // Jobs not yet sent are dropped, so nothing prints later by surprise.
        if (turnedOff)
            await _db.PrintJobs.Where(j => j.Status == PrintJobStatus.Pending)
                .ExecuteUpdateAsync(u => u.SetProperty(j => j.Status, PrintJobStatus.Cancelled));

        return (MapToDto(settings), null);
    }

    // Case-insensitive match against the allowed names; returns the canonical spelling.
    private static string? MatchAllowed(string? value, IEnumerable<string> allowed)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return null;
        return allowed.FirstOrDefault(a => string.Equals(a, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    private static ErrorDto Validation(string message) =>
        new() { Message = message, Code = "VALIDATION_ERROR" };

    private static SettingsDto MapToDto(RestaurantSettings s) => new()
    {
        KitchenMode = s.KitchenMode.ToString(),
        AutoPrintKot = s.AutoPrintKot,
        AutoPrintReceipt = s.AutoPrintReceipt,
        RestaurantName = s.RestaurantName,
        ReceiptFormat = s.ReceiptFormat,
        KotFormat = s.KotFormat,
        PrintFromServer = s.PrintFromServer,
        ReservationFee = s.ReservationFee
    };
}
