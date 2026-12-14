using Microsoft.AspNetCore.Mvc;
using RMS.API.Controllers;
using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Tests.Support;

namespace RMS.Tests.Reports;

// The 366-day limit lives in the controller, so it is tested there (real service on an empty SQLite database).
public class ReportsControllerRangeTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private async Task<IActionResult> CallPagedAsync(DateOnly start, DateOnly end)
    {
        using var db = _sqlite.Create();
        var clock = TestClock.Colombo();
        var controller = new ReportsController(new ReportService(db, clock), clock);
        return await controller.GetTransactionsPaged(start, end, null, null, null, null);
    }

    [Fact]
    public async Task GetTransactionsPaged_RangeOf366Days_IsAccepted()
    {
        var start = new DateOnly(2026, 1, 1);
        var result = await CallPagedAsync(start, start.AddDays(365));   // 366 days inclusive

        Assert.IsType<OkObjectResult>(result);
    }

    [Fact]
    public async Task GetTransactionsPaged_RangeOf367Days_IsRejectedWithDateRangeTooLarge()
    {
        var start = new DateOnly(2026, 1, 1);
        var result = await CallPagedAsync(start, start.AddDays(366));   // 367 days inclusive

        var bad = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal("DATE_RANGE_TOO_LARGE", Assert.IsType<ErrorDto>(bad.Value).Code);
    }
}
