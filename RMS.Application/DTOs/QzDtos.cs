using System.ComponentModel.DataAnnotations;

namespace RMS.Application.DTOs;

public class QzCertificateDto
{
    public string Certificate { get; set; } = string.Empty;
}

public class QzSignRequestDto
{
    // The 64 hex characters QZ Tray asks to have signed. Empty is allowed through model
    // validation so the endpoint can answer it with its own error code.
    [Required(AllowEmptyStrings = true)]
    public string ToSign { get; set; } = string.Empty;
}

public class QzSignatureDto
{
    public string Signature { get; set; } = string.Empty;
}
