using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using RMS.Application.DTOs;

namespace RMS.API.Documents;

// QuestPDF requires a license setting — Community license is free.
// This is set once at app startup in Program.cs.
public class ReceiptDocument : IDocument
{
    private readonly ReceiptDto _receipt;
    private readonly ReceiptFormat _format;

    public ReceiptDocument(ReceiptDto receipt, ReceiptFormat format)
    {
        _receipt = receipt;
        _format = format;
    }

    public DocumentMetadata GetMetadata() => DocumentMetadata.Default;

    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            // Page size based on format
            page.Size(GetPageSize());
            page.Margin(GetMargin(), Unit.Millimetre);
            page.DefaultTextStyle(x => x.FontFamily("Courier New").FontSize(GetBaseFontSize()));

            page.Content().Column(col =>
            {
                // ── HEADER ──
                col.Item().AlignCenter().Text(_receipt.RestaurantName)
                    .Bold().FontSize(GetHeaderFontSize());

                col.Item().AlignCenter().Text(_receipt.InvoiceNumber)
                    .FontSize(GetBaseFontSize());

                col.Item().AlignCenter().Text(
                    _receipt.IssuedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm"))
                    .FontSize(GetBaseFontSize());

                col.Item().PaddingVertical(2).LineHorizontal(0.5f);

                // ── ORDER INFO ──
              
                col.Item().Row(row =>
                {
                    row.RelativeItem().Text("Order No.").Bold();
                    row.RelativeItem().AlignRight()
                        .Text($"#{_receipt.DailyOrderNumber:D4}")
                        .Bold().FontSize(GetHeaderFontSize());
                });

                col.Item().Row(row =>
                {
                    row.RelativeItem().Text("Ref#").Bold();
                    row.RelativeItem().AlignRight()
                        .Text($"{_receipt.OrderID}")
                        .FontSize(GetSmallFontSize()).FontColor("#888888");
                });

                if (_receipt.TableNumber != null)
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Text("Table").Bold();
                        row.RelativeItem().AlignRight().Text(_receipt.TableNumber);
                    });
                }

