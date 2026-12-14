using Microsoft.Data.SqlClient;

namespace RMS.Application.Services;

internal static class SqlErrors
{
    // 2601 = duplicate key in a unique index, 2627 = unique/primary key constraint.
    public static bool IsUniqueViolation(Exception ex)
    {
        for (Exception? e = ex; e != null; e = e.InnerException)
            if (e is SqlException { Number: 2601 or 2627 }) return true;
        return false;
    }
}
