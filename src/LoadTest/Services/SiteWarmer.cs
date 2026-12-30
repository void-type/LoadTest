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
        if (options.IsSpiderEnabled && string.IsNullOrWhiteSpace(options.PrimaryDomain))
        {
            Console.WriteLine("--spider requires --domain. Exiting.");
            return false;
        }

        if (options.ThreadCount < 1)
        {
            Console.WriteLine("--threads must be at least 1. Exiting.");
            return false;
        }

        // Shared by all threads so that each resource is requested once.
        var requestedResources = new ConcurrentDictionary<Uri, bool>();

        var sitemapErrorCount = 0;

        var pages = await siteCrawler.CrawlAsync(options, "Warming site.",
            (uri, _, token) => WarmPageAsync(options, uri, requestedResources, token), run, cancellationToken, () => sitemapErrorCount++);

        if (pages is null)
        {
            return false;
        }

        Console.WriteLine($"{sitemapErrorCount} sitemap errors");

        var pageErrorCount = pages.Count(x => x.IsError);
        Console.WriteLine($"{pageErrorCount} page errors");

        var resourceErrorCount = pages.Sum(x => x.ResourceErrorCount);

        if (options.IncludeResources)
        {
            Console.WriteLine($"{pages.Sum(x => x.ResourceRequestCount)} resource requests, {resourceErrorCount} resource errors");
        }

        var slowestPages = pages
            .Where(x => x.Duration is not null)
            .OrderByDescending(x => x.Duration)
            .Take(SlowestPagesCount)
            .ToArray();

        if (slowestPages.Length > 0)
        {
            Console.WriteLine("Slowest pages:");

            foreach (var page in slowestPages)
            {
                Console.WriteLine($"  {page.Duration!.Value.TotalMilliseconds:F0} ms {page.Url}");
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

            // Relative links on another domain's page would be mistaken for local pages.
            var isCrossDomainRedirect = page.FinalUrl is not null && page.FinalUrl.Host != uri.Host;

            if (options.IsSpiderEnabled && !isCrossDomainRedirect)
            {
                pageResult.SpiderLinks = await HtmlScanner.FindSpiderLinksAsync(options, uri.ToString(), page.HtmlContent, cancellationToken);
            }

            if (options.IncludeResources)
            {
                var resourceUris = await HtmlScanner.FindResourceLinksAsync(page.ResponseUrl ?? uri, page.HtmlContent, options.ResourceDomains, cancellationToken);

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
            Console.WriteLine($"Error warming {uri}: {ex.Message}");
            pageResult.IsError = true;
        }

        return pageResult;
    }

    private async Task<bool> RequestResourceAsync(WarmOptions options, Uri resourceUri, Uri foundAt, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, resourceUri);
            HttpRequestHelper.ApplyHeaders(request, options.CustomHeaders, options.UserAgent);
            using var response = await httpClient.SendAsync(request, cancellationToken);

            var isSuccess = response.IsSuccessStatusCode();

            if (!isSuccess)
            {
                Console.WriteLine($"Failed to retrieve resource {resourceUri} found on {foundAt}. StatusCode: {response.StatusCode}");
            }
            else if (options.IsVerbose)
            {
                Console.WriteLine($"{response.StatusCode} {resourceUri}");
            }

            return isSuccess;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error requesting resource {resourceUri} found on {foundAt}: {ex.Message}");
            return false;
        }
    }
}
