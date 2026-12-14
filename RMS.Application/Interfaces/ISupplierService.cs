using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

public interface ISupplierService
{
    // Every supplier, inactive ones included, by name. Screens decide what to offer.
    Task<List<SupplierDto>> GetAllAsync();

    // Errors: SUPPLIER_NAME_REQUIRED, SUPPLIER_NAME_TAKEN, SUPPLIER_FIELD_TOO_LONG,
    // SUPPLIER_EMAIL_INVALID; UpdateAsync also SUPPLIER_NOT_FOUND.
    Task<(SupplierDto? supplier, ErrorDto? error)> CreateAsync(CreateSupplierDto dto);
    Task<(SupplierDto? supplier, ErrorDto? error)> UpdateAsync(int id, CreateSupplierDto dto);

    // There is no delete: history keeps pointing at the supplier. Error: SUPPLIER_NOT_FOUND.
    Task<(SupplierDto? supplier, ErrorDto? error)> SetActiveAsync(int id, bool active);
}
