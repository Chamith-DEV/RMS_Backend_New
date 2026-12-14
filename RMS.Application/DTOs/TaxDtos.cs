namespace RMS.Application.DTOs;

public class TaxSettingDto
{
    public int TaxSettingID { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Rate { get; set; }
    public bool IsActive { get; set; }
    public DateTime EffectiveFrom { get; set; }
    public DateTime? DeactivatedAt { get; set; }
    public string CreatedByStaffName { get; set; } = string.Empty;
}

public class SetTaxRateDto
{
    public string Name { get; set; } = string.Empty;
    public decimal Rate { get; set; } // e.g. 10.00 means 10%
}
// How many bills a rate change would touch. Orders with a tax snapshot keep their own rate;
// only legacy open orders (no snapshot) follow the current rate until paid.
public class TaxImpactDto
{
    public int OpenOrdersWithoutSnapshot { get; set; }
    public int OpenOrdersWithSnapshot { get; set; }
    public int PartiallyPaidOrdersWithoutSnapshot { get; set; }
}
