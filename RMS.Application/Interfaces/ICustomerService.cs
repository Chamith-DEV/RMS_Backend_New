using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

// error.Code: VALIDATION_ERROR, CUSTOMER_PHONE_TAKEN, CUSTOMER_NOT_FOUND.
public interface ICustomerService
{
    Task<List<CustomerDto>> GetAllCustomersAsync(string? search);
    Task<CustomerDetailDto?> GetCustomerByIdAsync(int customerID);
    Task<CustomerDto?> GetCustomerByPhoneAsync(string phone);
    // Cheap, minimal lookup for roles that may not see spend, email or counts.
    Task<CustomerLookupDto?> GetCustomerLookupByPhoneAsync(string phone);
    // The customer picker: name or phone, at least 3 characters, at most 10 results, only
    // { customerID, name, phone }. With maskPhones the phone shows its last 4 digits only, unless
    // the whole number was typed. error.Code is VALIDATION_ERROR.
    Task<(List<CustomerLookupDto> results, ErrorDto? error)> SearchCustomersAsync(string? query, bool maskPhones);
    Task<(CustomerDto? customer, ErrorDto? error)> CreateCustomerAsync(
        CreateCustomerDto dto);
    Task<(CustomerDto? customer, ErrorDto? error)> UpdateCustomerAsync(
        int customerID, UpdateCustomerDto dto);
    Task<List<CustomerOrderSummaryDto>> GetCustomerOrdersAsync(int customerID);
    Task<List<CustomerReservationSummaryDto>> GetCustomerReservationsAsync(
        int customerID);
}
