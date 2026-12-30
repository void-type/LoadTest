using System.Collections.Concurrent;

namespace LoadTest.Helpers;

/// <summary>
/// Shows each different failure once and counts the repeats, because a load test requests the same URLs many times.
/// </summary>
/// <param name="writeLine">Shows a message.</param>
/// <param name="shouldShowRepeats">Shows every failure, even if it was shown before.</param>
public sealed class FailureLog(Action<string> writeLine, bool shouldShowRepeats)
{
    /// <summary>
    /// How many different failures to keep, so that a long run can't use up memory.
    /// </summary>
    public const int MaxFailures = 1000;

    private const int SummaryCount = 10;

    private readonly ConcurrentDictionary<string, long> _failures = new();
    private long _otherCount;

    /// <summary>
    /// Counts a failure, and shows it if it hasn't been shown before.
    /// </summary>
    /// <param name="message">Describes the failure. Failures with the same message are counted together.</param>
    /// <param name="detail">Shown instead of the message, for details that differ each time.</param>
    public void Add(string message, string? detail = null)
    {
        if (!_failures.ContainsKey(message) && _failures.Count >= MaxFailures)
        {
            if (Interlocked.Increment(ref _otherCount) == 1 && !shouldShowRepeats)
            {
                writeLine("Too many different failures. New ones will be counted but not shown.");
            }

            if (shouldShowRepeats)
            {
                writeLine(detail ?? message);
            }

            return;
        }

        var count = _failures.AddOrUpdate(message, 1, (_, x) => x + 1);

        if (count == 1 || shouldShowRepeats)
        {
            writeLine(detail ?? message);
        }
    }

    /// <summary>
    /// Shows the most frequent failures and how many times each happened.
    /// </summary>
    public void WriteSummary()
    {
        if (_failures.IsEmpty)
        {
            return;
        }

        writeLine("Most frequent failures:");

        foreach (var (message, count) in _failures.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).Take(SummaryCount))
        {
            writeLine($"  {count}x {message}");
        }

        if (_failures.Count > SummaryCount)
        {
            writeLine($"  and {_failures.Count - SummaryCount} more");
        }

        if (_otherCount > 0)
        {
            writeLine($"  {_otherCount}x other failures");
        }
    }
}
