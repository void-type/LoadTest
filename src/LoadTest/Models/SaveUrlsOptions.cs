using Cocona;
using LoadTest.Helpers;

namespace LoadTest.Models;

public class SaveUrlsOptions : ICommandParameterSet
{
    [Option("path", ['p'], Description = "URL to a sitemap (.xml or .xml.gz), a root domain whose robots.txt lists sitemaps, or file path to a URL list. If file path ends in \".xml\" or \".gz\", file is assumed a local copy of a sitemap. Page URLs are always changed to https.", ValueName = "path")]
    public string SitemapUrl { get; set; } = string.Empty;

    [Option("output", ['o'], Description = "File path to save output to.", ValueName = "output")]
    public string OutputPath { get; init; } = string.Empty;

    [Option("verbose", ['v'], Description = "Show more logging.")]
    public bool IsVerbose { get; init; }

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
}
