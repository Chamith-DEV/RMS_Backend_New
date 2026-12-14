using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

public interface IReservationService
{
    // Tables
    // role decides whether the booking's customer name is included.
    Task<List<RestaurantTableDto>> GetAllTablesAsync(string? role = null);
    Task<List<RestaurantTableDto>> GetAvailableTablesAsync(string? role = null);

    // Customers
    Task<CustomerDto?> GetCustomerByPhoneAsync(string phone);
    Task<(CustomerDto? customer, string? error)> CreateCustomerAsync(CreateCustomerDto dto);

    // Reservations
    Task<List<ReservationDto>> GetAllReservationsAsync();
    Task<List<ReservationDto>> GetTodaysReservationsAsync();
    Task<ReservationDto?> GetReservationByIdAsync(int id);
    Task<(ReservationDto? reservation, string? error)> CreateReservationAsync(
        CreateReservationDto dto, int createdByStaffID);
    Task<(ReservationDto? reservation, string? error)> UpdateReservationAsync(
        int id, UpdateReservationDto dto);
    Task<(bool success, ErrorDto? error)> CheckInAsync(int id);
    // error.Code is NOT_FOUND or INVALID_RESERVATION_STATUS. No-show is allowed from Confirmed only;
    // cancel also from CheckedIn when the booking has no order.
    Task<(bool success, ErrorDto? error)> CancelAsync(int id);
    Task<(bool success, ErrorDto? error)> NoShowAsync(int id);
    // Closes bookings nobody arrived for. Returns how many.
    Task<int> CloseExpiredAsync();
    Task<(RestaurantTableDto? table, string? error)> CreateTableAsync(CreateTableDto dto);
    Task<(RestaurantTableDto? table, string? error)> UpdateTableAsync(int id, UpdateTableDto dto, string? role);
    Task<(RestaurantTableDto? table, string? error)> UpdateTableStatusAsync(int id, string status, string? role);
    Task<(bool success, string? error)> DeleteTableAsync(int id);
    Task<RestaurantTableDto?> GetTableByIdAsync(int id, string? role = null);
}