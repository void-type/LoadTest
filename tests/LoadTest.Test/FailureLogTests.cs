namespace LoadTest.Test;

using LoadTest.Helpers;

public class FailureLogTests
{
    private readonly List<string> _lines = [];

    [Fact]
    public void Repeats_are_counted_but_not_shown()
    {
        var failures = new FailureLog(_lines.Add, shouldShowRepeats: false);
        failures.Add("404 /a");
        failures.Add("404 /b");
        failures.Add("404 /b");
        failures.WriteSummary();

        Assert.Equal(["404 /a", "404 /b", "Most frequent failures:", "  2x 404 /b", "  1x 404 /a"], _lines);
    }

    [Fact]
    public void Repeats_are_shown_when_asked()
    {
        var failures = new FailureLog(_lines.Add, shouldShowRepeats: true);
        failures.Add("404 /a");
        failures.Add("404 /a");

        Assert.Equal(["404 /a", "404 /a"], _lines);
    }

    [Fact]
    public void Details_are_shown_but_not_used_to_tell_failures_apart()
    {
        var failures = new FailureLog(_lines.Add, shouldShowRepeats: false);
        failures.Add("500 /{random}", "500 /1");
        failures.Add("500 /{random}", "500 /2");
        failures.WriteSummary();

        Assert.Equal(["500 /1", "Most frequent failures:", "  2x 500 /{random}"], _lines);
    }

    [Fact]
    public void Summary_is_limited()
    {
        var failures = new FailureLog(_lines.Add, shouldShowRepeats: false);

        foreach (var i in Enumerable.Range(0, 12))
        {
            failures.Add($"{i}");
        }

        _lines.Clear();
        failures.WriteSummary();

        Assert.Equal(12, _lines.Count);
        Assert.Equal("  and 2 more", _lines[^1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Different_failures_past_the_limit_are_only_counted(bool shouldShowRepeats)
    {
        var failures = new FailureLog(_lines.Add, shouldShowRepeats);

        foreach (var i in Enumerable.Range(0, FailureLog.MaxFailures + 3))
        {
            failures.Add($"{i}");
        }

        // Known failures are still counted.
        failures.Add("5");

        Assert.Equal(FailureLog.MaxFailures + (shouldShowRepeats ? 4 : 1), _lines.Count);

        _lines.Clear();
        failures.WriteSummary();

        Assert.Equal("  2x 5", _lines[1]);
        Assert.Equal("  3x other failures", _lines[^1]);
    }

    [Fact]
    public void Summary_is_empty_without_failures()
    {
        new FailureLog(_lines.Add, shouldShowRepeats: false).WriteSummary();

        Assert.Empty(_lines);
    }
}
