namespace RMS.Application.DTOs;

public class LoginRequestDto
{
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

// 429 body when a username is temporarily locked. Identical for existing and unknown usernames.
public class LoginLockedDto : ErrorDto
{
    public int RetryAfterSeconds { get; set; }
}

public class LoginResponseDto
{
    public string Token { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public StaffDto Staff { get; set; } = null!;
    public bool MustChangePassword { get; set; }
}

// Never expose PasswordHash — this is the whole reason DTOs exist.
public class StaffDto
{
    public int StaffID { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}