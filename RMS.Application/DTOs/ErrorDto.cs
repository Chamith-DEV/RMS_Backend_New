namespace RMS.Application.DTOs;

// Standard error response used across the API.
// Message is always present and human-readable.
// Code is optional — only set on business errors where the
// frontend needs to distinguish the specific failure reason
// and show a tailored message or take a specific action.
public class ErrorDto
{
    public string Message { get; set; } = string.Empty;
    public string? Code { get; set; }
}