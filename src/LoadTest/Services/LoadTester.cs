using LoadTest.Helpers;
using LoadTest.Models;
using System.Security.Cryptography;

namespace LoadTest.Services;

public class LoadTester(HttpClient httpClient, UrlsRetriever urlsRetriever)
{

    /// <summary>
    /// Request URLs and log metrics.
    /// </summary>
    /// <remarks>
    /// If no <paramref name="run"/> controller is supplied, a new one is used and the keyboard is listened to for 'p', 'r', and 'q'.
    /// A supplied controller is driven by the caller.
    /// </remarks>
    public async Task<LoadTestThreadMetrics> RunLoadTestAsync(LoadTestOptions options, CancellationToken cancellationToken, RunController? run = null)
    {
        var requestMethod = HttpMethod.Parse(options.RequestMethod);

        var urls = (await urlsRetriever.GetUrlsAsync(options.SitemapUrl, options.CustomHeaders, options.UserAgent, cancellationToken, trustedDomains: options.GetTrustedDomains()))
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.GetNormalizedUri(options.PrimaryDomain, options.PrimaryDomainEquivalents, null))
            .Where(x => x is not null)
            .Select(x => x!.ToString())
            .Distinct()
            .ToArray();

        if (urls.Length == 0)
        {
            Console.WriteLine("No URLs found. Exiting.");
            return new LoadTestThreadMetrics();
        }

        var ownsController = run is null;
        run ??= new RunController();

        await using var keyListener = ownsController ? KeyListener.Start(run) : null;

        Console.WriteLine($"Running load test. {KeyListener.GetHint(keyListener)}");
        var startTime = run.GetTimestamp();

        var tasks = Enumerable
            .Range(0, options.ThreadCount)
            .Select(i => StartThreadAsync(i, urls, startTime, options, requestMethod, httpClient, run, cancellationToken))
            .ToArray();

        var metricCollection = await Task.WhenAll(tasks);

        var metrics = metricCollection.Aggregate(new LoadTestThreadMetrics(), (acc, x) =>
        {
            acc.RequestCount += x.RequestCount;
            acc.MissedRequestCount += x.MissedRequestCount;
            acc.ResourceRequestCount += x.ResourceRequestCount;
            acc.ResourceErrorCount += x.ResourceErrorCount;
            return acc;
        });

        if (cancellationToken.IsCancellationRequested)
        {
            Console.WriteLine("Cancelled.");
        }
        else if (run.IsQuitRequested)
        {
            Console.WriteLine("Stopped.");
        }
        else
        {
            Console.WriteLine("Finished.");
        }

        var elapsedTime = run.GetActiveElapsed(startTime);
        var seconds = elapsedTime.TotalMilliseconds / 1000;
        var safeSeconds = seconds < 1 ? 1 : seconds;

        Console.WriteLine($"{metrics.RequestCount} pages in {elapsedTime} = {metrics.RequestCount / safeSeconds:F2} PPS");

        if (run.PausedTime > TimeSpan.Zero)
        {
            Console.WriteLine($"Time spent paused ({run.PausedTime}) is not counted.");
        }

        var missedPercent = (double)metrics.MissedRequestCount / metrics.RequestCount * 100;
        Console.WriteLine($"{metrics.MissedRequestCount} unintended missed requests = {missedPercent:F2}%");

        if (options.IncludeResources)
        {
            var resourceErrorPercent = metrics.ResourceRequestCount > 0
                ? (double)metrics.ResourceErrorCount / metrics.ResourceRequestCount * 100
                : 0;
            Console.WriteLine($"{metrics.ResourceRequestCount} resource requests, {metrics.ResourceErrorCount} resource errors = {resourceErrorPercent:F2}%");
        }

