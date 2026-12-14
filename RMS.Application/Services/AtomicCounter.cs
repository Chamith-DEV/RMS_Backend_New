using Microsoft.Data.SqlClient;

namespace RMS.Application.Services;

// Shared retry logic for the counter services. The increment itself is one UPDATE ... OUTPUT
// statement, so it is atomic on its own and joins whatever transaction the DbContext has open.
internal static class AtomicCounter
{
    private const int DuplicateKey = 2627;
    private const int DuplicateIndex = 2601;

    // update: runs the atomic increment, returns the new value or null when the row is missing.
    // insert: inserts the row with LastNumber = 1.
    public static async Task<int> NextAsync(Func<Task<int?>> update, Func<Task> insert)
    {
        var next = await update();
        if (next.HasValue) return next.Value;

        try
        {
            await insert();
            return 1;
        }
        catch (SqlException ex) when (ex.Number is DuplicateKey or DuplicateIndex)
        {
            // Another request created the row first; increment it instead.
            next = await update();
            return next ?? throw new InvalidOperationException(
                "Counter row disappeared while retrying the increment.");
        }
    }
}
