using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace RMS.Application.Services;

public class AuthService : IAuthService
{
    // Hashed once; the value is never a real password. The work factor must match the one
    // used for real staff hashes (PasswordHasher.WorkFactor) or timing still differs.
    private static readonly string DummyPasswordHash =
        PasswordHasher.Hash(Guid.NewGuid().ToString("N"));

    private readonly RMSDbContext _db;
    private readonly IConfiguration _config;
    private readonly IStaffAccessCache _access;
    private readonly IAuditService _audit;
    private readonly ILoginLockoutService _lockout;

    // Used ONLY when LoginLockout:Enabled is false: every attempt is already in LoginLogs, so the audit log
    // gets ONE row per known username each time its failures in the window reach the threshold.
    // With lockout enabled the ACCOUNT_LOCKED event replaces it.
    private const int FailureThreshold = 5;
    private static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(15);

    // Longest username that can exist (see StaffService); longer attempts are cut before they are stored.
    private const int MaxUsernameAttemptedLength = 50;

    public AuthService(RMSDbContext db, IConfiguration config, IStaffAccessCache access,
        IAuditService audit, ILoginLockoutService lockout)
    {
        _db = db;
        _config = config;
        _access = access;
        _audit = audit;
        _lockout = lockout;
    }

    public async Task<LoginResult> LoginAsync(LoginRequestDto request, string? deviceInfo)
    {
        // Lock check FIRST, before the staff lookup and the password check, so a lock says nothing about a
        // password and looks the same for existing and unknown usernames. One primary-key read.
        var check = await _lockout.CheckAsync(request.Username);
        if (check.RetryAfterSeconds is int retryAfter)
            return new LoginResult(null, retryAfter);

        var staff = await _db.Staff
            .Include(s => s.Role)
            .FirstOrDefaultAsync(s => s.Username == request.Username);

        var attempted = request.Username ?? string.Empty;
        if (attempted.Length > MaxUsernameAttemptedLength)
            attempted = attempted[..MaxUsernameAttemptedLength];

        // Same LoginLog row shape whether the username exists or not —
        // StaffID stays null for a wrong username, which is exactly
        // why that field is nullable.
        var loginLog = new LoginLog
        {
            UsernameAttempted = attempted,
            DeviceInfo = deviceInfo,
            LoginTime = DateTime.UtcNow
        };

        // Always run a BCrypt verification — against a dummy hash when the username doesn't
        // exist — so response time doesn't reveal which usernames are real. The check also
        // runs for inactive accounts, for the same reason.
        var passwordOk = PasswordHasher.Verify(
            request.Password, staff?.PasswordHash ?? DummyPasswordHash);

        bool success = staff != null && staff.IsActive && passwordOk;

        if (!success)
        {
            loginLog.Status = LoginStatus.Failed;
            loginLog.StaffID = staff?.StaffID; // set even on failure IF the username was real but password was wrong
            _db.LoginLogs.Add(loginLog);
            await _db.SaveChangesAsync();

            // Counted for known AND unknown usernames alike (same cost, same behaviour).
            var outcome = await _lockout.RegisterFailureAsync(request.Username);

            // Tier B (best effort): unknown usernames are never audited; a failure here never affects login.
            if (staff != null)
            {
                if (_lockout.Enabled)
                {
                    if (outcome.Locked) await RecordLockAsync(staff, outcome);
                }
                else
                {
                    await RecordRepeatedFailureAsync(staff);
                }
            }
            return new LoginResult(null);
        }

        loginLog.Status = LoginStatus.Success;
        loginLog.StaffID = staff!.StaffID;
        _db.LoginLogs.Add(loginLog);
        await _db.SaveChangesAsync();

        // A successful sign-in resets the counter. Only touched when a row exists (so the normal case costs
        // nothing extra), and never allowed to fail the sign-in.
        if (check.RowExists)
        {
            try { await _lockout.ClearAsync(request.Username); }
            catch { /* a stale counter expires by itself; never fail a valid sign-in over it */ }
        }

        return new LoginResult(BuildResponse(staff));
    }

    // ONE row per lock (not per rejected attempt). The actor is the account being locked.
    private async Task RecordLockAsync(Staff staff, LockoutOutcome outcome)
    {
        try
        {
            var minutes = (int)Math.Round(outcome.LockDuration.TotalMinutes);
            await _audit.RecordBestEffortAsync(new AuditEntry(
                AuditActions.AccountLocked, "Staff", staff.StaffID,
                $"Account '{staff.Username}' locked for {minutes} minutes after repeated failed sign-ins")
            {
                Details = AuditEntry.D(
                    ("lockMinutes", minutes), ("lockCount", outcome.LockCount),
                    ("lockedUntilUtc", outcome.LockedUntilUtc?.ToString("o"))),
                ActorOverride = new AuditActor(staff.StaffID, staff.Username, staff.Role?.RoleName)
            });
        }
        catch
        {
            // Never let auditing affect a sign-in attempt.
        }
    }

