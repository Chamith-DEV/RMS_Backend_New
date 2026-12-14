namespace RMS.Application.Interfaces;

public interface IInvoiceNumberService
{
    Task<string> GetNextAsync();
}
