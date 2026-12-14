namespace RMS.Application.DTOs;

public class KitchenTicketDto
{
    public int KOTID { get; set; }
    public int DailyKOTNumber { get; set; }         // NEW
    public DateOnly KOTBusinessDate { get; set; }   // NEW
    public int OrderID { get; set; }
    public int DailyOrderNumber { get; set; }
    public string OrderType { get; set; } = string.Empty;
    public string? TableNumber { get; set; }
    public string Station { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime SentAt { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public DateTime? ReadyAt { get; set; }
    public string? AcceptedByStaffName { get; set; }
    public List<KitchenTicketItemDto> Items { get; set; } = new();
}

public class KitchenTicketItemDto
{
    public int OrderItemID { get; set; }
    public string MenuItemName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public string? SpecialInstructions { get; set; }
    public bool IsVoided { get; set; }
    public DateTime? VoidedAt { get; set; }
    // Shows modifier names so kitchen/bar knows exactly what to prepare
    public List<string> Modifiers { get; set; } = new();
}

// ---------------------------------------------------------------
// PRINT CLAIMS (see IPrintClaimService)
// ---------------------------------------------------------------

public enum PrintClaimKind
{
    Kot,
    Cancel,
    Void
}

public class PrintClaimRequestDto
{
    public string Kind { get; set; } = "Kot";
    public bool Manual { get; set; }
    // Void only: the voided item.
    public int OrderItemID { get; set; }
}

public class PrintClaimTokenDto
{
    public string Kind { get; set; } = "Kot";
    public string Token { get; set; } = string.Empty;
    public int OrderItemID { get; set; }
}

public class PrintClaimDto
{
    public int KOTID { get; set; }
    public string Kind { get; set; } = string.Empty;
    // 0 unless Kind is Void.
    public int OrderItemID { get; set; }
    // Printing, Printed or Unconfirmed
    public string State { get; set; } = string.Empty;
}
