using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

// The one place customers are looked up by phone, validated and created, shared by
// CustomerService and ReservationService so the phone rules apply on every path.
internal static class CustomerRegistration
{
    public const string PhoneExistsMessage = "A customer with this phone number already exists.";
    public const string OtherPhoneExistsMessage = "Another customer with this phone number already exists.";

    public const int MaxName = 100;
    public const int MaxPhone = 30; // matches the Customers.Phone column
    public const int MaxEmail = 100;

    private static readonly Regex EmailPattern = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    public static ErrorDto PhoneTaken(string message = PhoneExistsMessage) =>
        new() { Code = "CUSTOMER_PHONE_TAKEN", Message = message };

    public static ErrorDto Invalid(string message) =>
        new() { Code = "VALIDATION_ERROR", Message = message };

    // Phones are stored and compared with ALL whitespace removed.
    public static string NormalizePhone(string phone) =>
        string.Concat(phone.Where(c => !char.IsWhiteSpace(c)));

    // Finds a customer by normalised phone. TRANSITION FALLBACK: rows saved before phones were
    // normalised may still contain plain spaces, so a second pass compares them with spaces
    // removed. Remove the fallback once CUSTOMER_PHONE_CHECK.sql shows no phones with whitespace.
    public static async Task<Customer?> FindByPhoneAsync(
        RMSDbContext db, string phone, int excludeCustomerId = 0)
    {
        var normalised = NormalizePhone(phone);

        var exact = await db.Customers.FirstOrDefaultAsync(
            c => c.Phone == normalised && c.CustomerID != excludeCustomerId);
        if (exact != null) return exact;

        return await db.Customers.FirstOrDefaultAsync(
            c => c.Phone.Replace(" ", "") == normalised && c.CustomerID != excludeCustomerId);
    }

    // Shared validation for create and update. Original checks and messages come first.
    public static ErrorDto? Validate(
        string? name, string? phone, string? email,
        out string cleanName, out string cleanPhone, out string? cleanEmail)
    {
        cleanName = name?.Trim() ?? string.Empty;
        cleanPhone = phone == null ? string.Empty : NormalizePhone(phone);
        cleanEmail = string.IsNullOrWhiteSpace(email) ? null : email.Trim();

        if (cleanName.Length == 0)
            return Invalid("Customer name is required.");
        if (cleanPhone.Length == 0)
            return Invalid("Phone number is required.");

        if (cleanName.Length > MaxName)
            return Invalid($"Customer name must be at most {MaxName} characters.");
        if (cleanPhone.Length > MaxPhone)
            return Invalid($"Phone number must be at most {MaxPhone} characters.");
        if (cleanEmail != null &&
            (cleanEmail.Length > MaxEmail || !EmailPattern.IsMatch(cleanEmail)))
            return Invalid("Email is not a valid address.");

        return null;
    }

    // Validates, checks the phone is unused, and saves. The unique index on Customers.Phone
    // is the final guard, so a concurrent duplicate is reported the same way.
    public static async Task<(Customer? customer, ErrorDto? error)> CreateAsync(
        RMSDbContext db, CreateCustomerDto dto)
    {
        var invalid = Validate(dto.Name, dto.Phone, dto.Email,
            out var name, out var phone, out var email);
        if (invalid != null) return (null, invalid);

        if (await FindByPhoneAsync(db, phone) != null)
            return (null, PhoneTaken());

        var customer = new Customer
        {
            Name = name,
            Email = email,
            Phone = phone,
            CreatedAt = DateTime.UtcNow
        };

        db.Customers.Add(customer);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (SqlErrors.IsUniqueViolation(ex))
        {
            db.Entry(customer).State = EntityState.Detached;
            return (null, PhoneTaken());
        }

        return (customer, null);
    }
}
