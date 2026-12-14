using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class SupplierService : ISupplierService
{
    private readonly RMSDbContext _db;
    private readonly IAuditService _audit;

    public SupplierService(RMSDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<List<SupplierDto>> GetAllAsync() =>
        (await _db.Suppliers.AsNoTracking().OrderBy(s => s.Name).ToListAsync()).Select(ToDto).ToList();

    public async Task<(SupplierDto? supplier, ErrorDto? error)> CreateAsync(CreateSupplierDto dto)
    {
        var (values, error) = await ValidateAsync(dto, existingId: null);
        if (error != null) return (null, error);

        var supplier = new Supplier { IsActive = true };
        Apply(supplier, values!);
        _db.Suppliers.Add(supplier);

        // The audit row needs the new id: save, record, save again, in one transaction.
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (SqlErrors.IsUniqueViolation(ex))
        {
            return (null, NameTaken(supplier.Name));   // two people added the same name at once
        }

        _audit.Record(new AuditEntry(AuditActions.SupplierCreated, "Supplier", supplier.SupplierID,
            $"Added supplier \"{supplier.Name}\"")
        {
            Details = AuditEntry.D(("name", supplier.Name), ("contactPerson", supplier.ContactPerson),
                ("phone", supplier.Phone), ("email", supplier.Email))
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return (ToDto(supplier), null);
    }

    public async Task<(SupplierDto? supplier, ErrorDto? error)> UpdateAsync(int id, CreateSupplierDto dto)
    {
        var supplier = await _db.Suppliers.FirstOrDefaultAsync(s => s.SupplierID == id);
        if (supplier == null) return (null, NotFound());

        var (values, error) = await ValidateAsync(dto, existingId: id);
        if (error != null) return (null, error);

        var before = Fields(supplier);
        var oldName = supplier.Name;
        Apply(supplier, values!);

        var changes = Fields(supplier)
            .Where(field => !Equals(before[field.Key], field.Value))
            .ToDictionary(field => field.Key, field => (object?)new { before = before[field.Key], after = field.Value });
        if (changes.Count == 0) return (ToDto(supplier), null);

        _audit.Record(new AuditEntry(AuditActions.SupplierUpdated, "Supplier", id,
            $"Edited supplier \"{oldName}\": {string.Join(", ", changes.Keys)}")
        {
            Details = changes
        });

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (SqlErrors.IsUniqueViolation(ex))
        {
            return (null, NameTaken(supplier.Name));
        }

        return (ToDto(supplier), null);
    }

    public async Task<(SupplierDto? supplier, ErrorDto? error)> SetActiveAsync(int id, bool active)
    {
        var supplier = await _db.Suppliers.FirstOrDefaultAsync(s => s.SupplierID == id);
        if (supplier == null) return (null, NotFound());
        if (supplier.IsActive == active) return (ToDto(supplier), null);

        supplier.IsActive = active;
        _audit.Record(new AuditEntry(
            active ? AuditActions.SupplierActivated : AuditActions.SupplierDeactivated, "Supplier", id,
            $"{(active ? "Activated" : "Deactivated")} supplier \"{supplier.Name}\""));
        await _db.SaveChangesAsync();

        return (ToDto(supplier), null);
    }

    // ---------------------------------------------------------------

    // Trims everything; blank optional fields become null.
    private async Task<(CreateSupplierDto? values, ErrorDto? error)> ValidateAsync(
        CreateSupplierDto dto, int? existingId)
    {
        static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        var values = new CreateSupplierDto
        {
            Name = Clean(dto.Name),
            ContactPerson = Clean(dto.ContactPerson),
            Phone = Clean(dto.Phone),
            Email = Clean(dto.Email),
            Address = Clean(dto.Address),
            Notes = Clean(dto.Notes)
        };

        if (values.Name == null)
            return (null, Error("SUPPLIER_NAME_REQUIRED", "Supplier name is required."));

        foreach (var (label, value, max) in new[]
                 {
                     ("Name", values.Name, Supplier.NameMaxLength),
                     ("Contact person", values.ContactPerson, Supplier.ContactMaxLength),
                     ("Phone", values.Phone, Supplier.PhoneMaxLength),
                     ("Email", values.Email, Supplier.EmailMaxLength),
                     ("Address", values.Address, Supplier.AddressMaxLength),
                     ("Notes", values.Notes, Supplier.NotesMaxLength)
                 })
        {
            if (value?.Length > max)
                return (null, Error("SUPPLIER_FIELD_TOO_LONG", $"{label} must be {max} characters or fewer."));
        }

        if (values.Email != null && !Regex.IsMatch(values.Email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
            return (null, Error("SUPPLIER_EMAIL_INVALID", "Enter a valid email address."));

        // Compared trimmed and ignoring case, whatever the database collation does.
        var wanted = values.Name.ToUpper();
        var taken = await _db.Suppliers.AnyAsync(s =>
            s.SupplierID != (existingId ?? 0) && s.Name.Trim().ToUpper() == wanted);

        return taken ? (null, NameTaken(values.Name)) : (values, null);
    }

    private static void Apply(Supplier supplier, CreateSupplierDto values)
    {
        supplier.Name = values.Name!;
        supplier.ContactPerson = values.ContactPerson;
        supplier.Phone = values.Phone;
        supplier.Email = values.Email;
        supplier.Address = values.Address;
        supplier.Notes = values.Notes;
    }

    private static Dictionary<string, string?> Fields(Supplier s) => new()
    {
        ["name"] = s.Name,
        ["contactPerson"] = s.ContactPerson,
        ["phone"] = s.Phone,
        ["email"] = s.Email,
        ["address"] = s.Address,
        ["notes"] = s.Notes
    };

    private static SupplierDto ToDto(Supplier s) => new()
    {
        SupplierID = s.SupplierID,
        Name = s.Name,
        ContactPerson = s.ContactPerson,
        Phone = s.Phone,
        Email = s.Email,
        Address = s.Address,
        Notes = s.Notes,
        IsActive = s.IsActive
    };

    private static ErrorDto Error(string code, string message) => new() { Code = code, Message = message };
    private static ErrorDto NotFound() => Error("SUPPLIER_NOT_FOUND", "Supplier not found.");
    private static ErrorDto NameTaken(string name) =>
        Error("SUPPLIER_NAME_TAKEN", $"A supplier named \"{name}\" already exists.");
}
