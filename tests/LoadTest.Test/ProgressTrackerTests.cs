namespace LoadTest.Test;

using LoadTest.Helpers;
using System.Globalization;

public sealed class ProgressTrackerTests : IDisposable
{
    private readonly CultureInfo _originalCulture = CultureInfo.CurrentCulture;
    private readonly ManualTimeProvider _time = new();
    private readonly RunController _run;

    public ProgressTrackerTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        _run = new RunController(_time);
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _originalCulture;
    }

    /// <summary>
    /// Runs for some seconds, taking a sample each second.
    /// </summary>
    private string Run(ProgressTracker progress, int seconds, int pagesPerSecond)
    {
        var status = string.Empty;

        for (var second = 0; second < seconds; second++)
        {
            for (var page = 0; page < pagesPerSecond; page++)
            {
                progress.PageFinished();
            }

            _time.Advance(TimeSpan.FromSeconds(1));
            status = progress.GetStatus();
        }

        return status;
    }

    [Fact]
    public void Shows_total_and_percent_when_limited_by_pages()
    {
        var progress = new ProgressTracker(_run, _run.GetTimestamp(), totalPages: 80);

        Assert.Equal("20/80 pages (25%) | 10.0 PPS now | 10.0 PPS average", Run(progress, 2, 10));
    }

    [Fact]
    public void Shows_time_left_when_limited_by_time()
    {
        var progress = new ProgressTracker(_run, _run.GetTimestamp(), timeLimit: TimeSpan.FromSeconds(30));

        Assert.Equal("20 pages | 10.0 PPS now | 10.0 PPS average | 28s left", Run(progress, 2, 10));
        Assert.EndsWith("| 0s left", Run(progress, 40, 0));
    }

    [Fact]
    public void Slowdown_shows_in_current_before_average()
    {
        var progress = new ProgressTracker(_run, _run.GetTimestamp(), timeLimit: TimeSpan.FromSeconds(60));

        Run(progress, 15, 10);

        Assert.StartsWith("160 pages | 2.0 PPS now | 8.0 PPS average", Run(progress, 5, 2));
    }

    [Fact]
    public void Pages_found_during_the_run_add_to_the_total()
    {
        var progress = new ProgressTracker(_run, _run.GetTimestamp(), totalPages: 10);
        progress.AddToTotal(30);

        Assert.StartsWith("10/40 pages (25%)", Run(progress, 1, 10));
    }

    [Fact]
    public void Pause_does_not_lower_pages_per_second()
    {
        var progress = new ProgressTracker(_run, _run.GetTimestamp(), totalPages: 80);
        Run(progress, 2, 10);

        _run.Pause();
        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal("Paused | 20/80 pages (25%) | 10.0 PPS average", progress.GetStatus());

        _run.Resume();

        Assert.Equal("30/80 pages (37%) | 10.0 PPS now | 10.0 PPS average", Run(progress, 1, 10));
    }

    [Fact]
    public void Shows_errors_once_there_are_some()
    {
        var progress = new ProgressTracker(_run, _run.GetTimestamp(), totalPages: 80);
        progress.AddErrors(0);
        Assert.DoesNotContain("error", progress.GetStatus());

        progress.AddErrors(1);
        Assert.StartsWith("0/80 pages (0%) | 1 error | ", progress.GetStatus());

        progress.AddErrors(2);
        Assert.StartsWith("0/80 pages (0%) | 3 errors | ", progress.GetStatus());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Shows_when_stopping(bool isPausedFirst)
    {
        var progress = new ProgressTracker(_run, _run.GetTimestamp(), totalPages: 80);
        Run(progress, 2, 10);

        if (isPausedFirst)
        {
            _run.Pause();
        }

        _run.Quit();

        Assert.Equal("Stopping | 20/80 pages (25%) | 10.0 PPS average", progress.GetStatus());
    }

    [Fact]
    public void First_pages_do_not_show_a_huge_number()
    {
        var progress = new ProgressTracker(_run, _run.GetTimestamp(), totalPages: 10);
        progress.PageFinished();
        _time.Advance(TimeSpan.FromMilliseconds(10));

        Assert.Equal("1/10 pages (10%) | 1.0 PPS now | 1.0 PPS average", progress.GetStatus());
    }
}
