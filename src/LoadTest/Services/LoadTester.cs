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
            Output.WriteLine("No URLs found. Exiting.");
            return new LoadTestThreadMetrics();
        }

        var ownsController = run is null;
        run ??= new RunController();

        await using var keyListener = ownsController ? KeyListener.Start(run) : null;

        Output.WriteLine($"Running load test. {KeyListener.GetHint(keyListener)}");
        var startTime = run.GetTimestamp();

        var progress = options.SecondsToRun < 1
            ? new ProgressTracker(run, startTime, totalPages: urls.Length)
            : new ProgressTracker(run, startTime, timeLimit: TimeSpan.FromSeconds(options.SecondsToRun));

        var failures = new FailureLog(Output.WriteLine, shouldShowRepeats: options.IsVerbose);

        LoadTestThreadMetrics[] metricCollection;

        await using (ProgressReporter.Start(progress))
        {
            var tasks = Enumerable
                .Range(0, options.ThreadCount)
                .Select(i => StartThreadAsync(i, urls, startTime, options, requestMethod, httpClient, run, progress, failures, cancellationToken))
                .ToArray();

            metricCollection = await Task.WhenAll(tasks);
        }

        var metrics = metricCollection.Aggregate(new LoadTestThreadMetrics(), (acc, x) =>
        {
            acc.RequestCount += x.RequestCount;
            acc.MissedRequestCount += x.MissedRequestCount;
            acc.IntentionalMissCount += x.IntentionalMissCount;
            acc.ResourceRequestCount += x.ResourceRequestCount;
            acc.ResourceErrorCount += x.ResourceErrorCount;
            return acc;
        });

        if (cancellationToken.IsCancellationRequested)
        {
            Output.WriteLine("Cancelled.");
        }
        else if (run.IsQuitRequested)
        {
            Output.WriteLine("Stopped.");
        }
        else
        {
            Output.WriteLine("Finished.");
        }

        var elapsedTime = run.GetActiveElapsed(startTime);
        var seconds = elapsedTime.TotalMilliseconds / 1000;
        var safeSeconds = seconds < 1 ? 1 : seconds;

        Output.WriteLine($"{OutputFormat.Count(metrics.RequestCount, "page")} in {OutputFormat.Duration(elapsedTime)} = {metrics.RequestCount / safeSeconds:F2} PPS");

        if (run.PausedTime > TimeSpan.Zero)
        {
            Output.WriteLine($"Time spent paused ({OutputFormat.Duration(run.PausedTime)}) is not counted.");
        }

        Output.WriteLine($"{OutputFormat.Count(metrics.MissedRequestCount, "failed request")} = {OutputFormat.Percent(metrics.MissedRequestCount, metrics.RequestCount)}");

        if (options.ChanceOf404 > 0)
        {
            Output.WriteLine($"{OutputFormat.Count(metrics.IntentionalMissCount, "intentional 404")}, not counted as failed");
        }

        if (options.IncludeResources)
        {
            Output.WriteLine($"{OutputFormat.Count(metrics.ResourceRequestCount, "resource request")}, {OutputFormat.Count(metrics.ResourceErrorCount, "resource error")} = {OutputFormat.Percent(metrics.ResourceErrorCount, metrics.ResourceRequestCount)}");
        }

        failures.WriteSummary();

        return metrics;
    }

    private static async Task<LoadTestThreadMetrics> StartThreadAsync(int threadNumber, string[] urls, long startTime,
        LoadTestOptions options, HttpMethod requestMethod, HttpClient httpClient, RunController run, ProgressTracker progress, FailureLog failures, CancellationToken cancellationToken)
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

        // Failures that only differ by the random text are counted together.
        void AddFailure(string message, string? randomText)
        {
            var groupedMessage = randomText is null ? message : message.Replace(randomText, "{random}", StringComparison.OrdinalIgnoreCase);
            failures.Add(groupedMessage, message);
        }

        async Task RequestPageResourcesAsync(HttpResponseMessage pageResponse, string pageUrl, string? randomText)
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

                        var message = $"{OutputFormat.StatusCode(resourceResponse.StatusCode)} {resourceUri}";

                        if (!resourceResponse.IsSuccessStatusCode())
                        {
                            metrics.ResourceErrorCount++;
                            progress.AddErrors(1);
                            AddFailure(message, randomText);
                        }
                        else if (options.IsVerbose)
                        {
                            Output.WriteLine(message);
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
                        progress.AddErrors(1);
                        AddFailure($"Error requesting resource {resourceUri}: {ex.Message}", randomText);
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                AddFailure($"Error scanning {pageUrl} for resources: {ex.Message}", randomText);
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

                var randomText = shouldForce404 ? Guid.NewGuid().ToString() : null;
                url += randomText;

                metrics.RequestCount++;

                try
                {
                    var request = new HttpRequestMessage(requestMethod, url);
                    HttpRequestHelper.ApplyHeaders(request, options.CustomHeaders, options.UserAgent, trustedDomains);
                    using var response = await httpClient.SendAsync(request, cancellationToken);

                    var isIntendedMiss = shouldForce404 && response.StatusCode == System.Net.HttpStatusCode.NotFound;
                    var isUnintendedMiss = !response.IsSuccessStatusCode() && !isIntendedMiss;

                    if (isIntendedMiss)
                    {
                        metrics.IntentionalMissCount++;
                    }

                    var statusCode = OutputFormat.StatusCode(response.StatusCode);

                    if (isUnintendedMiss)
                    {
                        metrics.MissedRequestCount++;
                        progress.AddErrors(1);
                        AddFailure($"{statusCode} {url}", randomText);
                    }
                    else if (options.IsVerbose)
                    {
                        Output.WriteLine($"{statusCode} {url}");
                    }

                    if (options.IncludeResources && ResponseExtensions.IsHtmlContentType(response.Content.Headers.ContentType?.MediaType))
                    {
                        await RequestPageResourcesAsync(response, url, randomText);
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
                    progress.AddErrors(1);
                    AddFailure($"Error requesting {url}: {ex.Message}", randomText);
                }

                progress.PageFinished();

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
            Output.WriteLine($"Thread {threadNumber} ending.");
        }

        return metrics;
    }
}
