namespace LoadTest.Models;

/// <summary>
/// Options shared by commands that visit each page of a site once.
/// </summary>
public interface ICrawlOptions
{
    string SitemapUrl { get; }

    List<string>? ExcludedUrlsRegexPatterns { get; }

    bool UseBrowser { get; }

    bool LogBrowserConsoleErrors { get; }

    int ThreadCount { get; }

    bool IsDelayEnabled { get; }

    bool IsVerbose { get; }

    bool IsSpiderEnabled { get; }

    string? PrimaryDomain { get; }

    string[]? PrimaryDomainEquivalents { get; }

    string[]? ResourceDomains => null;

    string? UserAgent { get; }

    List<string>? CustomHeaders { get; }

    /// <summary>
    /// When true, every successful response is treated as HTML.
    /// </summary>
    bool IgnoreContentType { get; }

    /// <summary>
    /// When true, a successful response that isn't HTML (such as a PDF) is a retrieve error.
    /// </summary>
    /// <remarks>
    /// Implement explicitly. Cocona exposes public properties as command-line options.
    /// </remarks>
    bool IsHtmlRequired { get; }

    /// <summary>
    /// Domains that custom headers can be sent to after a redirect, or by the browser.
    /// </summary>
    string?[] GetTrustedDomains() => [PrimaryDomain, .. PrimaryDomainEquivalents ?? [], .. ResourceDomains ?? []];
}