                if (_receipt.CustomerName != null)
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Text("Customer").Bold();
                        row.RelativeItem().AlignRight().Text(_receipt.CustomerName);
                    });
                }

                col.Item().Row(row =>
                {
                    row.RelativeItem().Text("Staff").Bold();
                    row.RelativeItem().AlignRight().Text(_receipt.ProcessedByStaffName);
                });

                col.Item().PaddingVertical(2).LineHorizontal(0.5f);

                // ── ITEMS ──
                col.Item().Text("ITEMS").Bold().FontSize(GetBaseFontSize());
                col.Item().PaddingVertical(1).LineHorizontal(0.5f);

                foreach (var item in _receipt.LineItems.Where(li => !li.IsVoided))
                {
                    // Item name and total on same line
                    col.Item().Row(row =>
                    {
                        row.RelativeItem(3).Text(
                            $"{item.MenuItemName} x{item.Quantity}")
                            .FontSize(GetBaseFontSize());
                        row.RelativeItem(1).AlignRight()
                            .Text(FormatAmount(item.LineTotal))
                            .FontSize(GetBaseFontSize());
                    });

                    // Unit price under the name if quantity > 1
                    if (item.Quantity > 1)
                    {
                        col.Item().PaddingLeft(4).Text(
                            $"@ {FormatAmount(item.UnitPrice)} each")
                            .FontSize(GetSmallFontSize()).FontColor("#666666");
                    }

                    // Modifiers
                    foreach (var mod in item.Modifiers)
                    {
                        col.Item().PaddingLeft(4).Row(row =>
                        {
                            row.RelativeItem(3).Text(
                                $"+ {mod.Name} x{mod.Quantity}")
                                .FontSize(GetSmallFontSize());
                            row.RelativeItem(1).AlignRight()
                                .Text(FormatAmount(mod.PriceAtOrder * mod.Quantity))
                                .FontSize(GetSmallFontSize());
                        });
                    }
                }

                // Show voided items clearly
                var voided = _receipt.LineItems.Where(li => li.IsVoided).ToList();
                if (voided.Any())
                {
                    col.Item().PaddingTop(2).Text("VOIDED").Bold()
                        .FontSize(GetSmallFontSize()).FontColor("#CC0000");
                    foreach (var item in voided)
                    {
                        col.Item().PaddingLeft(4).Text(
                            $"[VOID] {item.MenuItemName} x{item.Quantity}")
                            .FontSize(GetSmallFontSize()).FontColor("#CC0000");
                    }
                }

                col.Item().PaddingVertical(2).LineHorizontal(0.5f);

                // ── DISCOUNTS ──
                if (_receipt.Discounts.Any())
                {
                    col.Item().Text("DISCOUNTS").Bold().FontSize(GetSmallFontSize());
                    foreach (var disc in _receipt.Discounts)
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem(3).Text(disc.Name)
                                .FontSize(GetSmallFontSize());
                            row.RelativeItem(1).AlignRight()
                                .Text($"- {FormatAmount(disc.AmountApplied)}")
                                .FontSize(GetSmallFontSize());
                        });
                    }
                    col.Item().PaddingVertical(1).LineHorizontal(0.5f);
                }

                // ── TOTALS ──
                col.Item().Row(row =>
                {
                    row.RelativeItem().Text("Subtotal").Bold();
                    row.RelativeItem().AlignRight().Text(FormatAmount(_receipt.Subtotal));
                });

                if (_receipt.DiscountAmount > 0)
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Text("Discount").Bold();
                        row.RelativeItem().AlignRight()
                            .Text($"- {FormatAmount(_receipt.DiscountAmount)}");
                    });
                }

                col.Item().Row(row =>
                {
                    row.RelativeItem().Text(
                        $"Tax ({_receipt.TaxRate:F2}%)").Bold();
                    row.RelativeItem().AlignRight()
                        .Text(FormatAmount(_receipt.TaxAmount));
                });

                if (_receipt.ReservationFee > 0)
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Text("Reservation Fee").Bold();
                        row.RelativeItem().AlignRight()
                            .Text(FormatAmount(_receipt.ReservationFee));
                    });
                }

                col.Item().PaddingVertical(1).LineHorizontal(1f);

                col.Item().Row(row =>
                {
                    row.RelativeItem().Text("TOTAL").Bold()
                        .FontSize(GetHeaderFontSize());
                    row.RelativeItem().AlignRight()
                        .Text(FormatAmount(_receipt.GrandTotal)).Bold()
                        .FontSize(GetHeaderFontSize());
                });

                // ── THIS PAYMENT (split info) ──
                col.Item().Row(row =>
                {
                    row.RelativeItem().Text("This Payment").Bold();
                    row.RelativeItem().AlignRight()
                        .Text(FormatAmount(_receipt.PaymentAmount)).Bold();
                });

                col.Item().Row(row =>
                {
                    row.RelativeItem().Text(
                        $"Payment {_receipt.SplitPaymentIndex} of {_receipt.SplitPaymentCount} - {_receipt.PaymentMethod}")
                        .FontSize(GetSmallFontSize()).FontColor("#666666");
                });

                col.Item().Row(row =>
                {
                    row.RelativeItem().Text("Paid So Far");
                    row.RelativeItem().AlignRight()
                        .Text(FormatAmount(_receipt.AmountPaidToDate));
                });

                col.Item().Row(row =>
                {
                    row.RelativeItem().Text("Remaining Balance").Bold();
                    row.RelativeItem().AlignRight()
                        .Text(FormatAmount(_receipt.RemainingBalance)).Bold();
                });

                col.Item().Row(row =>
                {
                    row.RelativeItem().Text("Method").Bold();
                    row.RelativeItem().AlignRight().Text(_receipt.PaymentMethod);
                });

                if (_receipt.CashReceived is { } cashReceived && _receipt.ChangeDue is { } changeDue)
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Text("Cash received").Bold();
                        row.RelativeItem().AlignRight().Text(FormatAmount(cashReceived)).Bold();
                    });
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Text("Change").Bold();
                        row.RelativeItem().AlignRight().Text(FormatAmount(changeDue)).Bold();
                    });
                }

                // ── REFUNDS ──
                if (_receipt.Refunds.Any())
                {
                    col.Item().PaddingVertical(1).LineHorizontal(0.5f);
                    col.Item().Text("REFUNDS").Bold()
                        .FontSize(GetSmallFontSize()).FontColor("#CC0000");
                    foreach (var refund in _receipt.Refunds)
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem(2)
                                .Text(refund.RefundDate.ToLocalTime()
                                    .ToString("dd/MM HH:mm"))
                                .FontSize(GetSmallFontSize());
                            row.RelativeItem(1).AlignRight()
                                .Text($"- {FormatAmount(refund.Amount)}")
                                .FontSize(GetSmallFontSize()).FontColor("#CC0000");
                        });
                        if (refund.Reason != null)
                        {
                            col.Item().PaddingLeft(4).Text(refund.Reason)
                                .FontSize(GetSmallFontSize()).FontColor("#666666");
                        }
                    }

                    col.Item().PaddingVertical(1).LineHorizontal(0.5f);

                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Text("NET PAID").Bold();
                        row.RelativeItem().AlignRight()
                            .Text(FormatAmount(_receipt.NetPaid)).Bold();
                    });
                }

                col.Item().PaddingVertical(3).LineHorizontal(0.5f);

                // ── FOOTER ──
                col.Item().AlignCenter()
                    .Text("Thank you for dining with us!")
                    .FontSize(GetSmallFontSize()).Italic();

                col.Item().AlignCenter()
                    .Text(_receipt.InvoiceNumber)
                    .FontSize(GetSmallFontSize()).FontColor("#888888");

                col.Item().AlignCenter()
                    .Text(DateTime.UtcNow.ToLocalTime()
                        .ToString("dd/MM/yyyy HH:mm:ss"))
                    .FontSize(GetSmallFontSize()).FontColor("#888888");
            });
        });
    }

    // ── sizing helpers — different values per format ──

    private PageSize GetPageSize() => _format switch
    {
        ReceiptFormat.Thermal80mm => new PageSize(80, 297, Unit.Millimetre),
        ReceiptFormat.Thermal58mm => new PageSize(58, 297, Unit.Millimetre),
        _ => PageSizes.A4
    };

    private float GetMargin() => _format switch
    {
        ReceiptFormat.Thermal80mm => 4f,
        ReceiptFormat.Thermal58mm => 3f,
        _ => 15f
    };

    private float GetBaseFontSize() => _format switch
    {
        ReceiptFormat.Thermal80mm => 8f,
        ReceiptFormat.Thermal58mm => 7f,
        _ => 10f
    };

    private float GetHeaderFontSize() => _format switch
    {
        ReceiptFormat.Thermal80mm => 10f,
        ReceiptFormat.Thermal58mm => 9f,
        _ => 14f
    };

    private float GetSmallFontSize() => _format switch
    {
        ReceiptFormat.Thermal80mm => 7f,
        ReceiptFormat.Thermal58mm => 6f,
        _ => 8f
    };

    private static string FormatAmount(decimal amount) =>
        $"LKR {amount:N2}";
}

public enum ReceiptFormat
{
    Thermal80mm,
    Thermal58mm,
    A4
}