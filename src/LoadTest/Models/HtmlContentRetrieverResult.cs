namespace LoadTest.Models;

public class HtmlContentRetrieverResult
{
    /// <summary>
    /// Normalized URL after redirects.
    /// </summary>
    public Uri? FinalUrl { get; set; }

    /// <summary>
    /// Unmodified URL after redirects. Use to resolve relative links.
    /// </summary>
    public Uri? ResponseUrl { get; set; }

    /// <summary>
    /// Time taken to respond. Null if there was no response.
    /// </summary>
    public TimeSpan? Duration { get; set; }

    public int StatusCode { get; set; }

    public bool IsRetrieveError { get; set; }

    public string HtmlContent { get; set; } = string.Empty;
}
