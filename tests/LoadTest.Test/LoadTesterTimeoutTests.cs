namespace LoadTest.Test;

using LoadTest.Helpers;
using LoadTest.Models;
using LoadTest.Services;

public sealed class LoadTesterTimeoutTests : IDisposable
{
    private readonly string _urlsPath = Path.GetTempFileName();

    public void Dispose() => File.Delete(_urlsPath);

    [Theory]
    [InlineData("https://example.com/a", 1, 0)]
    [InlineData("https://example.com/logo.png", 0, 2)]
    public async Task Timed_out_request_is_an_error_and_does_not_stop_the_thread(string timedOutUrl, int expectedMisses, int expectedResourceErrors)
    {
        const string html = "<html><body><img src=\"/logo.png\"></body></html>";
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/a", "https://example.com/b"]);

        var handler = new FakeHttpMessageHandler()
            .AddHtml("https://example.com/a", html)
            .AddHtml("https://example.com/b", html)
            .Add("https://example.com/logo.png", "png");

        handler.OnRequest = x =>
        {
            if (x.Url == timedOutUrl)
            {
                // HttpClient throws this on timeout, without the caller's token being cancelled.
                throw new TaskCanceledException("Timed out.");
            }
        };

        var httpClient = handler.CreateClient();
        var options = new LoadTestOptions { SitemapUrl = _urlsPath, ThreadCount = 1, SecondsToRun = 0, IncludeResources = true };

        var metrics = await new LoadTester(httpClient, new UrlsRetriever(httpClient)).RunLoadTestAsync(options, CancellationToken.None, new RunController());

        Assert.Contains(handler.Requests, x => x.Url == "https://example.com/b");
        Assert.Equal(expectedMisses, metrics.MissedRequestCount);
        Assert.Equal(expectedResourceErrors, metrics.ResourceErrorCount);
    }
}
