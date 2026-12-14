using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using RMS.Application.DTOs;

namespace RMS.Application.Printing;

// A line-by-line port of the thermal builders in the frontend's src/lib/qzPrinter.ts, so server
// printing and browser (QZ) printing produce the same bytes. RMS.Tests/Printing/Golden holds the
// browser's output; change both together.
//
// Note: C# "\x1B..." escapes are variable length, so control characters are written as \u001B.
public static class EscPosRenderer
{
    private const string Init = "\u001B@";
    private const string AlignLeft = "\u001Ba\u0000";
    private const string AlignCenter = "\u001Ba\u0001";
    private const string AlignRight = "\u001Ba\u0002";
    private const string BoldOn = "\u001BE\u0001";
    private const string BoldOff = "\u001BE\u0000";
    private const string DoubleOn = "\u001D!\u0011";
    private const string DoubleOff = "\u001D!\u0000";
    private const string Cut = "\u001DV\u0000";

    // Characters per line (Font A) for each thermal paper size.
    public static int LineWidthFor(string format) => format == "Thermal58mm" ? 32 : 48;

    // ---------------------------------------------------------------
    // KITCHEN TICKET
    // ---------------------------------------------------------------

    public static byte[] KitchenTicket(KitchenTicketDto ticket, int width, string? restaurantName,
        bool isReprint, Func<DateTime, DateTime> toLocal)
    {
        var o = new StringBuilder();
        var kotNo = Pad(ticket.DailyKOTNumber, 3);
        var orderNo = Pad(ticket.DailyOrderNumber, 4);
        var station = ToAscii(ticket.Station).ToUpperInvariant();

        o.Append(Init);

        o.Append(AlignCenter).Append(BoldOn).Append(DoubleOn);
        o.Append(HeaderName(restaurantName)).Append('\n');
        o.Append(DoubleOff);
        o.Append("KITCHEN TICKET\n");
        if (isReprint) o.Append("** REPRINT **\n");
        o.Append(BoldOff);
        o.Append(Line('-', width)).Append('\n');

        o.Append(BoldOn).Append(DoubleOn);
        o.Append($"KOT No: #{kotNo}\n");
        o.Append($"Order No: #{orderNo}\n");
        o.Append(DoubleOff).Append(BoldOff);

        o.Append(Line('=', width)).Append('\n');
        o.Append(BoldOn);
        o.Append($"STATION: {station}\n");
        o.Append(BoldOff);
        o.Append(Line('=', width)).Append('\n');

        o.Append(AlignLeft);
        Row(o, "Order Type", OrderTypeLabel(ticket.OrderType), width);
        if (!string.IsNullOrEmpty(ticket.TableNumber)) Row(o, "Table", ticket.TableNumber, width);
        Row(o, "Sent Time", Time(toLocal(ticket.SentAt)), width);
        o.Append(Line('-', width)).Append('\n');

        o.Append(BoldOn);
        var number = 0;
        foreach (var item in ticket.Items)
        {
            number++;
            var name = ToAscii(item.MenuItemName);
            o.Append(item.IsVoided ? $"VOID {number}. {name}\n" : $"{number}. {name}\n");
            Row(o, "", $"x{item.Quantity}", width);

            foreach (var modifier in item.Modifiers)
                foreach (var line in Wrap($"+ {modifier}", width - 4))
                    o.Append("    ").Append(line).Append('\n');

            if (!string.IsNullOrEmpty(item.SpecialInstructions))
            {
                o.Append("    NOTE:\n");
                foreach (var line in Wrap(item.SpecialInstructions, width - 4))
                    o.Append("    ").Append(line).Append('\n');
            }

            if (item.IsVoided) o.Append("    ** VOIDED **\n");
            o.Append('\n');
        }
        o.Append(BoldOff);

        o.Append(Line('-', width)).Append('\n');
        o.Append(AlignCenter);
        o.Append($"KOT #{kotNo} | ORDER #{orderNo}\n");
        o.Append($"STATION: {station}\n");
        o.Append("\n\n\n");
        o.Append(Cut);

        return Bytes(o);
    }

    // ---------------------------------------------------------------
    // VOID SLIP: one item of a ticket the kitchen already has
    // ---------------------------------------------------------------

