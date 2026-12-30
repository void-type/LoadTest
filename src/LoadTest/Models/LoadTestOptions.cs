using Cocona;
using LoadTest.Helpers;
using System.ComponentModel.DataAnnotations;

namespace LoadTest.Models;

public class LoadTestOptions : ICommandParameterSet
{
    [Option("path", ['p'], Description = "URL to a sitemap (.xml or .xml.gz), a root domain whose robots.txt lists sitemaps, or file path to a URL list. If file path ends in \".xml\" or \".gz\", file is assumed a local copy of a sitemap. Page URLs are always changed to https.", ValueName = "path")]
    public string SitemapUrl { get; set; } = string.Empty;

    [Option("threads", ['t'], Description = "Number of concurrent threads to make requests.", ValueName = "threads")]
    [HasDefaultValue]
    [Range(1, int.MaxValue, ErrorMessage = "--threads must be at least 1.")]
    public int ThreadCount { get; init; } = 2;

    [Option("seconds", ['s'], Description = "Number of seconds to run before stopping. If zero, requests all URLs once.", ValueName = "seconds")]
    [HasDefaultValue]
    public int SecondsToRun { get; init; } = 5;

    [Option("chance-404", ['e'], Description = "Percent chance of an intentional page miss.", ValueName = "chance-404")]
    [HasDefaultValue]
    public int ChanceOf404 { get; init; }

    [Option("delay", ['d'], Description = "Add delay between requests.", ValueName = "delay")]
    public bool IsDelayEnabled { get; init; }

    [Option("method", ['m'], Description = "Request method, such as GET, HEAD, or POST.", ValueName = "method")]
    [HasDefaultValue]
    public string RequestMethod { get; init; } = "GET";

    [Option("verbose", ['v'], Description = "Show more logging.", ValueName = "verbose")]
    public bool IsVerbose { get; init; }

    [Option("resources", ['r'], Description = "Also request embedded page resources (img, stylesheet, and script tags) found in HTML responses.")]
    public bool IncludeResources { get; init; }

    [Option("resource-domains", Description = "Additional domains allowed when fetching embedded resources with --resources. The page's own domain is always allowed.", ValueName = "example.com")]
    [HasDefaultValue]
    public string[]? ResourceDomains { get; init; }

    [Option("header", Description = "Custom headers to include in requests. Format: \"Key: Value\".", ValueName = "header")]
    [HasDefaultValue]
    public List<string>? CustomHeaders { get; init; }

    [Option("user-agent", Description = "User-Agent to use for requests.", ValueName = "user-agent")]
    [HasDefaultValue]
    public string? UserAgent { get; init; }

    [Option("domain", Description = "Primary domain. URLs from domain-alts are rewritten to this domain. Defaults to the domain of the path if it's a URL.", ValueName = "example.com")]
    [HasDefaultValue]
    public string? PrimaryDomain { get => string.IsNullOrWhiteSpace(field) ? UriHelpers.GetDomain(SitemapUrl) : field; init; }

    [Option("domain-alts", Description = "Domains to rewrite to the primary domain, such as a production domain found in a sitemap for another environment.", ValueName = "www.example.com")]
    [HasDefaultValue]
    public string[]? PrimaryDomainEquivalents { get; init; }

    /// <summary>
    /// Domains that custom headers can be sent to after a redirect.
    /// </summary>
    public string?[] GetTrustedDomains() => [PrimaryDomain, .. PrimaryDomainEquivalents ?? [], .. ResourceDomains ?? []];
}
