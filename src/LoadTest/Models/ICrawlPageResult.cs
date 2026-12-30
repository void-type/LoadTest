namespace LoadTest.Models;

public interface ICrawlPageResult
{
    Uri Url { get; }

    /// <summary>
    /// Links to visit in the next pass, if they haven't been visited.
    /// </summary>
    List<Uri> SpiderLinks { get; }

    /// <summary>
    /// Errors to include in the progress of the crawl.
    /// </summary>
    int ErrorCount { get; }
}