    public static byte[] VoidSlip(KitchenTicketDto ticket, KitchenTicketItemDto item, int width,
        string? restaurantName, Func<DateTime, DateTime> toLocal)
    {
        var o = new StringBuilder();
        var kotNo = Pad(ticket.DailyKOTNumber, 3);
        var orderNo = Pad(ticket.DailyOrderNumber, 4);

        o.Append(Init);

        o.Append(AlignCenter).Append(BoldOn);
        o.Append(HeaderName(restaurantName)).Append('\n');
        o.Append(Line('*', width)).Append('\n');
        o.Append(DoubleOn);
        o.Append("VOID\n");
        o.Append(DoubleOff);
        o.Append("DO NOT PREPARE\n");
        o.Append(Line('*', width)).Append('\n');

        o.Append(DoubleOn);
        o.Append($"Order No: #{orderNo}\n");
        o.Append(DoubleOff).Append(BoldOff);

        o.Append(AlignLeft);
        Row(o, "KOT No", $"#{kotNo}", width);
        Row(o, "Station", ToAscii(ticket.Station).ToUpperInvariant(), width);
        Row(o, "Order Type", OrderTypeLabel(ticket.OrderType), width);
        if (!string.IsNullOrEmpty(ticket.TableNumber)) Row(o, "Table", ticket.TableNumber, width);
        Row(o, "Void Time", Time(toLocal(item.VoidedAt ?? ticket.SentAt)), width);
        o.Append(Line('-', width)).Append('\n');

        o.Append(BoldOn);
        foreach (var line in Wrap(item.MenuItemName, width))
            o.Append(line).Append('\n');
        Row(o, "", $"x{item.Quantity}", width);
        foreach (var modifier in item.Modifiers)
            foreach (var line in Wrap($"+ {modifier}", width - 4))
                o.Append("    ").Append(line).Append('\n');
        o.Append(BoldOff);

        o.Append(Line('-', width)).Append('\n');
        o.Append(AlignCenter).Append(BoldOn);
        o.Append($"VOID - KOT #{kotNo}\n");
        o.Append(BoldOff);
        o.Append("\n\n\n");
        o.Append(Cut);

        return Bytes(o);
    }

    // ---------------------------------------------------------------
    // CANCELLATION SLIP
    // ---------------------------------------------------------------

    public static byte[] CancelledSlip(KitchenTicketDto ticket, int width, string? restaurantName,
        Func<DateTime, DateTime> toLocal)
    {
        var o = new StringBuilder();
        var kotNo = Pad(ticket.DailyKOTNumber, 3);
        var orderNo = Pad(ticket.DailyOrderNumber, 4);

        o.Append(Init);

        o.Append(AlignCenter).Append(BoldOn);
        o.Append(HeaderName(restaurantName)).Append('\n');
        o.Append(Line('*', width)).Append('\n');
        o.Append(DoubleOn);
        o.Append("CANCELLED\n");
        o.Append(DoubleOff);
        o.Append("DO NOT PREPARE\n");
        o.Append(Line('*', width)).Append('\n');

        o.Append(DoubleOn);
        o.Append($"KOT No: #{kotNo}\n");
        o.Append($"Order No: #{orderNo}\n");
        o.Append(DoubleOff).Append(BoldOff);

        o.Append(AlignLeft);
        Row(o, "Station", ToAscii(ticket.Station).ToUpperInvariant(), width);
        Row(o, "Order Type", OrderTypeLabel(ticket.OrderType), width);
        if (!string.IsNullOrEmpty(ticket.TableNumber)) Row(o, "Table", ticket.TableNumber, width);
        Row(o, "Sent Time", Time(toLocal(ticket.SentAt)), width);
        o.Append(Line('-', width)).Append('\n');

        foreach (var item in ticket.Items)
            Row(o, ToAscii(item.MenuItemName), $"x{item.Quantity}", width);

        o.Append(Line('-', width)).Append('\n');
        o.Append(AlignCenter).Append(BoldOn);
        o.Append($"CANCELLED KOT #{kotNo}\n");
        o.Append(BoldOff);
        o.Append("\n\n\n");
        o.Append(Cut);

        return Bytes(o);
    }

    // ---------------------------------------------------------------
    // RECEIPT (server values only: nothing is calculated here)
    // ---------------------------------------------------------------

