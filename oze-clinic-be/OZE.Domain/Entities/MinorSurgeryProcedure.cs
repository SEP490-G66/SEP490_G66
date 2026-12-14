namespace OZE.Domain.Entities
{
    // A procedure the surgery doctor did in the minor surgery room ("Nhổ răng khôn", "Răng 38", 1.500.000). It belongs
    // to the visit (appointment) and its minor surgery queue entry; once the surgery is finished its price is a line of
    // the visit invoice, paid at the desk with the rest of the visit.
    public class MinorSurgeryProcedure
    {
        public long Id { get; set; }
        public long AppointmentId { get; set; }
        public long QueueEntryId { get; set; }
        // The surgery doctor who recorded it
        public int StaffProfileId { get; set; }
        // Order in the table
        public int SortOrder { get; set; }
        // The catalog entry picked (null for a name the catalog lacks); Name is copied from it
        public int? ProcedureCatalogItemId { get; set; }
        public string Name { get; set; } = string.Empty;
        // What exactly was done ("Răng 38"), optional
        public string? Description { get; set; }
        // The catalog price for a catalog name, else typed by the doctor (0 = free)
        public decimal UnitPrice { get; set; }
        public DateTimeOffset CreatedAt { get; set; }

        public virtual Appointment Appointment { get; set; } = null!;
        public virtual QueueEntry QueueEntry { get; set; } = null!;
        public virtual StaffProfile StaffProfile { get; set; } = null!;
    }
}
