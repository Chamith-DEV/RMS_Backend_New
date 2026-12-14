using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RMS.API.Authorization;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Application.Services;

namespace RMS.API.Controllers;

// QZ Tray message signing. Only the roles whose screens print. No audit rows: this is called
// on every print. QZ Tray sends only a hash, so the server cannot see what it is approving.
[ApiController]
[Route("api/qz")]
[Authorize(Roles = RoleNames.AdminCashierKitchen)]
public class QzController : ControllerBase
{
    private readonly IQzSigningService _signing;

    public QzController(IQzSigningService signing)
    {
        _signing = signing;
    }

    // GET /api/qz/certificate
    [HttpGet("certificate")]
    [ProducesResponseType<QzCertificateDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public IActionResult GetCertificate()
    {
        var pem = _signing.GetCertificatePem();
        return pem == null ? NotConfigured() : Ok(new QzCertificateDto { Certificate = pem });
    }

    // POST /api/qz/sign   { "toSign": "<64 hex characters>" }
    [HttpPost("sign")]
    [EnableRateLimiting("QzSignRateLimit")]
    [ProducesResponseType<QzSignatureDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public IActionResult Sign(QzSignRequestDto request)
    {
        if (!QzSigningService.IsValidToSign(request.ToSign))
            return BadRequest(new ErrorDto
            {
                Message = "toSign must be 64 hexadecimal characters.",
                Code = "QZ_INVALID_REQUEST"
            });

        var signature = _signing.Sign(request.ToSign);
        return signature == null ? NotConfigured() : Ok(new QzSignatureDto { Signature = signature });
    }

    private ObjectResult NotConfigured() =>
        StatusCode(StatusCodes.Status503ServiceUnavailable, new ErrorDto
        {
            Message = "QZ Tray signing is not configured on the server.",
            Code = "QZ_SIGNING_NOT_CONFIGURED"
        });
}
