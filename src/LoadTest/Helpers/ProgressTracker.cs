using System.Globalization;

namespace LoadTest.Helpers;

/// <summary>
/// Counts finished pages and describes the progress of a run. Any thread can add pages, but only one should get the status.
/// </summary>
/// <param name="run">Provides the time spent running, not counting pauses.</param>
/// <param name="startTimestamp">When the run started, from <see cref="RunController.GetTimestamp"/>.</param>
/// <param name="totalPages">Pages to visit, or null if the run isn't limited by pages.</param>
/// <param name="timeLimit">How long the run lasts, or null if the run isn't limited by time.</param>
public sealed class ProgressTracker(RunController run, long startTimestamp, long? totalPages = null, TimeSpan? timeLimit = null)
{
    /// <summary>
    /// How far back the current pages per second looks.
    /// </summary>
    public static readonly TimeSpan CurrentWindow = TimeSpan.FromSeconds(5);

    private readonly Queue<Sample> _samples = new([new Sample(TimeSpan.Zero, 0)]);
    private long _totalPages = totalPages ?? 0;
    private long _finishedPages;
    private long _errors;

    public void PageFinished() => Interlocked.Increment(ref _finishedPages);

    public void AddErrors(long errors) => Interlocked.Add(ref _errors, errors);

    /// <summary>
    /// Adds pages that were found during the run.
    /// </summary>
    public void AddToTotal(long pages) => Interlocked.Add(ref _totalPages, pages);

    /// <summary>
    /// Takes a sample and describes the progress. Call regularly to keep the current pages per second accurate.
    /// </summary>
    public string GetStatus()
    {
        // What the run is doing, if it isn't starting new pages.
        var state = run switch
        {
            { IsQuitRequested: true } => "Stopping",
            { IsPaused: true } => "Paused",
            _ => null,
        };

        var errors = Interlocked.Read(ref _errors);
        var now = new Sample(run.GetActiveElapsed(startTimestamp), Interlocked.Read(ref _finishedPages));
        var average = GetPagesPerSecond(new Sample(TimeSpan.Zero, 0), now);
        var parts = new List<string> { GetPagesText(now.Pages) };

        if (errors > 0)
        {
            parts.Add(OutputFormat.Count(errors, "error"));
        }

        if (state is not null)
        {
            parts.Insert(0, state);
        }
        else
        {
            parts.Add($"{Format(GetCurrentPagesPerSecond(now))} PPS now");
        }

        parts.Add($"{Format(average)} PPS average");

        if (timeLimit is not null)
        {
            var secondsLeft = Math.Max(0, Math.Ceiling((timeLimit.Value - now.Elapsed).TotalSeconds));
            parts.Add($"{secondsLeft.ToString("F0", CultureInfo.CurrentCulture)}s left");
        }

        return string.Join(" | ", parts);
    }

    private string GetPagesText(long finishedPages)
    {
        if (totalPages is null)
        {
            return OutputFormat.Count(finishedPages, "page");
        }

        var total = Interlocked.Read(ref _totalPages);
        var percent = total > 0 ? finishedPages * 100 / total : 0;

        return $"{finishedPages}/{total} pages ({percent}%)";
    }

    private double GetCurrentPagesPerSecond(Sample now)
    {
        _samples.Enqueue(now);

        // Keep one sample at or before the start of the window, so the window is always covered.
        while (_samples.Count > 1 && _samples.ElementAt(1).Elapsed <= now.Elapsed - CurrentWindow)
        {
            _samples.Dequeue();
        }

        return GetPagesPerSecond(_samples.Peek(), now);
    }

    // Under a second is treated as a second, so the first few pages don't show a huge number.
    private static double GetPagesPerSecond(Sample from, Sample to) =>
        (to.Pages - from.Pages) / Math.Max((to.Elapsed - from.Elapsed).TotalSeconds, 1);

    private static string Format(double pagesPerSecond) => pagesPerSecond.ToString("F1", CultureInfo.CurrentCulture);

    private readonly record struct Sample(TimeSpan Elapsed, long Pages);
}
