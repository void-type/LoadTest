using LoadTest.Helpers;
using LoadTest.Models;
using PuppeteerSharp;
using System.Diagnostics;

namespace LoadTest.Services;

public class HtmlContentRetriever(HttpClient httpClient) : IDisposable
{
    private readonly SemaphoreSlim _semaphore = new(1);
    private IBrowser? _browser;
    private bool _disposedValue;

    public async Task<HtmlContentRetrieverResult> GetContentAsync(ICrawlOptions config, Uri uri, CancellationToken cancellationToken)
    {
        return config.UseBrowser ?
            await GetBrowserContentAsync(config, uri, cancellationToken) :
            await GetServerContentAsync(config, uri, cancellationToken);
    }

    private async Task<HtmlContentRetrieverResult> GetBrowserContentAsync(ICrawlOptions config, Uri uri, CancellationToken cancellationToken)
    {
        var result = new HtmlContentRetrieverResult();

        try
        {
            var browser = await EnsureBrowserAsync(config, cancellationToken);

            await using var page = await browser.NewPageAsync();

            page.PageError += (sender, eventArgs) =>
            {
                if (config.LogBrowserConsoleErrors)
                {
                    Output.WriteLine($"Browser console error on {uri.OriginalString}: {eventArgs.Message}");
                }
            };

            // Page errors are uncaught exceptions. These are calls to console.error() and browser errors, such as a script that fails to load.
            page.Console += (sender, eventArgs) =>
            {
                if (config.LogBrowserConsoleErrors && eventArgs.Message.Type == ConsoleType.Error)
                {
                    Output.WriteLine($"Browser console error on {uri.OriginalString}: {eventArgs.Message.Text}");
                }
            };

            if (config.CustomHeaders?.Count > 0)
            {
                // Set headers on each request because extra headers for the page would also be sent to other sites, such as third-party scripts.
                var trustedDomains = config.GetTrustedDomains();
                page.Request += async (sender, eventArgs) => await ContinueWithHeadersAsync(eventArgs.Request, config, uri, trustedDomains);
                await page.SetRequestInterceptionAsync(true);
            }

            var stopwatch = Stopwatch.StartNew();
            var response = await page.GoToAsync(uri.OriginalString).WaitAsync(cancellationToken);
            result.Duration = stopwatch.Elapsed;

            var isSuccess = response.IsSuccessStatusCode();
            var isHtml = config.IgnoreContentType || ResponseExtensions.IsHtmlContentType(response.Headers.GetValueOrDefault("content-type"));

            if (config.IsVerbose)
            {
                Output.WriteLine($"{OutputFormat.StatusCode(response.Status)} {uri.OriginalString} - IsHtml: {isHtml}");
            }

            cancellationToken.ThrowIfCancellationRequested();

            // Wait for JS to render (you may need to adjust the wait time)
            // Alternatively, you could listen for JavaScript event if you can make the app emit one when it's done with initial rendering.
            await Task.Delay(100, cancellationToken);

            result.ResponseUrl = new Uri(response.Url);
            result.FinalUrl = response.Url.GetNormalizedUri(config.PrimaryDomain, config.PrimaryDomainEquivalents, uri.ToString());
            result.StatusCode = (int)response.Status;
            result.IsRetrieveError = !isSuccess || (config.IsHtmlRequired && !isHtml);

            if (result.IsRetrieveError)
            {
                Output.WriteLine($"Failed to retrieve HTML content for {uri.OriginalString}. StatusCode: {OutputFormat.StatusCode(response.Status)}, IsHtml: {isHtml}");
            }
            else if (isHtml)
            {
                result.HtmlContent = await page.GetContentAsync();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            result.IsRetrieveError = true;
            return result;
        }
        catch (NavigationException ex) when (!config.IsHtmlRequired && ex.Message.Contains("net::ERR_ABORTED"))
        {
            // The browser aborts navigation to file downloads.
            return await GetServerContentAsync(config, uri, cancellationToken);
        }
        catch (Exception ex)
        {
            Output.WriteLine($"Error retrieving HTML content for {uri.OriginalString}: {ex.Message}");
            result.IsRetrieveError = true;
        }

        return result;
    }

    private async Task<HtmlContentRetrieverResult> GetServerContentAsync(ICrawlOptions config, Uri uri, CancellationToken cancellationToken)
    {
        var result = new HtmlContentRetrieverResult();

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);

            HttpRequestHelper.ApplyHeaders(request, config.CustomHeaders, config.UserAgent, config.GetTrustedDomains());

            var stopwatch = Stopwatch.StartNew();
            using var response = await httpClient.SendAsync(request, cancellationToken);
            result.Duration = stopwatch.Elapsed;

            var isSuccess = response.IsSuccessStatusCode();
            var isHtml = config.IgnoreContentType || ResponseExtensions.IsHtmlContentType(response.Content.Headers.ContentType?.MediaType);

            if (config.IsVerbose)
            {
                Output.WriteLine($"{OutputFormat.StatusCode(response.StatusCode)} {uri.OriginalString} - IsHtml: {isHtml}");
            }

            result.ResponseUrl = response.RequestMessage?.RequestUri;
            result.FinalUrl = response.RequestMessage?.RequestUri?.OriginalString
                .GetNormalizedUri(config.PrimaryDomain, config.PrimaryDomainEquivalents, uri.ToString());
            result.StatusCode = (int)response.StatusCode;
            result.IsRetrieveError = !isSuccess || (config.IsHtmlRequired && !isHtml);

            if (result.IsRetrieveError)
            {
                Output.WriteLine($"Failed to retrieve HTML content for {uri.OriginalString}. StatusCode: {OutputFormat.StatusCode(response.StatusCode)}, IsHtml: {isHtml}");
            }
            else if (isHtml)
            {
                result.HtmlContent = await response.Content.ReadDecodedStringAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            result.IsRetrieveError = true;
            return result;
        }
        catch (Exception ex)
        {
            Output.WriteLine($"Error retrieving HTML content for {uri.OriginalString}: {ex.Message}");
            result.IsRetrieveError = true;
        }

        return result;
    }

