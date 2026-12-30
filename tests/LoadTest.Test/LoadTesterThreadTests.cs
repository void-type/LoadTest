namespace LoadTest.Test;

using LoadTest.Helpers;
using LoadTest.Models;
using LoadTest.Services;

public sealed class LoadTesterThreadTests : IDisposable
{
    private readonly string _urlsPath = Path.GetTempFileName();

    public void Dispose() => File.Delete(_urlsPath);

    private async Task RunAsync(HttpMessageHandler handler, LoadTestOptions options, RunController run)
    {
        using var httpClient = new HttpClient(handler);
        await new LoadTester(httpClient, new UrlsRetriever(httpClient)).RunLoadTestAsync(options, CancellationToken.None, run);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(11)]
    public async Task Timed_runs_use_every_thread(int urlCount)
    {
        const int threadCount = 10;
        await File.WriteAllLinesAsync(_urlsPath, Enumerable.Range(0, urlCount).Select(i => $"https://example.com/{i}"));
        var run = new RunController();
        var handler = new WaitForAllHandler(threadCount, run);

        await RunAsync(handler, new() { SitemapUrl = _urlsPath, ThreadCount = threadCount, SecondsToRun = 60 }, run);

        Assert.Equal(threadCount, handler.MaxConcurrent);
    }

    [Theory]
    [InlineData(1, 10)]
    [InlineData(11, 10)]
    [InlineData(9, 2)]
    public async Task Zero_seconds_requests_each_url_once(int urlCount, int threadCount)
    {
        var urls = Enumerable.Range(0, urlCount).Select(i => $"https://example.com/{i}").ToArray();
        await File.WriteAllLinesAsync(_urlsPath, urls);
        var handler = new FakeHttpMessageHandler();

        await RunAsync(handler, new() { SitemapUrl = _urlsPath, ThreadCount = threadCount, SecondsToRun = 0 }, new());

        Assert.Equal(urls.Order(), handler.Requests.Select(x => x.Url).Order());
    }

    [Fact]
    public async Task Long_runs_do_not_stop_early()
    {
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/a"]);
        var run = new RunController();
        var handler = new FakeHttpMessageHandler();
        handler.OnRequest = _ =>
        {
            if (handler.Requests.Count == 3)
            {
                run.Quit();
            }
        };

        // This many seconds overflows an int when converted to milliseconds.
        await RunAsync(handler, new() { SitemapUrl = _urlsPath, ThreadCount = 1, SecondsToRun = 2_592_000 }, run);

        Assert.Equal(3, handler.Requests.Count);
    }

    [Theory]
    [InlineData("HEAD", "HEAD")]
    [InlineData("post", "POST")]
    public async Task Uses_the_request_method(string method, string expectedMethod)
    {
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/a"]);
        var handler = new FakeHttpMessageHandler();

        await RunAsync(handler, new() { SitemapUrl = _urlsPath, SecondsToRun = 0, RequestMethod = method }, new());

        Assert.Equal(expectedMethod, Assert.Single(handler.Requests).Method);
    }

    /// <summary>
    /// Holds responses until the expected number of requests are waiting, then stops the run. Gives up after a few seconds.
    /// </summary>
    private sealed class WaitForAllHandler(int expectedCount, RunController run) : HttpMessageHandler
    {
        private readonly TaskCompletionSource _allWaiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _concurrent;

        public int MaxConcurrent { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            MaxConcurrent = Math.Max(MaxConcurrent, Interlocked.Increment(ref _concurrent));

            if (MaxConcurrent == expectedCount)
            {
                run.Quit();
                _allWaiting.TrySetResult();
            }

            await Task.WhenAny(_allWaiting.Task, Task.Delay(3000, cancellationToken));
            run.Quit();
            Interlocked.Decrement(ref _concurrent);

            return new HttpResponseMessage();
        }
    }

    [Fact]
    public async Task Custom_headers_are_only_sent_to_resources_on_the_requested_site()
    {
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/old", "https://example.com/page"]);
        var handler = new FakeHttpMessageHandler()
            .AddRedirectedHtml("https://example.com/old", "https://other.com/new", "<html><body><img src=\"/other.png\"></body></html>")
            .AddHtml("https://example.com/page", "<html><body><img src=\"/logo.png\"><img src=\"http://example.com/clear.png\"></body></html>");

        await RunAsync(handler, new() { SitemapUrl = _urlsPath, SecondsToRun = 0, IncludeResources = true, CustomHeaders = ["X-Api-Key: secret"] }, new());

        Assert.Equal(
            ["http://example.com/clear.png", "https://other.com/other.png"],
            handler.Requests.Where(x => !x.Headers.ContainsKey("X-Api-Key")).Select(x => x.Url).Order());
        Assert.Equal(5, handler.Requests.Count);
    }
}
