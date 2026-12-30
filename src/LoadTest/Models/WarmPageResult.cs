namespace LoadTest.Models;

public class WarmPageResult(Uri uri) : ICrawlPageResult
{
    public Uri Url { get; } = uri;

    public List<Uri> SpiderLinks { get; set; } = [];

    public bool IsError { get; set; }

    /// <summary>
    /// Null if there was no response.
    /// </summary>
    public TimeSpan? Duration { get; set; }

    public int ResourceRequestCount { get; set; }

    public int ResourceErrorCount { get; set; }

    public int ErrorCount => (IsError ? 1 : 0) + ResourceErrorCount;
}
