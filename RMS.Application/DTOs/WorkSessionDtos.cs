namespace RMS.Application.DTOs;

public class WorkSessionDto
{
    public int WorkSessionID { get; set; }
    public int StaffID { get; set; }
    public string StaffName { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;

    // UTC.
    public DateTime ClockInAt { get; set; }
    public DateTime? ClockOutAt { get; set; }

    // The restaurant date of the clock in: the day the session counts on.
    public DateOnly Date { get; set; }

    // Whole minutes; null while the session is running.
    public int? Minutes { get; set; }

    // Longer than WorkSessionService.LongAfter (running or finished).
    public bool IsLong { get; set; }

    public bool ChangedByAdmin { get; set; }
    public string? AdminChangedByName { get; set; }
    public DateTime? AdminChangedAt { get; set; }
    public string? Note { get; set; }
}

public class MyWorkDto
{
    public WorkSessionDto? Current { get; set; }

    // Sessions of the last 14 days, newest first.
    public List<WorkSessionDto> Recent { get; set; } = new();

    // Monday of the current week; finished sessions only.
    public DateOnly WeekStart { get; set; }
    public int WeekMinutes { get; set; }
}

public class WorkTotalDto
{
    public int StaffID { get; set; }
    public string StaffName { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;

    // Finished sessions only.
    public int Minutes { get; set; }
    public int Sessions { get; set; }

    public bool InProgress { get; set; }
    public int LongSessions { get; set; }
}

public class WorkReportDto
{
    public List<WorkSessionDto> Sessions { get; set; } = new();
    public List<WorkTotalDto> Totals { get; set; } = new();
}

public class AdminClockOutDto
{
    // Restaurant (Colombo) wall-clock time, e.g. "2026-12-10T17:30".
    public DateTime? ClockOutLocal { get; set; }
    public string? Note { get; set; }
}
