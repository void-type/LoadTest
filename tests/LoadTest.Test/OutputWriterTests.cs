namespace LoadTest.Test;

using LoadTest.Helpers;

public sealed class OutputWriterTests : IDisposable
{
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private readonly OutputWriter _writer;
    private int _width = 80;

    public OutputWriterTests()
    {
        _writer = new OutputWriter(() => _out, () => _error, () => _width);
    }

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    /// <summary>
    /// Gets the lines a terminal would show, by applying carriage returns.
    /// </summary>
    private string[] GetScreen()
    {
        return _out.ToString().Split(Environment.NewLine).Select(line =>
        {
            var shown = string.Empty;

            foreach (var text in line.Split('\r'))
            {
                shown = text.Length >= shown.Length ? text : text + shown[text.Length..];
            }

            return shown.TrimEnd();
        }).ToArray();
    }

    [Fact]
    public void Messages_are_plain_without_a_status()
    {
        _writer.WriteLine("one");

        Assert.Equal($"one{Environment.NewLine}", _out.ToString());
    }

    [Fact]
    public void Messages_go_above_the_status()
    {
        _writer.SetStatus("a long status line");
        _writer.WriteLine("one");
        _writer.WriteLine("two");

        Assert.Equal(["one", "two", "a long status line"], GetScreen());
    }

    [Fact]
    public void Shorter_status_replaces_all_of_the_longer_one()
    {
        _writer.SetStatus("a long status line");
        _writer.SetStatus("short");

        Assert.Equal(["short"], GetScreen());
    }

    [Fact]
    public void Cleared_status_does_not_come_back()
    {
        _writer.SetStatus("status");
        _writer.ClearStatus();
        _writer.WriteLine("one");

        Assert.Equal(["one", ""], GetScreen());
    }

    [Fact]
    public void Errors_keep_the_status_and_only_go_to_the_error_writer()
    {
        _writer.SetStatus("status");
        _writer.WriteErrorLine("bad");

        Assert.Equal($"bad{Environment.NewLine}", _error.ToString());
        Assert.Equal(["status"], GetScreen());
    }

    [Fact]
    public void Status_is_cut_to_fit_on_one_line()
    {
        _width = 5;
        _writer.SetStatus("status");

        Assert.Equal(["stat"], GetScreen());
    }

    [Fact]
    public void Status_is_not_written_without_a_terminal()
    {
        _width = 0;
        _writer.SetStatus("status");
        _writer.ClearStatus();

        Assert.False(_writer.CanShowStatus);
        Assert.Empty(_out.ToString());
    }

    [Fact]
    public void Messages_from_many_threads_stay_whole()
    {
        const int threadCount = 8;
        const int messageCount = 2000;

        // Dedicated threads that start together, because the thread pool may be too busy with other tests to overlap.
        using var barrier = new Barrier(threadCount);

        var threads = Enumerable.Range(0, threadCount).Select(thread => new Thread(() =>
        {
            barrier.SignalAndWait();

            for (var i = thread; i < messageCount; i += threadCount)
            {
                try
                {
                    _writer.SetStatus($"status {i}");
                    _writer.WriteLine($"message {i}");
                }
                catch (Exception)
                {
                    // Throwing here would end the test process. The missing message fails the test instead.
                }
            }
        })).ToArray();

        Array.ForEach(threads, x => x.Start());
        Array.ForEach(threads, x => x.Join());
        _writer.ClearStatus();

        var expected = Enumerable.Range(0, messageCount).Select(i => $"message {i}").Append("").Order();
        Assert.Equal(expected, GetScreen().Order());
    }
}
