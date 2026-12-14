using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

public interface IWorkSessionService
{
    Task<(WorkSessionDto? session, ErrorDto? error)> ClockInAsync(int staffID);

    Task<(WorkSessionDto? session, ErrorDto? error)> ClockOutAsync(int staffID);

    Task<MyWorkDto> GetMineAsync(int staffID);

    // Admin: everyone clocked in now, longest first.
    Task<List<WorkSessionDto>> GetOpenAsync();

    // Admin: sessions whose clock-in date is in the range, with totals per person.
    Task<(WorkReportDto? report, ErrorDto? error)> GetReportAsync(
        DateOnly? startDate, DateOnly? endDate, int? staffID);

    // Admin: ends a running session at the given time.
    Task<(WorkSessionDto? session, ErrorDto? error)> AdminCloseAsync(
        int workSessionID, AdminClockOutDto dto, int adminStaffID);

    // Admin: changes the clock-out time of a finished session.
    Task<(WorkSessionDto? session, ErrorDto? error)> AdminCorrectAsync(
        int workSessionID, AdminClockOutDto dto, int adminStaffID);
}
