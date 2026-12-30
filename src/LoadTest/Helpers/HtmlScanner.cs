using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using LoadTest.Models;
using System.Text.RegularExpressions;
using VoidCore.Model.Text;

namespace LoadTest.Helpers;

public static partial class HtmlScanner
{
    /// <summary>
    /// Finds embedded resource links (img, stylesheet, and script) in HTML content, resolved against the page URI.
    /// Only resources on the page's own domain or one of <paramref name="allowedResourceDomains"/> are included.
    /// </summary>
    /// <remarks>
    /// A browser only requests one of the images in a srcset. Use <paramref name="includeSrcset"/> to find all of them.
    /// </remarks>
    public static async Task<List<Uri>> FindResourceLinksAsync(Uri pageUri, string htmlContent, string[]? allowedResourceDomains, CancellationToken cancellationToken, bool includeSrcset = false)
    {
        var parser = new HtmlParser();
        var doc = await parser.ParseDocumentAsync(htmlContent, cancellationToken);

        var baseUri = GetBaseUri(doc, pageUri);
        var values = doc.QuerySelectorAll("img, picture source, link, script")
            .SelectMany(x => GetResourceUrls(x, includeSrcset));

        var links = new List<Uri>();

        foreach (var value in values)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            if (!Uri.TryCreate(baseUri, value, out var resourceUri) ||
                (resourceUri.Scheme != Uri.UriSchemeHttp && resourceUri.Scheme != Uri.UriSchemeHttps))
            {
                continue;
            }

            var isAllowedDomain = resourceUri.Host.EqualsIgnoreCase(pageUri.Host) ||
                (allowedResourceDomains?.Any(domain => resourceUri.IsOnDomain(domain)) ?? false);

            if (isAllowedDomain)
            {
                links.Add(resourceUri);
            }
        }

