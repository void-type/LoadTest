namespace LoadTest.Test;

using LoadTest.Helpers;
using LoadTest.Models;
using LoadTest.Services;

public sealed class LoadTesterTimeoutTests : IDisposable
{
    private readonly string _urlsPath = Path.GetTempFileName();

    public void Dispose() => File.Delete(_urlsPath);

    [Theory]
    [InlineData("https://example.com/a")]
    [InlineData("https://example.com/logo.png")]
    public async Task Timed_out_request_does_not_stop_the_thread(string timedOutUrl)
    {
        const string html = "<html><body><img src=\"/logo.png\"></body></html>";
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/a", "https://example.com/b"]);

        var handler = new FakeHttpMessageHandler()
            .AddHtml("https://example.com/a", html)
            .AddHtml("https://example.com/b", html);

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

        await new LoadTester(httpClient, new UrlsRetriever(httpClient)).RunLoadTestAsync(options, CancellationToken.None, new RunController());

        Assert.Contains(handler.Requests, x => x.Url == "https://example.com/b");
    }
}
