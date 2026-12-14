using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;

namespace RMS.API;

// Last line of defence for exceptions no controller or service handled.
// Business errors (400/401/403) never reach here: they are returned as results,
// or written by the JWT events in Program.cs.
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // The client went away; nothing to report and nobody to report it to.
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            httpContext.Response.StatusCode = 499;
            return true;
        }

        int status;
        ErrorDto error;

        if (exception is DbUpdateConcurrencyException)
        {
            _logger.LogWarning(exception, "Concurrency conflict on {Method} {Path}.",
                httpContext.Request.Method, httpContext.Request.Path);
            status = StatusCodes.Status409Conflict;
            error = new ErrorDto
            {
                Message = "This record was changed by someone else. Reload and try again.",
                Code = "CONCURRENCY_CONFLICT"
            };
        }
        else if (IsDeadlock(exception))
        {
            _logger.LogWarning(exception, "SQL deadlock on {Method} {Path}.",
                httpContext.Request.Method, httpContext.Request.Path);
            status = StatusCodes.Status409Conflict;
            error = new ErrorDto
            {
                Message = "Another request was being processed at the same time. Please try again.",
                Code = "CONFLICT"
            };
        }
        else
        {
            _logger.LogError(exception, "Unhandled exception on {Method} {Path}.",
                httpContext.Request.Method, httpContext.Request.Path);
            status = StatusCodes.Status500InternalServerError;
            error = new ErrorDto
            {
                Message = "An unexpected error occurred. Please try again or contact support.",
                Code = "SERVER_ERROR"
            };
        }

        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(error, cancellationToken);
        return true;
    }

    private static bool IsDeadlock(Exception ex)
    {
        for (Exception? e = ex; e != null; e = e.InnerException)
            if (e is Microsoft.Data.SqlClient.SqlException { Number: 1205 }) return true;
        return false;
    }
}
