namespace RMS.Domain.DEntities;

// One stretch of working time (clock in to clock out). Unrelated to the cash shift.
// All times are UTC. A person has at most one open session (ClockOutAt null).
public class WorkSession
{
    public const int NoteMaxLength = 200;   // the audit log keeps 200 characters per detail value

    public int WorkSessionID { get; set; }

    public int StaffID { get; set; }
    public Staff Staff { get; set; } = null!;

    public DateTime ClockInAt { get; set; }
    public DateTime? ClockOutAt { get; set; }

    // Who ended the session: the person, or the Admin who closed a forgotten one.
    public int? ClosedByStaffID { get; set; }
    public Staff? ClosedByStaff { get; set; }

    // Set by every Admin close or correction, so the change stays visible.
    public int? AdminChangedByStaffID { get; set; }
    public Staff? AdminChangedByStaff { get; set; }
    public DateTime? AdminChangedAt { get; set; }

    // The latest Admin note. Earlier notes are in the audit log.
    public string? Note { get; set; }
}
