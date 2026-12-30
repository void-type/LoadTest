using LoadTest.Helpers;
using LoadTest.Models;
using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace LoadTest.Services;

/// <summary>
/// Visits each page of a site once, optionally spidering to pages that aren't in the original list.
/// </summary>
public class SiteCrawler(UrlsRetriever urlsRetriever)
{
    /// <summary>
    /// Visit every page and log a summary of the crawl.
    /// </summary>
    /// <remarks>
    /// If no <paramref name="run"/> controller is supplied, a new one is used and the keyboard is listened to for 'p', 'r', and 'q'.
    /// A supplied controller is driven by the caller.
    /// </remarks>
    /// <param name="options">Crawl options.</param>
    /// <param name="startMessage">Logged when the first pass starts.</param>
    /// <param name="visitPageAsync">Visits a page. The bool is true if the page was only found by the spider. Should return a result rather than throw.</param>
    /// <param name="run">Pauses or stops the crawl.</param>
    /// <param name="cancellationToken">Cancels the crawl.</param>
    /// <param name="onSitemapError">Called for each sitemap that can't be read.</param>
    /// <returns>Results of the visited pages, or null if there were no URLs to visit.</returns>
    public async Task<List<TPage>?> CrawlAsync<TPage>(ICrawlOptions options, string startMessage,
        Func<Uri, bool, CancellationToken, Task<TPage>> visitPageAsync, RunController? run, CancellationToken cancellationToken, Action? onSitemapError = null)
        where TPage : ICrawlPageResult
    {
        if (options.IsSpiderEnabled && string.IsNullOrWhiteSpace(options.PrimaryDomain))
        {
            throw new ValidationException("--spider requires --domain if the path is a file.");
        }

        var uris = (await urlsRetriever.GetUrlsAsync(options.SitemapUrl, options.CustomHeaders, options.UserAgent, cancellationToken, onSitemapError, options.GetTrustedDomains()))
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.GetNormalizedUri(options.PrimaryDomain, options.PrimaryDomainEquivalents, null))
            .Where(x => x is not null && PathIsNotExcluded(options, x))
            .Distinct()
            .Select(x => x!)
            .ToArray();

        if (uris.Length == 0)
        {
            Output.WriteLine("No URLs found. Exiting.");
            return null;
        }

        if (options.IsSpiderEnabled && !Array.Exists(uris, x => x.IsOnDomain(options.PrimaryDomain)))
        {
            Output.WriteLine($"None of the URLs are on {options.PrimaryDomain}, so the spider may not find links. Check --domain and --domain-alts.");
        }

        var ownsController = run is null;
        run ??= new RunController();

        await using var keyListener = ownsController ? KeyListener.Start(run) : null;

        Output.WriteLine($"{startMessage} {KeyListener.GetHint(keyListener)}");
        var startTime = run.GetTimestamp();

        var pageResults = new List<TPage>();
        var knownUrls = uris.Select(x => x.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var spiderLinksCount = 0;
        var passes = 0;

        var progress = new ProgressTracker(run, startTime, totalPages: uris.Length);

        await using (ProgressReporter.Start(progress))
        {
            do
            {
                passes++;

                var isSpiderPass = passes > 1;

                var tasks = Enumerable
                    .Range(0, options.ThreadCount)
                    .Select(i => StartThreadAsync(i, uris, options, visitPageAsync, isSpiderPass, run, progress, cancellationToken))
                    .ToArray();

                var passResults = (await Task.WhenAll(tasks)).SelectMany(x => x).ToArray();

                pageResults.AddRange(passResults);

                uris = passResults
                    .SelectMany(x => x.SpiderLinks)
                    .Where(x => PathIsNotExcluded(options, x) && knownUrls.Add(x.ToString()))
                    .ToArray();

                spiderLinksCount += uris.Length;
                progress.AddToTotal(uris.Length);

            } while (uris.Length > 0 && !cancellationToken.IsCancellationRequested && !run.IsQuitRequested);
        }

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
        var safeSeconds = Math.Max(elapsedTime.TotalSeconds, 1);

        Output.WriteLine($"{OutputFormat.Count(pageResults.Count, "page")} in {OutputFormat.Duration(elapsedTime)} = {pageResults.Count / safeSeconds:F2} PPS");

        if (run.PausedTime > TimeSpan.Zero)
        {
            Output.WriteLine($"Time spent paused ({OutputFormat.Duration(run.PausedTime)}) is not counted.");
        }

        if (options.IsSpiderEnabled)
        {
            Output.WriteLine($"Spider found {OutputFormat.Count(spiderLinksCount, "page")} not in the original list. Took {OutputFormat.Count(passes, "pass", "passes")}.");
        }

        return pageResults;
    }

    private static async Task<List<TPage>> StartThreadAsync<TPage>(int threadNumber, Uri[] urls, ICrawlOptions options,
        Func<Uri, bool, CancellationToken, Task<TPage>> visitPageAsync, bool isSpiderPass, RunController run, ProgressTracker progress, CancellationToken cancellationToken)
        where TPage : ICrawlPageResult
    {
        (var initialUrlIndex, var stopUrlIndex) = ThreadHelpers.GetBlockStartAndEnd(threadNumber, options.ThreadCount, urls.Length);

        var threadResults = new List<TPage>();

        if (initialUrlIndex == -1)
        {
            return threadResults;
        }

        var urlIndex = initialUrlIndex;

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                // Hold here while paused. Pages already being processed have finished.
                if (!await run.WaitToContinueAsync(cancellationToken))
                {
                    break;
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }

            var pageResult = await visitPageAsync(urls[urlIndex], isSpiderPass, cancellationToken);
            threadResults.Add(pageResult);
            progress.AddErrors(pageResult.ErrorCount);
            progress.PageFinished();

            if (urlIndex == stopUrlIndex)
            {
                break;
            }

            urlIndex++;

            if (options.IsDelayEnabled)
            {
                try
                {
                    await Task.Delay(500, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    // If the delay is cancelled, we just exit the loop.
                    break;
                }
            }
        }

        if (options.IsVerbose)
        {
            Output.WriteLine($"Thread {threadNumber} ending.");
        }

        return threadResults;
    }

    private static bool PathIsNotExcluded(ICrawlOptions options, Uri uri)
    {
        return !(options.ExcludedUrlsRegexPatterns?.Exists(x => Regex.IsMatch(uri.PathAndQuery, x, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1))) ?? false);
    }
}
