using LoadTest.Helpers;
using LoadTest.Models;
using System.Collections.Concurrent;

namespace LoadTest.Services;

public class SiteWarmer(HttpClient httpClient, SiteCrawler siteCrawler, HtmlContentRetriever htmlContentRetriever)
{
    private const int SlowestPagesCount = 5;

    /// <summary>
    /// Request every page once, without saving anything.
    /// </summary>
    /// <remarks>
    /// See <see cref="SiteCrawler.CrawlAsync"/> for how <paramref name="run"/> is used.
    /// </remarks>
    /// <returns>True if the run wasn't cancelled and every sitemap, page, and resource responded successfully.</returns>
    public async Task<bool> WarmAsync(WarmOptions options, CancellationToken cancellationToken, RunController? run = null)
    {
        // Shared by all threads so that each resource is requested once.
        var requestedResources = new ConcurrentDictionary<Uri, bool>();

        var sitemapErrorCount = 0;

        var pages = await siteCrawler.CrawlAsync(options, "Warming site.",
            (uri, _, token) => WarmPageAsync(options, uri, requestedResources, token), run, cancellationToken, () => sitemapErrorCount++);

        if (pages is null)
        {
            return false;
        }

        Output.WriteLine($"{OutputFormat.Count(sitemapErrorCount, "sitemap error")}");

        var pageErrorCount = pages.Count(x => x.IsError);
        Output.WriteLine($"{OutputFormat.Count(pageErrorCount, "page error")}");

        var resourceErrorCount = pages.Sum(x => x.ResourceErrorCount);

        if (options.IncludeResources)
        {
            Output.WriteLine($"{OutputFormat.Count(pages.Sum(x => x.ResourceRequestCount), "resource request")}, {OutputFormat.Count(resourceErrorCount, "resource error")}");
        }

        var slowestPages = pages
            .Where(x => x.Duration is not null)
            .OrderByDescending(x => x.Duration)
            .Take(SlowestPagesCount)
            .ToArray();

        if (slowestPages.Length > 0)
        {
            Output.WriteLine("Slowest pages:");

            foreach (var page in slowestPages)
            {
                Output.WriteLine($"  {page.Duration!.Value.TotalMilliseconds:F0} ms {page.Url}");
            }
        }

        return sitemapErrorCount == 0 && pageErrorCount == 0 && resourceErrorCount == 0 && !cancellationToken.IsCancellationRequested;
    }

    private async Task<WarmPageResult> WarmPageAsync(WarmOptions options, Uri uri, ConcurrentDictionary<Uri, bool> requestedResources, CancellationToken cancellationToken)
    {
        var pageResult = new WarmPageResult(uri);

        try
        {
            var page = await htmlContentRetriever.GetContentAsync(options, uri, cancellationToken);

            // Pages interrupted by cancelling aren't the site's fault.
            cancellationToken.ThrowIfCancellationRequested();

            pageResult.IsError = page.IsRetrieveError;
            pageResult.Duration = page.Duration;

            if (string.IsNullOrWhiteSpace(page.HtmlContent))
            {
                return pageResult;
            }

            // Only spider pages on this site.
            var isCrossDomainRedirect = page.FinalUrl?.IsCrossDomainRedirect(uri, options.PrimaryDomain) == true;

            if (options.IsSpiderEnabled && !isCrossDomainRedirect)
            {
                pageResult.SpiderLinks = await HtmlScanner.FindSpiderLinksAsync(options, (page.ResponseUrl ?? uri).AbsoluteUri, page.HtmlContent, cancellationToken);
            }

            if (options.IncludeResources)
            {
                var resourceUris = await HtmlScanner.FindResourceLinksAsync(page.ResponseUrl ?? uri, page.HtmlContent, options.ResourceDomains, cancellationToken, includeSrcset: true);

                foreach (var resourceUri in resourceUris.Where(x => requestedResources.TryAdd(x, true)))
                {
                    pageResult.ResourceRequestCount++;

                    if (!await RequestResourceAsync(options, resourceUri, uri, cancellationToken))
                    {
                        pageResult.ResourceErrorCount++;
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // ignore
        }
        catch (Exception ex)
        {
            Output.WriteLine($"Error warming {uri}: {ex.Message}");
            pageResult.IsError = true;
        }

        return pageResult;
    }

    private async Task<bool> RequestResourceAsync(WarmOptions options, Uri resourceUri, Uri foundAt, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, resourceUri);
            HttpRequestHelper.ApplyHeaders(request, options.CustomHeaders, options.UserAgent, ((ICrawlOptions)options).GetTrustedDomains(), foundAt);
            using var response = await httpClient.SendAsync(request, cancellationToken);

            var isSuccess = response.IsSuccessStatusCode();

            if (!isSuccess)
            {
                Output.WriteLine($"Failed to retrieve resource {resourceUri} found on {foundAt}. StatusCode: {OutputFormat.StatusCode(response.StatusCode)}");
            }
            else if (options.IsVerbose)
            {
                Output.WriteLine($"{OutputFormat.StatusCode(response.StatusCode)} {resourceUri}");
            }

            return isSuccess;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Output.WriteLine($"Error requesting resource {resourceUri} found on {foundAt}: {ex.Message}");
            return false;
        }
    }
}
