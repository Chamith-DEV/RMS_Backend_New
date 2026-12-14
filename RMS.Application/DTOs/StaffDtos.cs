namespace RMS.Application.DTOs;

// Property names follow the existing StaffDto / LoginResponseDto (Name, RoleName).
// Never expose PasswordHash.
public class StaffDetailDto
{
    public int StaffID { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string RoleName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public bool MustChangePassword { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }

    // UTC. Set only while the account is temporarily locked after repeated failed sign-ins; otherwise null.
    // An Admin can clear it with POST /api/staff/{id}/unlock.
    public DateTime? LockedUntil { get; set; }
}

// Request strings are nullable on purpose: a missing field reaches the service and
// returns the standard {message, code} error instead of the framework's default shape.
public class CreateStaffDto
{
    public string? Name { get; set; }
    public string? Username { get; set; }
    public string? Role { get; set; }
    public string? TemporaryPassword { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
}

public class UpdateStaffDto
{
    public string? Name { get; set; }
    public string? Role { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
}

// bool? so an omitted field is rejected instead of silently meaning "false" (deactivate).
public class SetStaffActiveDto
{
    public bool? IsActive { get; set; }
}

public class ResetStaffPasswordDto
{
    public string? TemporaryPassword { get; set; }
}

public class ChangePasswordDto
{
    public string? CurrentPassword { get; set; }
    public string? NewPassword { get; set; }
}