        return metrics;
    }

    private static async Task<LoadTestThreadMetrics> StartThreadAsync(int threadNumber, string[] urls, long startTime,
        LoadTestOptions options, HttpMethod requestMethod, HttpClient httpClient, RunController run, CancellationToken cancellationToken)
    {
        // Defines if we hit all URLs in the list once or if we run until time limit.
        var shouldHitAllUrlsOnce = options.SecondsToRun < 1;

        // To hit each URL once, each thread gets its own block. Otherwise, every thread cycles through the whole list.
        var (initialUrlIndex, stopUrlIndex) = shouldHitAllUrlsOnce
            ? ThreadHelpers.GetBlockStartAndEnd(threadNumber, options.ThreadCount, urls.Length)
            : (ThreadHelpers.GetStartIndex(threadNumber, options.ThreadCount, urls.Length), -1);

        var metrics = new LoadTestThreadMetrics();
        var trustedDomains = options.GetTrustedDomains();

        if (initialUrlIndex == -1)
        {
            return metrics;
        }

        var urlIndex = initialUrlIndex;

        async Task RequestPageResourcesAsync(HttpResponseMessage pageResponse, string pageUrl)
        {
            try
            {
                var html = await pageResponse.Content.ReadDecodedStringAsync(cancellationToken);
                var pageUri = pageResponse.RequestMessage?.RequestUri ?? new Uri(pageUrl);
                var resourceLinks = await HtmlScanner.FindResourceLinksAsync(pageUri, html, options.ResourceDomains, cancellationToken);

                foreach (var resourceUri in resourceLinks)
                {
                    metrics.ResourceRequestCount++;

                    try
                    {
                        var resourceRequest = new HttpRequestMessage(HttpMethod.Get, resourceUri);
                        HttpRequestHelper.ApplyHeaders(resourceRequest, options.CustomHeaders, options.UserAgent, trustedDomains, new Uri(pageUrl));
                        using var resourceResponse = await httpClient.SendAsync(resourceRequest, cancellationToken);

                        if (!resourceResponse.IsSuccessStatusCode())
                        {
                            metrics.ResourceErrorCount++;
                        }

                        if (options.IsVerbose)
                        {
                            Console.WriteLine($"{resourceResponse.StatusCode} {resourceUri}");
                        }
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        // A request that never completed (timeout, DNS failure, connection refused) is still a resource error.
                        metrics.ResourceErrorCount++;
                        Console.WriteLine($"Error requesting resource {resourceUri}: {ex.Message}");
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error scanning {pageUrl} for resources: {ex.Message}");
            }
        }

        try
        {
            while (true)
            {
                // Hold here while paused. In-flight requests from the previous iteration have already finished.
                if (!await run.WaitToContinueAsync(cancellationToken))
                {
                    break;
                }

                var url = urls[urlIndex];

                var shouldForce404 = options.ChanceOf404 >= 100 || (options.ChanceOf404 > 0
                    && RandomNumberGenerator.GetInt32(0, 100) < options.ChanceOf404);

                if (shouldForce404)
                {
                    url += Guid.NewGuid().ToString();
                }

                metrics.RequestCount++;

                try
                {
                    var request = new HttpRequestMessage(requestMethod, url);
                    HttpRequestHelper.ApplyHeaders(request, options.CustomHeaders, options.UserAgent, trustedDomains);
                    using var response = await httpClient.SendAsync(request, cancellationToken);

                    var isIntendedMiss = shouldForce404 && response.StatusCode == System.Net.HttpStatusCode.NotFound;
                    var isUnintendedMiss = !response.IsSuccessStatusCode() && !isIntendedMiss;

                    if (isUnintendedMiss)
                    {
                        metrics.MissedRequestCount++;
                    }

                    if (options.IsVerbose || isUnintendedMiss)
                    {
                        Console.WriteLine($"{response.StatusCode} {url}");
                    }

                    if (options.IncludeResources && ResponseExtensions.IsHtmlContentType(response.Content.Headers.ContentType?.MediaType))
                    {
                        await RequestPageResourcesAsync(response, url);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // A request that never completed (timeout, DNS failure, connection reset) is an unintended miss
                    // rather than a reason to abort the whole run.
                    metrics.MissedRequestCount++;
                    Console.WriteLine($"Error requesting {url}: {ex.Message}");
                }

                if (shouldHitAllUrlsOnce)
                {
                    if (urlIndex == stopUrlIndex)
                    {
                        // Stop because we hit all the URLs once.
                        break;
                    }
                }
                else if (run.GetActiveElapsed(startTime).TotalSeconds >= options.SecondsToRun)
                {
                    // Stop because time limit.
                    break;
                }

                // Get the next URL, looping around to beginning if at the end.
                urlIndex = (urlIndex + 1) % urls.Length;

                if (options.IsDelayEnabled)
                {
                    // Delay is per-page, not per-request. A page and its resources simulate a single
                    // user loading a page (all resources fetched at once), then pausing before the next.
                    await Task.Delay(500, cancellationToken);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // ignore
        }

        if (options.IsVerbose)
        {
            Console.WriteLine($"Thread {threadNumber} ending.");
        }

        return metrics;
    }
}