    public static byte[] Receipt(ReceiptDto receipt, int width, Func<DateTime, DateTime> toLocal)
    {
        var o = new StringBuilder();
        var invoice = ToAscii(receipt.InvoiceNumber).Trim();
        if (invoice.Length == 0) invoice = $"Order #{receipt.DailyOrderNumber}";

        o.Append(Init);

        o.Append(AlignCenter).Append(BoldOn).Append(DoubleOn);
        o.Append(HeaderName(receipt.RestaurantName)).Append('\n');
        o.Append(DoubleOff);
        o.Append("RECEIPT\n");
        o.Append(BoldOff);
        o.Append(Line('-', width)).Append('\n');

        o.Append(AlignLeft);
        Row(o, "Invoice No", invoice, width);
        Row(o, "Order No", $"#{receipt.DailyOrderNumber}", width);
        Row(o, "Date", DateAndTime(toLocal(receipt.IssuedAt)), width);
        Row(o, "Order Type", OrderTypeLabel(receipt.OrderType), width);
        if (!string.IsNullOrEmpty(receipt.TableNumber)) Row(o, "Table", receipt.TableNumber, width);
        Row(o, "Payment", receipt.PaymentMethod, width);
        o.Append(Line('-', width)).Append('\n');

        foreach (var item in receipt.LineItems)
        {
            o.Append(BoldOn);
            o.Append(ToAscii(item.MenuItemName)).Append('\n');
            o.Append(BoldOff);
            Row(o, $"{item.Quantity} x {Money(item.UnitPrice)}", Money(item.LineTotal), width);

            foreach (var modifier in item.Modifiers)
                o.Append($"  + {ToAscii(modifier.Name)}")
                    .Append(modifier.Quantity > 1 ? $" x{modifier.Quantity}" : "")
                    .Append('\n');

            if (item.IsVoided) o.Append("  ** VOIDED **\n");
            o.Append('\n');
        }

        o.Append(Line('-', width)).Append('\n');
        Row(o, "Subtotal", Money(receipt.Subtotal), width);
        if (receipt.DiscountAmount > 0) Row(o, "Discount", $"-{Money(receipt.DiscountAmount)}", width);
        // The browser prints the number as JavaScript does: 15, not 15.00.
        var rate = receipt.TaxRate.ToString("0.############################", CultureInfo.InvariantCulture);
        Row(o, $"Tax ({rate}%)", Money(receipt.TaxAmount), width);
        if (receipt.ReservationFee > 0) Row(o, "Reservation Fee", Money(receipt.ReservationFee), width);
        o.Append(Line('=', width)).Append('\n');

        o.Append(BoldOn).Append(DoubleOn).Append(AlignCenter);
        o.Append("TOTAL\n");
        o.Append($"LKR {Money(receipt.GrandTotal)}\n");
        o.Append(DoubleOff).Append(BoldOff);

        if (!receipt.OrderFullyPaid)
        {
            o.Append(AlignLeft);
            o.Append(Line('-', width)).Append('\n');
            o.Append(BoldOn);
            Row(o, "Paid this payment", Money(receipt.PaymentAmount), width);
            Row(o, "Remaining balance", Money(receipt.RemainingBalance), width);
            o.Append(BoldOff);
        }

        if (receipt.CashReceived is { } cashReceived && receipt.ChangeDue is { } changeDue)
        {
            o.Append(AlignLeft);
            o.Append(Line('-', width)).Append('\n');
            // A split order that is now fully paid: say which part this cash was for.
            if (receipt.OrderFullyPaid && receipt.SplitPaymentCount > 1)
                Row(o, "Paid this payment", Money(receipt.PaymentAmount), width);
            o.Append(BoldOn);
            Row(o, "Cash received", Money(cashReceived), width);
            Row(o, "Change", Money(changeDue), width);
            o.Append(BoldOff);
        }

        if (receipt.Refunds.Count > 0)
        {
            o.Append(AlignLeft);
            o.Append(Line('-', width)).Append('\n');
            o.Append(BoldOn).Append("REFUNDS\n").Append(BoldOff);

            foreach (var refund in receipt.Refunds)
            {
                Row(o, "Refund", $"-{Money(refund.Amount)}", width);
                if (!string.IsNullOrEmpty(refund.Reason))
                    foreach (var line in Wrap($"Reason: {refund.Reason}", width))
                        o.Append(line).Append('\n');
            }

            Row(o, "Total Refunded", $"-{Money(receipt.TotalRefunded)}", width);
            Row(o, "Net Paid", Money(receipt.NetPaid), width);
        }

        o.Append('\n').Append(AlignCenter);
        o.Append("Thank you!\n");
        o.Append("Please visit us again.\n");
        o.Append('\n');
        o.Append(invoice).Append('\n');
        o.Append("\n\n\n");
        o.Append(Cut);

        return Bytes(o);
    }

