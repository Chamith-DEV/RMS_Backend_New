using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }

    [HttpPost("login")]
    [EnableRateLimiting("LoginRateLimit")]
    [ProducesResponseType<LoginResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Login(LoginRequestDto request)
    {
        var deviceInfo = Request.Headers.UserAgent.ToString();
        var result = await _authService.LoginAsync(request, deviceInfo);

        // Temporarily locked username (existing or not: the answer is identical).
        if (result.RetryAfterSeconds is int retryAfter)
        {
            Response.Headers.RetryAfter = retryAfter.ToString();
            return StatusCode(StatusCodes.Status429TooManyRequests, new LoginLockedDto
            {
                Message = "Too many attempts, try again later.",
                Code = "LOGIN_TEMPORARILY_LOCKED",
                RetryAfterSeconds = retryAfter
            });
        }

        if (result.Response == null)
            return Unauthorized(new { message = "Invalid username or password." });

        return Ok(result.Response);
    }

    // POST /api/auth/change-password   { "currentPassword": "...", "newPassword": "..." }
    // Allowed while MustChangePassword is set. Returns a fresh token; the old one stops working.
    [HttpPost("change-password")]
    [Authorize]
    [EnableRateLimiting("PasswordChangeRateLimit")]
    [ProducesResponseType<LoginResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ChangePassword(ChangePasswordDto dto)
    {
        var staffId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        var (result, error) = await _authService.ChangePasswordAsync(staffId, dto);

        if (error != null)
            return error.Code == "NOT_FOUND" ? NotFound(error) : BadRequest(error);

        return Ok(result);
    }
}