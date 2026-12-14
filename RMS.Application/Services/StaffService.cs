using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class StaffService : IStaffService
{
    public static readonly string[] AllowedRoles =
        { "Admin", "Cashier", "Waiter", "Kitchen Staff", "Storekeeper" };

    private static readonly Regex UsernamePattern = new("^[A-Za-z0-9._]{3,50}$", RegexOptions.Compiled);
    private static readonly Regex EmailPattern = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    private const int MaxNameLength = 100;
    private const int MaxPhoneLength = 30;
    private const int MaxEmailLength = 100;

    private readonly RMSDbContext _db;
    private readonly IStaffAccessCache _access;
    private readonly IStaffSessionRevoker _revoker;
    private readonly IAuditService _audit;
    private readonly ILoginLockoutService _lockout;

    public StaffService(RMSDbContext db, IStaffAccessCache access, IStaffSessionRevoker revoker,
        IAuditService audit, ILoginLockoutService lockout)
    {
        _db = db;
        _access = access;
        _revoker = revoker;
        _audit = audit;
        _lockout = lockout;
    }

    // Password reset / reactivation also end a lock. The main change is already saved, so a problem here
    // must not turn a successful change into an error.
    private async Task ClearLockoutQuietlyAsync(string username)
    {
        try { await _lockout.ClearAsync(username); }
        catch { /* the lock expires by itself; an Admin can also use unlock */ }
    }

    private static ErrorDto Err(string code, string message) => new() { Code = code, Message = message };

    private static string? CanonicalRole(string? role) =>
        AllowedRoles.FirstOrDefault(r => r.Equals(role?.Trim(), StringComparison.OrdinalIgnoreCase));

    private static string? NullIfBlank(string? s)
    {
        var t = s?.Trim();
        return string.IsNullOrEmpty(t) ? null : t;
    }

    private IQueryable<StaffDetailDto> Project(IQueryable<Staff> query)
    {
        var now = DateTime.UtcNow;
        var lockoutOn = _lockout.Enabled;
        // Staff usernames are letters, digits, dot and underscore (max 50), so LOWER(Username) is the key.
        return query.Select(s => new StaffDetailDto
        {
            LockedUntil = !lockoutOn ? null : _db.LoginLockouts
                .Where(l => l.UsernameKey == s.Username.ToLower() && l.LockedUntilUtc > now)
                .Select(l => l.LockedUntilUtc)
                .FirstOrDefault(),
            StaffID = s.StaffID,
            Name = s.Name,
            Username = s.Username,
            Phone = s.Phone,
            Email = s.Email,
            RoleName = s.Role.RoleName,
            IsActive = s.IsActive,
            MustChangePassword = s.MustChangePassword,
            CreatedAt = s.CreatedAt,
            LastLoginAt = _db.LoginLogs
                .Where(l => l.StaffID == s.StaffID && l.Status == LoginStatus.Success)
                .Max(l => (DateTime?)l.LoginTime)
        });
    }

    public async Task<(List<StaffDetailDto>? items, ErrorDto? error)> ListAsync(string? role, bool? isActive)
    {
        var query = _db.Staff.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(role))
        {
            var canonical = CanonicalRole(role);
            if (canonical == null)
                return (null, Err("INVALID_ROLE", $"Role must be one of: {string.Join(", ", AllowedRoles)}."));
            query = query.Where(s => s.Role.RoleName == canonical);
        }

        if (isActive.HasValue)
            query = query.Where(s => s.IsActive == isActive.Value);

        var items = await Project(query
                .OrderByDescending(s => s.IsActive)
                .ThenBy(s => s.Name)
                .ThenBy(s => s.StaffID))
            .ToListAsync();

        return (items, null);
    }

    public Task<StaffDetailDto?> GetAsync(int id) =>
        Project(_db.Staff.AsNoTracking().Where(s => s.StaffID == id)).FirstOrDefaultAsync();

    // Validates name / phone / email and returns the normalised values.
    private static ErrorDto? ValidateProfile(
        string? name, string? phone, string? email,
        out string cleanName, out string? cleanPhone, out string? cleanEmail)
    {
        cleanName = name?.Trim() ?? string.Empty;
        cleanPhone = NullIfBlank(phone);
        cleanEmail = NullIfBlank(email);

        if (cleanName.Length == 0)
            return Err("VALIDATION_ERROR", "Name is required.");
        if (cleanName.Length > MaxNameLength)
            return Err("VALIDATION_ERROR", $"Name must be at most {MaxNameLength} characters.");
        if (cleanPhone is { Length: > MaxPhoneLength })
            return Err("VALIDATION_ERROR", $"Phone must be at most {MaxPhoneLength} characters.");
        if (cleanEmail != null &&
            (cleanEmail.Length > MaxEmailLength || !EmailPattern.IsMatch(cleanEmail)))
            return Err("VALIDATION_ERROR", "Email is not a valid address.");
        return null;
    }

    public async Task<(StaffDetailDto? staff, ErrorDto? error)> CreateAsync(CreateStaffDto dto)
    {
        var profileError = ValidateProfile(dto.Name, dto.Phone, dto.Email,
            out var name, out var phone, out var email);
        if (profileError != null) return (null, profileError);

        var username = dto.Username?.Trim() ?? string.Empty;
        if (!UsernamePattern.IsMatch(username))
            return (null, Err("VALIDATION_ERROR",
                "Username must be 3-50 characters: letters, digits, dot or underscore."));

        var canonicalRole = CanonicalRole(dto.Role);
        if (canonicalRole == null)
            return (null, Err("INVALID_ROLE", $"Role must be one of: {string.Join(", ", AllowedRoles)}."));

        var passwordError = PasswordPolicy.Validate(dto.TemporaryPassword, username);
        if (passwordError != null) return (null, Err("WEAK_PASSWORD", passwordError));

        var role = await _db.Roles.FirstOrDefaultAsync(r => r.RoleName == canonicalRole);
        if (role == null)
            return (null, Err("INVALID_ROLE", "That role is not configured."));

        var lower = username.ToLower();
        if (await _db.Staff.AnyAsync(s => s.Username.ToLower() == lower))
            return (null, Err("USERNAME_TAKEN", "That username is already in use."));

        var now = DateTime.UtcNow;
        var staff = new Staff
        {
            Name = name,
            Username = username,
            Phone = phone,
            Email = email,
            RoleID = role.RoleID,
            IsActive = true,
            MustChangePassword = true,
            CreatedAt = now,
            PasswordChangedAt = now,
            PasswordHash = PasswordHasher.Hash(dto.TemporaryPassword!)
        };
        _db.Staff.Add(staff);

        // The audit row needs the new StaffID, so: save, record, save again, all in one transaction.
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Lost a race with another create of the same username (unique index).
            if (await _db.Staff.AnyAsync(s => s.Username.ToLower() == lower))
                return (null, Err("USERNAME_TAKEN", "That username is already in use."));
            throw;
        }

        _audit.Record(new AuditEntry(AuditActions.StaffCreated, "Staff", staff.StaffID,
            $"Created staff account '{username}' with role {canonicalRole}")
        {
            Details = AuditEntry.D(("username", username), ("name", name), ("role", canonicalRole))
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return (await GetAsync(staff.StaffID), null);
    }

    // Runs inside the caller's transaction. Locks the active admins so two concurrent
    // requests cannot both remove the last one.
    private async Task<bool> IsLastActiveAdminAsync(int staffId, int adminRoleId)
    {
        var activeAdminIds = await _db.Staff
            .FromSqlRaw(
                "SELECT * FROM Staff WITH (UPDLOCK, HOLDLOCK) WHERE RoleID = {0} AND IsActive = 1",
                adminRoleId)
            .AsNoTracking()
            .Select(s => s.StaffID)
            .ToListAsync();

        return activeAdminIds.Count == 1 && activeAdminIds[0] == staffId;
    }

    public async Task<(StaffDetailDto? staff, ErrorDto? error)> UpdateAsync(
        int id, UpdateStaffDto dto, int actingStaffId)
    {
        var staff = await _db.Staff.Include(s => s.Role).FirstOrDefaultAsync(s => s.StaffID == id);
        if (staff == null) return (null, Err("NOT_FOUND", "Staff member not found."));

        var profileError = ValidateProfile(dto.Name, dto.Phone, dto.Email,
            out var name, out var phone, out var email);
        if (profileError != null) return (null, profileError);

        var canonicalRole = CanonicalRole(dto.Role);
        if (canonicalRole == null)
            return (null, Err("INVALID_ROLE", $"Role must be one of: {string.Join(", ", AllowedRoles)}."));

        var roleChanges = !string.Equals(staff.Role.RoleName, canonicalRole, StringComparison.Ordinal);
        if (roleChanges && id == actingStaffId)
            return (null, Err("CANNOT_MODIFY_SELF", "You cannot change your own role."));

        Role? newRole = null;
        if (roleChanges)
        {
            newRole = await _db.Roles.FirstOrDefaultAsync(r => r.RoleName == canonicalRole);
            if (newRole == null) return (null, Err("INVALID_ROLE", "That role is not configured."));
        }

        var losesAdmin = roleChanges && staff.IsActive && staff.Role.RoleName == "Admin";

        await using var tx = losesAdmin ? await _db.Database.BeginTransactionAsync() : null;

        if (losesAdmin && await IsLastActiveAdminAsync(id, staff.RoleID))
            return (null, Err("LAST_ADMIN", "There must be at least one active Admin."));

        // Audit: name and role are recorded with before/after; phone and email only as "changed" (no values).
        var oldName = staff.Name;
        var oldRoleName = staff.Role.RoleName;
        var nameChanged = !string.Equals(oldName, name, StringComparison.Ordinal);
        var phoneChanged = !string.Equals(staff.Phone, phone, StringComparison.Ordinal);
        var emailChanged = !string.Equals(staff.Email, email, StringComparison.Ordinal);

        staff.Name = name;
        staff.Phone = phone;
        staff.Email = email;
        if (newRole != null)
        {
            staff.RoleID = newRole.RoleID;
            staff.Role = newRole;
        }

        if (nameChanged || phoneChanged || emailChanged)
        {
            var changed = new List<string>();
            if (nameChanged) changed.Add("name");
            if (phoneChanged) changed.Add("phone");
            if (emailChanged) changed.Add("email");
            _audit.Record(new AuditEntry(AuditActions.StaffUpdated, "Staff", id,
                $"Updated '{staff.Username}': {string.Join(", ", changed)} changed")
            {
                Details = AuditEntry.D(
                    ("name", nameChanged ? new { before = oldName, after = name } : null),
                    ("phoneChanged", phoneChanged),
                    ("emailChanged", emailChanged))
            });
        }
        if (roleChanges)
            _audit.Record(new AuditEntry(AuditActions.StaffRoleChanged, "Staff", id,
                $"Role of '{staff.Username}' changed from {oldRoleName} to {canonicalRole}")
            {
                Details = AuditEntry.D(("role", new { before = oldRoleName, after = canonicalRole }))
            });

        await _db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();

        _access.Evict(id);
        if (roleChanges) _revoker.RevokeConnections(id);

        return (await GetAsync(id), null);
    }

    public async Task<(StaffDetailDto? staff, ErrorDto? error)> SetActiveAsync(
        int id, bool isActive, int actingStaffId)
    {
        var staff = await _db.Staff.Include(s => s.Role).FirstOrDefaultAsync(s => s.StaffID == id);
        if (staff == null) return (null, Err("NOT_FOUND", "Staff member not found."));

        if (!isActive && id == actingStaffId)
            return (null, Err("CANNOT_MODIFY_SELF", "You cannot deactivate your own account."));

        if (staff.IsActive == isActive) return (await GetAsync(id), null);

        var losesAdmin = !isActive && staff.Role.RoleName == "Admin";

        await using var tx = losesAdmin ? await _db.Database.BeginTransactionAsync() : null;

        if (losesAdmin && await IsLastActiveAdminAsync(id, staff.RoleID))
            return (null, Err("LAST_ADMIN", "There must be at least one active Admin."));

        staff.IsActive = isActive;
        _audit.Record(new AuditEntry(
            isActive ? AuditActions.StaffActivated : AuditActions.StaffDeactivated, "Staff", id,
            $"{(isActive ? "Activated" : "Deactivated")} staff account '{staff.Username}'")
        {
            Details = AuditEntry.D(("role", staff.Role.RoleName))
        });
        await _db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();

        _access.Evict(id);
        if (!isActive) _revoker.RevokeConnections(id);
        if (isActive) await ClearLockoutQuietlyAsync(staff.Username);   // reactivation ends a lock

        return (await GetAsync(id), null);
    }

    public async Task<ErrorDto?> ResetPasswordAsync(int id, ResetStaffPasswordDto dto)
    {
        var staff = await _db.Staff.FirstOrDefaultAsync(s => s.StaffID == id);
        if (staff == null) return Err("NOT_FOUND", "Staff member not found.");

        var passwordError = PasswordPolicy.Validate(dto.TemporaryPassword, staff.Username);
        if (passwordError != null) return Err("WEAK_PASSWORD", passwordError);

        staff.PasswordHash = PasswordHasher.Hash(dto.TemporaryPassword!);
        staff.MustChangePassword = true;
        staff.PasswordChangedAt = DateTime.UtcNow;
        // No password data of any kind is recorded.
        _audit.Record(new AuditEntry(AuditActions.StaffPasswordReset, "Staff", id,
            $"Password of '{staff.Username}' was reset by an administrator"));
        await _db.SaveChangesAsync();

        // Old tokens are now stale (iat < PasswordChangedAt); drop open hub connections too.
        _access.Evict(id);
        _revoker.RevokeConnections(id);
        await ClearLockoutQuietlyAsync(staff.Username);   // a password reset ends a lock
        return null;
    }

    public async Task<(bool wasLocked, ErrorDto? error)> UnlockAsync(int id)
    {
        var staff = await _db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.StaffID == id);
        if (staff == null) return (false, Err("NOT_FOUND", "Staff member not found."));

        // The deletion and the audit row commit together. ExecuteDelete joins the open transaction.
        await using var tx = await _db.Database.BeginTransactionAsync();
        var wasLocked = await _lockout.ClearAsync(staff.Username);
        if (wasLocked)
        {
            _audit.Record(new AuditEntry(AuditActions.AccountUnlocked, "Staff", id,
                $"Account '{staff.Username}' was unlocked by an administrator"));
            await _db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        return (wasLocked, null);
    }
}
