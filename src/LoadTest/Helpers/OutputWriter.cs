namespace LoadTest.Helpers;

/// <summary>
/// Writes messages from many threads while keeping a status line below them.
/// </summary>
/// <param name="getOut">Gets the writer for messages and the status line.</param>
/// <param name="getError">Gets the writer for errors.</param>
/// <param name="getWidth">Gets the width of the terminal, or 0 if it can't show a status line.</param>
public sealed class OutputWriter(Func<TextWriter> getOut, Func<TextWriter> getError, Func<int> getWidth)
{
    private readonly Lock _lock = new();

    // What is on screen now. Empty when there is no status line.
    private string _status = string.Empty;

    public bool CanShowStatus => getWidth() > 1;

    public void WriteLine(string message)
    {
        lock (_lock)
        {
            // A single write avoids flicker.
            getOut().Write($"{GetEraseText()}{message}{Environment.NewLine}{_status}");
        }
    }

    public void WriteErrorLine(string message)
    {
        lock (_lock)
        {
            if (_status.Length == 0)
            {
                getError().WriteLine(message);
                return;
            }

            // Errors can go somewhere other than the terminal, so the status line is handled separately.
            getOut().Write(GetEraseText());
            getError().WriteLine(message);
            getOut().Write(_status);
        }
    }

    /// <summary>
    /// Shows or replaces the status line. Does nothing if the terminal can't show one.
    /// </summary>
    public void SetStatus(string status)
    {
        lock (_lock)
        {
            var width = getWidth();

            if (width <= 1)
            {
                return;
            }

            // A line that wraps can't be erased, and some terminals wrap when the last column is filled.
            var newStatus = status.Length < width ? status : status[..(width - 1)];

            if (newStatus == _status)
            {
                return;
            }

            getOut().Write($"{GetEraseText()}{newStatus}");
            _status = newStatus;
        }
    }

    public void ClearStatus()
    {
        lock (_lock)
        {
            if (_status.Length == 0)
            {
                return;
            }

            getOut().Write(GetEraseText());
            _status = string.Empty;
        }
    }

    // Overwrites with spaces because not every Windows console has escape codes enabled.
    private string GetEraseText() => _status.Length == 0 ? string.Empty : $"\r{new string(' ', _status.Length)}\r";
}
