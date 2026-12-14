namespace RMS.Domain.DEntities
{

    public class Supplier
    {
        public int SupplierID { get; set; }
        public const int NameMaxLength = 200;
        public const int ContactMaxLength = 100;
        public const int PhoneMaxLength = 30;
        public const int EmailMaxLength = 256;
        public const int AddressMaxLength = 500;
        public const int NotesMaxLength = 1000;

        public string Name { get; set; } = string.Empty;
        public string? ContactPerson { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? Address { get; set; }
        public string? Notes { get; set; }
        // Inactive suppliers keep their history but cannot be used for new work.
        public bool IsActive { get; set; } = true;

        public ICollection<InventoryItem> InventoryItems { get; set; } = new List<InventoryItem>();
        public ICollection<GRN> GRNs { get; set; } = new List<GRN>();
    }
}