        return links.Distinct().ToList();
    }

    private static IEnumerable<string?> GetResourceUrls(IElement element, bool includeSrcset)
    {
        var isLink = element.LocalName == "link";

        // The CSS attribute selector can't match rel case-insensitively or handle multi-token
        // values like rel="stylesheet preload", so filter link elements here.
        if (isLink && !IsResourceLink(element))
        {
            return [];
        }

        var url = element.GetAttribute(isLink ? "href" : "src");

        if (!includeSrcset)
        {
            return [url];
        }

        var srcset = element.GetAttribute(isLink ? "imagesrcset" : "srcset") ?? string.Empty;

        return [url, .. SrcsetCandidateRegex().Matches(srcset).Select(x => x.Groups["url"].Value.TrimEnd(','))];
    }

    // Candidates are a URL and an optional size, such as "small.jpg 480w, large.jpg 2x". URLs can contain commas. One at the end means there's no size.
    [GeneratedRegex(@"(?<url>[^\s,]\S*)(?:(?<!,)\s+[^,]*)?", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SrcsetCandidateRegex();

    /// <summary>
    /// Relative links resolve against the page's base element if it has one.
    /// </summary>
    private static Uri GetBaseUri(IDocument doc, Uri pageUri)
    {
        var baseHref = doc.QuerySelector("base[href]")?.GetAttribute("href");

        return !string.IsNullOrWhiteSpace(baseHref) && Uri.TryCreate(pageUri, baseHref, out var baseUri) ? baseUri : pageUri;
    }

    // Preloaded assets are fetched by a real browser even if they're never applied, so they count as load.
    private static readonly string[] PreloadResourceTypes = ["style", "script", "image", "font"];

    private static bool IsResourceLink(IElement linkElement)
    {
        // rel is a space-separated token list, e.g. "stylesheet preload".
        var relTokens = (linkElement.GetAttribute("rel") ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        if (relTokens.Any(token => token.EqualsIgnoreCase("stylesheet")))
        {
            return true;
        }

        if (relTokens.Any(token => token.EqualsIgnoreCase("preload")))
        {
            var asValue = linkElement.GetAttribute("as");
            return asValue is not null && PreloadResourceTypes.Any(type => type.EqualsIgnoreCase(asValue));
        }

        return false;
    }

    public static async Task<PageScanResult> ScanAsync(PageArchiveOptions options, string pageUrl, string htmlContent, CancellationToken cancellationToken)
    {
        var pageResult = new PageScanResult();

        try
        {
            // Gets the body element from the HTML content, using the API of the AngleSharp library
            var parser = new HtmlParser();
            var doc = await parser.ParseDocumentAsync(htmlContent, cancellationToken);
            var body = doc.Body;

            if (options.IsSpiderEnabled)
            {
                // Look for local URLs to spider, check the whole page. Do this before excluded elements are removed.
                pageResult.SpiderLinks.AddRange(FindSpiderLinks(options, pageUrl, doc));
            }

            // Only select DOM from main element
            // If setting is empty, we'll just keep using body
            var main = (string.IsNullOrWhiteSpace(options.ContentIncludeSelector) ?
                body :
                doc.QuerySelector(options.ContentIncludeSelector))
                ?? throw new InvalidOperationException($"Could not find main content element using selector {options.ContentIncludeSelector}");

            if (!string.IsNullOrWhiteSpace(options.ContentExcludeSelector))
            {
                // Removes any elements we don't want
                foreach (var element in main.QuerySelectorAll(options.ContentExcludeSelector))
                {
                    element.Remove();
                }
            }

            // Look for the page html contains the keyword
            pageResult.SearchTermsFoundInHtml.AddRange(options.ContentSearchTerms.WhereFoundIn(main.OuterHtml));

            // Look for the page text contains the keyword
            pageResult.SearchTermsFoundInText.AddRange(options.ContentSearchTerms.WhereFoundIn(main.TextContent));
        }
        catch (OperationCanceledException)
        {
            pageResult.IsScanError = true;
            return pageResult;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error scanning HTML content for {pageUrl}: {ex.Message}");
            pageResult.IsScanError = true;
        }

        return pageResult;
    }

    /// <summary>
    /// Finds links to pages on the primary domain. Relative links are resolved against <paramref name="pageUrl"/>, so it should be the URL after redirects.
    /// </summary>
    public static async Task<List<Uri>> FindSpiderLinksAsync(ICrawlOptions options, string pageUrl, string htmlContent, CancellationToken cancellationToken)
    {
        var doc = await new HtmlParser().ParseDocumentAsync(htmlContent, cancellationToken);

        return FindSpiderLinks(options, pageUrl, doc);
    }

    private static List<Uri> FindSpiderLinks(ICrawlOptions options, string pageUrl, IHtmlDocument doc)
    {
        var spiderLinks = new List<Uri>();
        var baseUri = GetBaseUri(doc, new Uri(pageUrl));

        var anchorElements = doc.Body?.QuerySelectorAll("a[href]");

        if (anchorElements is not null)
        {
            foreach (var element in anchorElements)
            {
                var href = element.GetAttribute("href")?.Trim().TrimStart('~');

                // Links with only a query string or fragment are to the same page.
                if (string.IsNullOrWhiteSpace(href) || href.StartsWith('?') || href.StartsWith('#'))
                {
                    continue;
                }

                // Ignore other schemes, such as mailto. Check before normalizing because it forces https.
                if (!Uri.TryCreate(baseUri, href, out var resolvedUri) ||
                    (resolvedUri.Scheme != Uri.UriSchemeHttp && resolvedUri.Scheme != Uri.UriSchemeHttps))
                {
                    continue;
                }

                // Strips query string and fragments
                var hrefUri = resolvedUri.AbsoluteUri.GetNormalizedUri(options.PrimaryDomain, options.PrimaryDomainEquivalents, null, quiet: true);

                // Ignore external links
                if (hrefUri?.IsOnDomain(options.PrimaryDomain) != true)
                {
                    continue;
                }

                spiderLinks.Add(hrefUri);
            }
        }

        return spiderLinks;
    }
}
