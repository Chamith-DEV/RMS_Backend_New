using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using RMS.API.Authorization;
using RMS.API.Hubs;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using System.Security.Claims;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = RoleNames.AdminOrCashier)]
public class ReservationsController : ControllerBase
{
    private readonly IReservationService _reservationService;

    private readonly IHubContext<OrderHub> _orderHub;
    private readonly ILogger<ReservationsController> _logger;

    public ReservationsController(
        IReservationService reservationService,
        IHubContext<OrderHub> orderHub,
        ILogger<ReservationsController> logger)
    {
        _reservationService = reservationService;
        _orderHub = orderHub;
        _logger = logger;
    }

    // Screens reload their tables and bookings; no booking details are sent.
    private Task ChangedAsync() =>
        _orderHub.Clients.All.TrySendAsync(_logger, "ReservationsChanged", new { });

    // GET /api/reservations
    [HttpGet]
    [ProducesResponseType<List<ReservationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll() =>
        Ok(await _reservationService.GetAllReservationsAsync());

    // GET /api/reservations/today
    [HttpGet("today")]
    [ProducesResponseType<List<ReservationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetToday() =>
        Ok(await _reservationService.GetTodaysReservationsAsync());

    // GET /api/reservations/5
    [HttpGet("{id}")]
    [ProducesResponseType<ReservationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id)
    {
        var reservation = await _reservationService.GetReservationByIdAsync(id);
        if (reservation == null) return NotFound();
        return Ok(reservation);
    }

    // POST /api/reservations
    [HttpPost]
    [ProducesResponseType<ReservationDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(CreateReservationDto dto)
    {
        var staffIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (staffIdClaim == null) return Unauthorized();
        var staffID = int.Parse(staffIdClaim);

        var (reservation, error) = await _reservationService
            .CreateReservationAsync(dto, staffID);

        if (error != null)
            return BadRequest(new { message = error });

        await ChangedAsync();

        return CreatedAtAction(nameof(GetById),
            new { id = reservation!.ReservationID }, reservation);
    }

    // PUT /api/reservations/5
    [HttpPut("{id}")]
    [ProducesResponseType<ReservationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Update(int id, UpdateReservationDto dto)
    {
        var (reservation, error) = await _reservationService
            .UpdateReservationAsync(id, dto);

        if (error != null)
            return BadRequest(new { message = error });

        if (reservation == null) return NotFound();
        await ChangedAsync();
        return Ok(reservation);
    }

    // PATCH /api/reservations/5/checkin
    [HttpPatch("{id}/checkin")]
    [ProducesResponseType<MessageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CheckIn(int id)
    {
        var (success, error) = await _reservationService.CheckInAsync(id);
        if (error != null) return BadRequest(error);
        await ChangedAsync();
        return Ok(new { message = "Customer checked in successfully." });
    }

    // PATCH /api/reservations/5/cancel
    [HttpPatch("{id}/cancel")]
    [ProducesResponseType<MessageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Cancel(int id)
    {
        var (success, error) = await _reservationService.CancelAsync(id);
        if (error != null) return BadRequest(error);
        await ChangedAsync();
        return Ok(new { message = "Reservation cancelled." });
    }

    // PATCH /api/reservations/5/noshow
    [HttpPatch("{id}/noshow")]
    [ProducesResponseType<MessageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> NoShow(int id)
    {
        var (success, error) = await _reservationService.NoShowAsync(id);
        if (error != null) return BadRequest(error);
        await ChangedAsync();
        return Ok(new { message = "Reservation marked as no-show." });
    }

    // GET /api/reservations/customer?phone=0771234567
    [HttpGet("customer")]
    [ProducesResponseType<CustomerDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCustomerByPhone([FromQuery] string phone)
    {
        var customer = await _reservationService.GetCustomerByPhoneAsync(phone);
        if (customer == null) return NotFound(new { message = "No customer found with that phone number." });
        return Ok(customer);
    }
}
