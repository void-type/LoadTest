namespace LoadTest.Helpers;

/// <summary>
/// Keeps the status line up to date in the background. Removes it when disposed.
/// </summary>
public sealed class ProgressReporter : IAsyncDisposable
{
    private static readonly TimeSpan _interval = TimeSpan.FromMilliseconds(500);

    private readonly CancellationTokenSource _cts = new();
    private readonly Task _reporter;

    private ProgressReporter(ProgressTracker progress)
    {
        _reporter = Task.Run(() => ReportAsync(progress, _cts.Token), CancellationToken.None);
    }

    /// <summary>
    /// Starts reporting. Returns null when there is no terminal to show a status line on, such as when output is redirected.
    /// </summary>
    public static ProgressReporter? Start(ProgressTracker progress)
    {
        return Output.CanShowStatus ? new ProgressReporter(progress) : null;
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();

        try
        {
            await _reporter;
        }
        finally
        {
            Output.ClearStatus();
            _cts.Dispose();
        }
    }

    private static async Task ReportAsync(ProgressTracker progress, CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(_interval);

            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                Output.SetStatus(progress.GetStatus());
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when the run ends.
        }
        catch (IOException)
        {
            // Progress is cosmetic. Losing the terminal shouldn't lose the results.
        }
    }
}
