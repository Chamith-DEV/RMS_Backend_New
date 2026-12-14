using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RMS.API.Authorization;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;

namespace RMS.API.Controllers;

// Every action declares its own roles. Customer data (spend, email, history) is Admin/Cashier
// only; Waiters may only create a customer, look one up by phone, and use the picker search (masked).
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class CustomersController : ControllerBase
{
    private readonly ICustomerService _customerService;

    public CustomersController(ICustomerService customerService)
    {
        _customerService = customerService;
    }

    private IActionResult Fail(ErrorDto error) => error.Code switch
    {
        "CUSTOMER_NOT_FOUND" => NotFound(error),
        "CUSTOMER_PHONE_TAKEN" => Conflict(error),
        _ => BadRequest(error)
    };

    // GET /api/customers?search=john
    [HttpGet]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType<List<CustomerDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAll([FromQuery] string? search)
    {
        var customers = await _customerService.GetAllCustomersAsync(search);
        return Ok(customers);
    }

    // GET /api/customers/search?q=nim   (customer picker; at most 10, name and phone only)
    // A Waiter sees only the last 4 digits of a phone, unless the whole number was typed.
    [HttpGet("search")]
    [Authorize(Roles = RoleNames.AdminCashierWaiter)]
    [ProducesResponseType<List<CustomerLookupDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Search([FromQuery] string? q)
    {
        var mask = !(User.IsInRole(RoleNames.Admin) || User.IsInRole(RoleNames.Cashier));
        var (results, error) = await _customerService.SearchCustomersAsync(q, mask);
        return error != null ? Fail(error) : Ok(results);
    }

    // GET /api/customers/{id}
    [HttpGet("{id}")]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType<CustomerDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id)
    {
        var customer = await _customerService.GetCustomerByIdAsync(id);
        if (customer == null)
            return NotFound(new ErrorDto { Code = "CUSTOMER_NOT_FOUND", Message = "Customer not found." });
        return Ok(customer);
    }

    // GET /api/customers/by-phone?phone=0771234567
    // Admin/Cashier get the full CustomerDto; a Waiter gets only { customerID, name, phone }.
    [HttpGet("by-phone")]
    [Authorize(Roles = RoleNames.AdminCashierWaiter)]
    [ProducesResponseType<CustomerDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<CustomerLookupDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByPhone([FromQuery] string phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return BadRequest(new ErrorDto { Message = "Phone number is required.", Code = "VALIDATION_ERROR" });

        var notFound = new ErrorDto
        {
            Message = "No customer found with this phone number.",
            Code = "CUSTOMER_NOT_FOUND"
        };

        if (User.IsInRole(RoleNames.Admin) || User.IsInRole(RoleNames.Cashier))
        {
            var customer = await _customerService.GetCustomerByPhoneAsync(phone);
            return customer == null ? NotFound(notFound) : Ok(customer);
        }

        var lookup = await _customerService.GetCustomerLookupByPhoneAsync(phone);
        return lookup == null ? NotFound(notFound) : Ok(lookup);
    }

    // POST /api/customers
    [HttpPost]
    [Authorize(Roles = RoleNames.AdminCashierWaiter)]
    [ProducesResponseType<CustomerDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateCustomerDto dto)
    {
        var (customer, error) = await _customerService.CreateCustomerAsync(dto);
        if (error != null) return Fail(error);

        // A Waiter may not call GET /{id}, so the Location points at the by-phone lookup instead.
        if (User.IsInRole(RoleNames.Admin) || User.IsInRole(RoleNames.Cashier))
            return CreatedAtAction(nameof(GetById), new { id = customer!.CustomerID }, customer);

        return Created(
            Url.Action(nameof(GetByPhone), new { phone = customer!.Phone }) ?? string.Empty, customer);
    }

    // PUT /api/customers/{id}
    [HttpPut("{id}")]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType<CustomerDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(int id, UpdateCustomerDto dto)
    {
        var (customer, error) = await _customerService.UpdateCustomerAsync(id, dto);
        if (error != null) return Fail(error);
        return Ok(customer);
    }

    // GET /api/customers/{id}/orders
    [HttpGet("{id}/orders")]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType<List<CustomerOrderSummaryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetOrders(int id)
    {
        var orders = await _customerService.GetCustomerOrdersAsync(id);
        return Ok(orders);
    }

    // GET /api/customers/{id}/reservations
    [HttpGet("{id}/reservations")]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType<List<CustomerReservationSummaryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetReservations(int id)
    {
        var reservations = await _customerService
            .GetCustomerReservationsAsync(id);
        return Ok(reservations);
    }
}
