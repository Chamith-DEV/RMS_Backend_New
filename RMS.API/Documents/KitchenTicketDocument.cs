using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using RMS.Application.DTOs;

namespace RMS.API.Documents;


public class KitchenTicketDocument : IDocument
{
    private readonly KitchenTicketDto _ticket;
    private readonly ReceiptFormat _format;
    private readonly bool _isReprint; // NEW

    public KitchenTicketDocument(
        KitchenTicketDto ticket,
        ReceiptFormat format,
        bool isReprint = false) // NEW — default false for first print
    {
        _ticket = ticket;
        _format = format;
        _isReprint = isReprint;
    }

    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.Size(GetPageSize());
            page.Margin(GetMargin(), Unit.Millimetre);
            page.DefaultTextStyle(x =>
                x.FontFamily("Courier New").FontSize(GetBaseFontSize()));

            page.Content().Column(col =>
            {
                // ── REPRINT BANNER ──
                if (_isReprint)
                {
                    col.Item().AlignCenter()
                        .Background("#FFE7E7")
                        .Padding(3)
                        .Text("*** REPRINT ***")
                        .Bold().FontSize(GetHeaderFontSize())
                        .FontColor("#CC0000");
                    col.Item().PaddingVertical(2);
                }

                // ── KOT HEADER ──
                col.Item().AlignCenter().Text("MY RESTAURANT")
                    .Bold().FontSize(GetHeaderFontSize());
                col.Item().AlignCenter().Text("KITCHEN TICKET")
                    .Bold().FontSize(GetBaseFontSize());
                col.Item().PaddingVertical(2).LineHorizontal(1f);

                // ── KOT NUMBER — prominent ──
                col.Item().AlignCenter()
                    .Text($"KOT No: #{_ticket.DailyKOTNumber:D3}")
                    .Bold().FontSize(GetKOTFontSize());

                col.Item().AlignCenter()
                    .Text($"Order No: #{_ticket.DailyOrderNumber:D4}")
                    .Bold().FontSize(GetHeaderFontSize());

                col.Item().PaddingVertical(1).LineHorizontal(0.5f);

                // ── STATION BADGE ──
                col.Item().Background(
                    _ticket.Station == "Kitchen" ? "#FFE7A0" : "#A0D8FF")
                    .Padding(3).AlignCenter()
                    .Text($"STATION: {_ticket.Station.ToUpper()}")
                    .Bold().FontSize(GetHeaderFontSize());

                // ── ORDER META ──
                col.Item().PaddingTop(2).Row(row =>
                {
                    row.RelativeItem().Text("Order Type").Bold();
                    row.RelativeItem().AlignRight()
                        .Text(_ticket.OrderType.ToUpper());
                });

                if (_ticket.TableNumber != null)
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Text("Table").Bold();
                        row.RelativeItem().AlignRight()
                            .Text(_ticket.TableNumber)
                            .Bold().FontSize(GetHeaderFontSize());
                    });
                }

                col.Item().Row(row =>
                {
                    row.RelativeItem().Text("Time").Bold();
                    row.RelativeItem().AlignRight()
                        .Text(_ticket.SentAt.ToLocalTime()
                            .ToString("dd/MM/yyyy HH:mm:ss"));
                });

                col.Item().PaddingVertical(2).LineHorizontal(1.5f);

                // ── ITEMS ──
                int itemNum = 1;
                foreach (var item in _ticket.Items)
                {
                    if (item.IsVoided)
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem(3)
                                .Text($"[VOID] {item.MenuItemName}")
                                .FontColor("#CC0000").Bold()
                                .FontSize(GetBaseFontSize());
                            row.RelativeItem(1).AlignRight()
                                .Text($"x{item.Quantity}")
                                .FontColor("#CC0000")
                                .FontSize(GetBaseFontSize());
                        });
                    }
                    else
                    {
                        col.Item().Row(row =>
                        {
                            row.RelativeItem(3)
                                .Text($"{itemNum++}. {item.MenuItemName}")
                                .Bold().FontSize(GetItemFontSize());
                            row.RelativeItem(1).AlignRight()
                                .Text($"x{item.Quantity}")
                                .Bold().FontSize(GetItemFontSize());
                        });

                        foreach (var mod in item.Modifiers)
                        {
                            col.Item().PaddingLeft(6)
                                .Text($"+ {mod}")
                                .FontSize(GetBaseFontSize());
                        }

                        if (!string.IsNullOrEmpty(item.SpecialInstructions))
                        {
                            col.Item().PaddingLeft(6)
                                .Background("#FFFDE7").Padding(2)
                                .Text($"NOTE: {item.SpecialInstructions}")
                                .Italic().FontSize(GetBaseFontSize())
                                .FontColor("#8B6914");
                        }

                        col.Item().PaddingVertical(1);
                    }
                }

                col.Item().PaddingVertical(2).LineHorizontal(1.5f);

                // ── FOOTER ──
                col.Item().AlignCenter()
                    .Text($"KOT #{_ticket.DailyKOTNumber:D3} | ORDER #{_ticket.DailyOrderNumber:D4} | {_ticket.Station.ToUpper()}")
                    .FontSize(GetSmallFontSize()).FontColor("#888888");

                col.Item().AlignCenter()
                    .Text($"KOTID: {_ticket.KOTID} | Printed: {DateTime.Now:dd/MM/yyyy HH:mm:ss}")
                    .FontSize(GetSmallFontSize()).FontColor("#888888");

                if (_isReprint)
                {
                    col.Item().AlignCenter()
                        .Text("*** REPRINT ***")
                        .Bold().FontSize(GetSmallFontSize())
                        .FontColor("#CC0000");
                }
            });
        });
    }

    // Size helpers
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
        ReceiptFormat.Thermal80mm => 11f,
        ReceiptFormat.Thermal58mm => 9f,
        _ => 14f
    };
    private float GetKOTFontSize() => _format switch
    {
        ReceiptFormat.Thermal80mm => 16f,
        ReceiptFormat.Thermal58mm => 13f,
        _ => 20f
    };
    private float GetItemFontSize() => _format switch
    {
        ReceiptFormat.Thermal80mm => 10f,
        ReceiptFormat.Thermal58mm => 8f,
        _ => 12f
    };
    private float GetSmallFontSize() => _format switch
    {
        ReceiptFormat.Thermal80mm => 7f,
        ReceiptFormat.Thermal58mm => 6f,
        _ => 8f
    };
}