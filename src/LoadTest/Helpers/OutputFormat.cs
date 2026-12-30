using System.Globalization;
using System.Net;

namespace LoadTest.Helpers;

/// <summary>
/// Formats values for people to read.
/// </summary>
public static class OutputFormat
{
    /// <summary>
    /// A count with its noun, such as "1 page" or "2 pages".
    /// </summary>
    public static string Count(long count, string singular, string? plural = null) =>
        $"{count} {(count == 1 ? singular : plural ?? $"{singular}s")}";

    /// <summary>
    /// A percentage, or zero if there's nothing to take a percentage of.
    /// </summary>
    public static string Percent(long count, long total) =>
        $"{(total > 0 ? (double)count / total * 100 : 0).ToString("F2", CultureInfo.CurrentCulture)}%";

    /// <summary>
    /// A duration, such as "25.1s", "2m 5s", or "1h 2m 5s".
    /// </summary>
    public static string Duration(TimeSpan duration)
    {
        // Round first so that 59.96 seconds isn't shown as "60.0s".
        var tenths = Math.Round(duration.TotalSeconds, 1);

        if (tenths < 60)
        {
            return $"{tenths.ToString("F1", CultureInfo.CurrentCulture)}s";
        }

        var rounded = TimeSpan.FromSeconds(Math.Round(duration.TotalSeconds));
        var hours = (long)rounded.TotalHours;

        return hours > 0
            ? $"{hours}h {rounded.Minutes}m {rounded.Seconds}s"
            : $"{rounded.Minutes}m {rounded.Seconds}s";
    }

    /// <summary>
    /// A status code with its name, such as "404 NotFound". Codes without a name are only a number.
    /// </summary>
    public static string StatusCode(HttpStatusCode statusCode) =>
        Enum.IsDefined(statusCode) ? $"{(int)statusCode} {statusCode}" : $"{(int)statusCode}";

    /// <summary>
    /// The status code of a failed request, or the message if there was no response.
    /// </summary>
    public static string RequestError(HttpRequestException exception) =>
        exception.StatusCode is null ? exception.Message : $"Status Code: {StatusCode(exception.StatusCode.Value)}";
}
