using RMS.Domain.DEntities;

namespace RMS.Application.Services;

internal static class StationParser
{
    public const string InvalidMessage = "Invalid station. Use Kitchen or Bar.";

    // Enum.TryParse accepts numeric strings like "99"; reject anything that isn't a named member.
    public static bool TryParse(string? value, out Station station) =>
        Enum.TryParse(value, ignoreCase: true, out station)
        && Enum.IsDefined(station)
        && !int.TryParse(value, out _);
}
