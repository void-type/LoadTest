using Cocona;
using LoadTest.Helpers;
using System.ComponentModel.DataAnnotations;

namespace LoadTest.Models;

public class WarmOptions : ICommandParameterSet, ICrawlOptions
{
    [Option("path", ['p'], Description = "URL to a sitemap (.xml or .xml.gz), a root domain whose robots.txt lists sitemaps, or file path to a URL list. If file path ends in \".xml\" or \".gz\", file is assumed a local copy of a sitemap. Page URLs are always changed to https.", ValueName = "path")]
    public string SitemapUrl { get; init; } = string.Empty;

    [Option("exclude-urls-regex", Description = "Exclude URL paths using regular expressions.", ValueName = "regex")]
    [HasDefaultValue]
    public List<string>? ExcludedUrlsRegexPatterns { get; init; }

    [Option("spider", Description = "Also warm local pages linked from other pages. Requires --domain if the path is a file.")]
    public bool IsSpiderEnabled { get; init; }

    [Option("domain", Description = "Primary domain. The spider only follows links to this domain. URLs from domain-alts are rewritten to it. Defaults to the domain of the path if it's a URL.", ValueName = "example.com")]
    [HasDefaultValue]
    public string? PrimaryDomain { get => string.IsNullOrWhiteSpace(field) ? UriHelpers.GetDomain(SitemapUrl) : field; init; }

    [Option("domain-alts", Description = "Domains to rewrite to the primary domain, such as a production domain found in a sitemap for another environment.", ValueName = "www.example.com")]
    [HasDefaultValue]
    public string[]? PrimaryDomainEquivalents { get; init; }

    [Option("resources", ['r'], Description = "Also request embedded page resources (img, stylesheet, and script tags, including every srcset image). Each is requested once for the whole site.")]
    public bool IncludeResources { get; init; }

    [Option("resource-domains", Description = "Additional domains allowed when fetching embedded resources with --resources. The page's own domain is always allowed.", ValueName = "example.com")]
    [HasDefaultValue]
    public string[]? ResourceDomains { get; init; }

    [Option("browser", ['b'], Description = "Use browser (Puppeteer) to fully render pages, including JS. Runs third-party scripts, such as analytics.")]
    public bool UseBrowser { get; init; }

    [Option("browser-errors", ['e'], Description = "Log browser console errors.")]
    public bool LogBrowserConsoleErrors { get; init; }

    [Option("threads", ['t'], Description = "Number of concurrent threads to make requests.", ValueName = "count")]
    [HasDefaultValue]
    [Range(1, int.MaxValue, ErrorMessage = "--threads must be at least 1.")]
    public int ThreadCount { get; init; } = 2;

    [Option("delay", ['d'], Description = "Add delay between requests.")]
    public bool IsDelayEnabled { get; init; }

    [Option("verbose", ['v'], Description = "Show more logging.")]
    public bool IsVerbose { get; init; }

    [Option("user-agent", Description = "User-Agent to use for requests.", ValueName = "user-agent")]
    [HasDefaultValue]
    public string? UserAgent { get; init; }

    [Option("header", Description = "Custom headers to include in requests. Format: \"Key: Value\".", ValueName = "header")]
    [HasDefaultValue]
    public List<string>? CustomHeaders { get; init; }

    bool ICrawlOptions.IgnoreContentType => false;

    bool ICrawlOptions.IsHtmlRequired => false;
}