    private async Task RecordRepeatedFailureAsync(Staff staff)
    {
        try
        {
            var since = DateTime.UtcNow - FailureWindow;
            var failures = await _db.LoginLogs.CountAsync(l =>
                l.StaffID == staff.StaffID && l.Status == LoginStatus.Failed && l.LoginTime >= since);

            if (failures != FailureThreshold) return;

            await _audit.RecordBestEffortAsync(new AuditEntry(
                AuditActions.LoginFailedRepeated, "Staff", staff.StaffID,
                $"{failures} failed sign-in attempts for '{staff.Username}' in {(int)FailureWindow.TotalMinutes} minutes")
            {
                // Count only; no password data. The actor is the account being attacked.
                Details = AuditEntry.D(("failures", failures), ("windowMinutes", (int)FailureWindow.TotalMinutes)),
                ActorOverride = new AuditActor(staff.StaffID, staff.Username, staff.Role?.RoleName)
            });
        }
        catch
        {
            // Never let auditing affect a sign-in attempt.
        }
    }

    private LoginResponseDto BuildResponse(Staff staff)
    {
        var token = GenerateToken(staff, out var expiresAt);

        return new LoginResponseDto
        {
            Token = token,
            ExpiresAt = expiresAt,
            MustChangePassword = staff.MustChangePassword,
            Staff = new StaffDto
            {
                StaffID = staff.StaffID,
                Name = staff.Name,
                Username = staff.Username,
                RoleName = staff.Role.RoleName,
                IsActive = staff.IsActive
            }
        };
    }

    public async Task<(LoginResponseDto? result, ErrorDto? error)> ChangePasswordAsync(
        int staffId, ChangePasswordDto dto)
    {
        var staff = await _db.Staff.Include(s => s.Role).FirstOrDefaultAsync(s => s.StaffID == staffId);
        if (staff == null || !staff.IsActive)
            return (null, new ErrorDto { Code = "NOT_FOUND", Message = "Account not found." });

        if (string.IsNullOrEmpty(dto.CurrentPassword) ||
            !PasswordHasher.Verify(dto.CurrentPassword, staff.PasswordHash))
            return (null, new ErrorDto
            {
                Code = "INVALID_CURRENT_PASSWORD",
                Message = "The current password is incorrect."
            });

        var policyError = PasswordPolicy.Validate(dto.NewPassword, staff.Username);
        if (policyError == null && PasswordHasher.Verify(dto.NewPassword!, staff.PasswordHash))
            policyError = "The new password must be different from the current one.";
        if (policyError != null)
            return (null, new ErrorDto { Code = "WEAK_PASSWORD", Message = policyError });

        staff.PasswordHash = PasswordHasher.Hash(dto.NewPassword!);
        staff.MustChangePassword = false;
        staff.PasswordChangedAt = DateTime.UtcNow;
        // No password data of any kind is recorded.
        _audit.Record(new AuditEntry(AuditActions.PasswordChanged, "Staff", staff.StaffID,
            $"'{staff.Username}' changed their own password"));
        await _db.SaveChangesAsync();

        // Evict before issuing: the new token must be validated against fresh data.
        _access.Evict(staffId);

        // Issued AFTER PasswordChangedAt was set; iat is whole seconds, compared at the
        // same precision, so this token is accepted even within the same second.
        return (BuildResponse(staff), null);
    }

    private string GenerateToken(Staff staff, out DateTime expiresAt)
    {
        var jwtKey = _config["Jwt:Key"]
            ?? throw new InvalidOperationException("Jwt:Key missing from config.");
        var jwtIssuer = _config["Jwt:Issuer"]
            ?? throw new InvalidOperationException("Jwt:Issuer missing from config.");
        var jwtAudience = _config["Jwt:Audience"]
            ?? throw new InvalidOperationException("Jwt:Audience missing from config.");
        var expiryMinutes = int.Parse(_config["Jwt:ExpiryMinutes"] ?? "480");

        expiresAt = DateTime.UtcNow.AddMinutes(expiryMinutes);

        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, staff.StaffID.ToString()),
            new Claim(ClaimTypes.Name, staff.Username),
            new Claim(ClaimTypes.Role, staff.Role.RoleName),
            // Whole-second issued-at; checked against Staff.PasswordChangedAt on every request.
            new Claim(JwtRegisteredClaimNames.Iat,
                DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(),
                ClaimValueTypes.Integer64)
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: jwtIssuer,
            audience: jwtAudience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}