    // ---------------------------------------------------------------
    // TEST PAGE
    // ---------------------------------------------------------------

    public static byte[] TestPage(string label, string printerName, string format)
    {
        var width = LineWidthFor(format);
        var o = new StringBuilder();

        o.Append(Init).Append(AlignCenter).Append(BoldOn).Append(DoubleOn);
        o.Append("RMS TEST PRINT\n");
        o.Append(DoubleOff).Append(BoldOff);
        o.Append(Line('-', width)).Append('\n');
        o.Append($"{ToAscii(label).ToUpperInvariant()} PRINTER\n");
        o.Append($"{ToAscii(printerName)}\n");
        o.Append($"{format} ({width} chars)\n");
        o.Append(Line('-', width)).Append('\n');
        o.Append(AlignLeft);
        o.Append("Left aligned text\n");
        Row(o, "Money sample", Money(1234.5m), width);
        o.Append(AlignCenter);
        o.Append("Center aligned text\n");
        o.Append(AlignRight);
        o.Append("Right aligned text\n");
        o.Append(AlignCenter);
        o.Append(Line('-', width)).Append('\n');
        o.Append("\n\n");
        o.Append(Cut);

        return Bytes(o);
    }

    // ---------------------------------------------------------------
    // HELPERS
    // ---------------------------------------------------------------

    // Thermal printers run in a single-byte code page: everything becomes printable ASCII.
    public static string ToAscii(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";

        string decomposed;
        try { decomposed = text.Normalize(NormalizationForm.FormKD); }
        catch (ArgumentException) { decomposed = text; } // unpaired surrogate

        var o = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (c is >= '̀' and <= 'ͯ') continue; // combining accents
            o.Append(c switch
            {
                '‘' or '’' => '\'',
                '“' or '”' => '"',
                '–' or '—' => '-',
                ' ' or ' ' or ' ' => ' ',
                '\n' => '\n',
                >= ' ' and <= '~' => c,
                _ => '?'
            });
        }
        return o.ToString();
    }

    private static string Money(decimal value)
    {
        var grouped = Math.Round(Math.Abs(value), 2, MidpointRounding.AwayFromZero)
            .ToString("#,##0.00", CultureInfo.InvariantCulture);
        return value < 0 ? $"-{grouped}" : grouped;
    }

    private static string Time(DateTime local) => local.ToString("HH':'mm", CultureInfo.InvariantCulture);

    private static string DateAndTime(DateTime local) =>
        local.ToString("dd'/'MM'/'yyyy', 'HH':'mm", CultureInfo.InvariantCulture);

    private static string Line(char c, int width) => new(c, width);

    private static void Row(StringBuilder o, string left, string right, int width)
    {
        var rightText = ToAscii(right);
        var maxLeft = Math.Max(0, width - rightText.Length - 1);
        var leftText = ToAscii(left);
        if (leftText.Length > maxLeft) leftText = leftText[..maxLeft];

        o.Append(leftText)
            .Append(' ', Math.Max(1, width - leftText.Length - rightText.Length))
            .Append(rightText)
            .Append('\n');
    }

    // Same word wrapping as the browser, including how it treats leading and trailing spaces.
    private static List<string> Wrap(string text, int width)
    {
        var lines = new List<string>();
        var current = "";

        foreach (var word in Regex.Split(ToAscii(text), "[ \n]+"))
        {
            if (current.Length == 0) { current = word; continue; }
            if (current.Length + 1 + word.Length <= width) current += $" {word}";
            else { lines.Add(current); current = word; }
        }

        if (current.Length > 0) lines.Add(current);
        return lines;
    }

    private static string Pad(int value, int size) =>
        value.ToString(CultureInfo.InvariantCulture).PadLeft(size, '0');

    private static string OrderTypeLabel(string orderType) => orderType == "DineIn" ? "DINE-IN" : "TAKEAWAY";

    private static string HeaderName(string? restaurantName)
    {
        var name = ToAscii(restaurantName).Trim();
        return name.Length == 0 ? "RESTAURANT" : name;
    }

    private static byte[] Bytes(StringBuilder o) => Encoding.ASCII.GetBytes(o.ToString());
}
