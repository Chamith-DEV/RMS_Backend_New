using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

// Response set = signed in. Both null = wrong username or password (401).
// RetryAfterSeconds set = the username is temporarily locked (429); checked BEFORE the password, and
// the same for existing and unknown usernames.
public sealed record LoginResult(LoginResponseDto? Response, int? RetryAfterSeconds = null);

public interface IAuthService
{
    Task<LoginResult> LoginAsync(LoginRequestDto request, string? deviceInfo);

    // error.Code: VALIDATION_ERROR, INVALID_CURRENT_PASSWORD, WEAK_PASSWORD, NOT_FOUND.
    // On success returns a fresh token (the old one is invalidated by the password change).
    Task<(LoginResponseDto? result, ErrorDto? error)> ChangePasswordAsync(
        int staffId, ChangePasswordDto dto);
}
