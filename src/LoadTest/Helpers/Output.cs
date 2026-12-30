namespace LoadTest.Helpers;

/// <summary>
/// The app's console output. Use this rather than <see cref="Console"/> so messages don't garble the status line.
/// </summary>
public static class Output
{
    private static readonly OutputWriter _writer = new(() => Console.Out, () => Console.Error, GetStatusWidth);

    /// <summary>
    /// False when there is no terminal to show a status line on, such as when output is redirected.
    /// </summary>
    public static bool CanShowStatus => _writer.CanShowStatus;

    public static void WriteLine(string message) => _writer.WriteLine(message);

    public static void WriteErrorLine(string message) => _writer.WriteErrorLine(message);

    public static void SetStatus(string status) => _writer.SetStatus(status);

    public static void ClearStatus() => _writer.ClearStatus();

    private static int GetStatusWidth()
    {
        if (Console.IsOutputRedirected || Environment.GetEnvironmentVariable("TERM") == "dumb")
        {
            return 0;
        }

        try
        {
            return Console.WindowWidth;
        }
        catch (Exception ex) when (ex is IOException or PlatformNotSupportedException)
        {
            return 0;
        }
    }
}