    private static async Task ContinueWithHeadersAsync(IRequest request, ICrawlOptions config, Uri pageUri, string?[] trustedDomains)
    {
        try
        {
            if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var requestUri))
            {
                await request.ContinueAsync();
                return;
            }

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var customHeaders = HttpRequestHelper.GetHeadersFor(config.CustomHeaders, pageUri, requestUri, trustedDomains);

            foreach (var (key, value) in request.Headers.Concat(customHeaders))
            {
                headers[key] = value;
            }

            await request.ContinueAsync(new Payload { Headers = headers });
        }
        catch (Exception ex)
        {
            // This runs in an event handler, so throwing would end the app.
            try
            {
                // Without this, the page waits for the request until it times out.
                await request.AbortAsync(RequestAbortErrorCode.Failed);
                Output.WriteLine($"Error requesting {request.Url} from {pageUri.OriginalString}: {ex.Message}");
            }
            catch (Exception abortException)
            {
                // The page likely closed before the request could continue, which isn't a problem.
                if (config.IsVerbose)
                {
                    Output.WriteLine($"Error stopping request {request.Url} from {pageUri.OriginalString}: {abortException.Message}");
                }
            }
        }
    }

    private async Task<IBrowser> EnsureBrowserAsync(ICrawlOptions config, CancellationToken cancellationToken)
    {
        if (_browser is not null)
        {
            return _browser;
        }

        await _semaphore.WaitAsync(cancellationToken);

        try
        {
            return _browser ??= await CreateBrowserAsync(config);
        }
        finally
        {
            _semaphore.Release();
        }
    }

    private static async Task<IBrowser> CreateBrowserAsync(ICrawlOptions config)
    {
        var browserFetcher = new BrowserFetcher();
        await browserFetcher.DownloadAsync();

        var launchOptions = new LaunchOptions
        {
            Headless = true,
            DefaultViewport = new ViewPortOptions
            {
                Width = 1920,
                Height = 1080
            }
        };

        if (!string.IsNullOrWhiteSpace(config.UserAgent))
        {
            launchOptions.Args = new[] { $"--user-agent={config.UserAgent}" };
        }

        return await Puppeteer.LaunchAsync(launchOptions);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!_disposedValue)
        {
            if (disposing)
            {
                _browser?.Dispose();
            }

            _disposedValue = true;
        }
    }

    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}
