using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using RMS.API.Documents;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ReceiptsController : ControllerBase
{
    private readonly IReceiptService _receiptService;
    private readonly ISettingsService _settingsService;

    private readonly ICashTenderMemory _tenders;

    public ReceiptsController(IReceiptService receiptService, ISettingsService settingsService,
        ICashTenderMemory tenders)
    {
        _tenders = tenders;
        _receiptService = receiptService;
        _settingsService = settingsService;
    }

    // GET /api/receipts/{paymentId}
    // Returns the raw receipt DTO — frontend uses this for
    // display in browser / building its own print layout.
    [HttpGet("{paymentId}")]
    [ProducesResponseType<ReceiptDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetReceipt(int paymentId, [FromQuery] bool withCash = false)
    {
        var (receipt, error) = await _receiptService.GetReceiptAsync(paymentId);
        if (error != null) return BadRequest(new { message = error });
        if (receipt == null) return NotFound();
        if (withCash) AddCash(receipt);
        return Ok(receipt);
    }

    // Cash received and change for the print made at payment time. The server supplies them; when it
    // no longer has them the receipt is simply returned without.
    private void AddCash(ReceiptDto receipt)
    {
        if (_tenders.Find(receipt.ReceiptID) is not { } tender) return;
        receipt.CashReceived = tender.CashReceived;
        receipt.ChangeDue = tender.ChangeDue;
    }

    // GET /api/receipts/{paymentId}/pdf?format=Thermal80mm|Thermal58mm|A4
    // Returns a backend-generated PDF receipt — authoritative,
    // tamper-proof, ready for direct printing.
    // Without ?format the ReceiptFormat from restaurant settings is used.
    [HttpGet("{paymentId}/pdf")]
    [ProducesResponseType<Stream>(StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetReceiptPdf(
        int paymentId,
        [FromQuery] string? format = null,
        [FromQuery] bool withCash = false)
    {
        var (receipt, error) = await _receiptService.GetReceiptAsync(paymentId);
        if (error != null) return BadRequest(new { message = error });
        if (receipt == null) return NotFound();
        if (withCash) AddCash(receipt);

        if (string.IsNullOrEmpty(format))
            format = (await _settingsService.GetCurrentAsync()).ReceiptFormat;

        if (!Enum.TryParse<ReceiptFormat>(format, ignoreCase: true, out var receiptFormat)
            || !Enum.IsDefined(receiptFormat))
            return BadRequest(new
            {
                message = "Invalid format. Use Thermal80mm, Thermal58mm, or A4."
            });

        var document = new ReceiptDocument(receipt, receiptFormat);
        var pdf = document.GeneratePdf();

        return File(
            pdf,
            "application/pdf",
            $"{receipt.InvoiceNumber}_{format}.pdf"
        );
    }

    // GET /api/receipts/{paymentId}/print
    // Convenience alias — same as /pdf (default format from restaurant settings)
    // for POS terminals that always use the same format.
    [HttpGet("{paymentId}/print")]
    [ProducesResponseType<Stream>(StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> PrintReceipt(
        int paymentId,
        [FromQuery] string? format = null)
    {
        return await GetReceiptPdf(paymentId, format);
    }
}