namespace RMS.Domain.DEntities;

// One row per tax rate change — the system keeps a full history of
// every rate that was ever active. Only one row can be IsActive = true
// at any moment. When an admin sets a new rate, the old one is
// deactivated (IsActive = false) and a new row is inserted. This means
// every historical payment can always be traced back to the exact rate
// that was in effect when it was processed.
public class TaxSetting
{
	public int TaxSettingID { get; set; }
	public string Name { get; set; } = string.Empty; // e.g. "Standard VAT"
	public decimal Rate { get; set; }                // e.g. 10.00 = 10%
	public bool IsActive { get; set; } = true;
	public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
	public DateTime? DeactivatedAt { get; set; }

	public int CreatedByStaffID { get; set; }
	public Staff CreatedByStaff { get; set; } = null!;
}