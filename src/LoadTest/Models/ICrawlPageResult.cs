namespace LoadTest.Models;

public interface ICrawlPageResult
{
    Uri Url { get; }

    /// <summary>
    /// Links to visit in the next pass, if they haven't been visited.
    /// </summary>
    List<Uri> SpiderLinks { get; }
}
