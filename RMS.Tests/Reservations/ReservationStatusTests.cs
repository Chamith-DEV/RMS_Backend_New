using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Reservations;

// Cancel and no-show from Confirmed. Cancel from CheckedIn is covered in ReservationFlowTests.
public class ReservationStatusTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private int ReservationWith(ReservationStatus status)
    {
        using var db = _sqlite.Create();
        var reservation = Seed.Reservation(db, 0m);
        reservation.Status = status;
        db.SaveChanges();
        return reservation.ReservationID;
    }

    private ReservationStatus StatusOf(int id)
    {
        using var db = _sqlite.Create();
        return db.Reservations.Single(r => r.ReservationID == id).Status;
    }

    private async Task<(bool success, ErrorDto? error)> Run(string action, int id)
    {
        using var db = _sqlite.Create();
        // Neither action uses the clock or the audit service.
        var service = new ReservationService(db, TestClock.Colombo(), null!);
        return action == "noshow" ? await service.NoShowAsync(id) : await service.CancelAsync(id);
    }

    [Theory]
    [InlineData("noshow", ReservationStatus.NoShow)]
    [InlineData("cancel", ReservationStatus.Cancelled)]
    public async Task A_confirmed_reservation_can_be_closed(string action, ReservationStatus expected)
    {
        var id = ReservationWith(ReservationStatus.Confirmed);

        var (success, error) = await Run(action, id);

        Assert.True(success);
        Assert.Null(error);
        Assert.Equal(expected, StatusOf(id));
    }

    [Theory]
    [InlineData("noshow", ReservationStatus.CheckedIn)]
    [InlineData("noshow", ReservationStatus.NoShow)]
    [InlineData("noshow", ReservationStatus.Cancelled)]
    [InlineData("noshow", ReservationStatus.Completed)]
    [InlineData("cancel", ReservationStatus.NoShow)]
    [InlineData("cancel", ReservationStatus.Cancelled)]
    [InlineData("cancel", ReservationStatus.Completed)]
    public async Task Any_other_status_is_rejected_with_a_code(string action, ReservationStatus status)
    {
        var id = ReservationWith(status);

        var (success, error) = await Run(action, id);

        Assert.False(success);
        Assert.Equal("INVALID_RESERVATION_STATUS", error?.Code);
        Assert.Equal(status, StatusOf(id));
    }

    [Fact]
    public async Task A_missing_reservation_reports_not_found()
    {
        var (_, error) = await Run("noshow", 999);

        Assert.Equal("NOT_FOUND", error?.Code);
    }
}
