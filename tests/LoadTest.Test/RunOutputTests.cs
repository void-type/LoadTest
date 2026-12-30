namespace LoadTest.Test;

using LoadTest.Helpers;
using LoadTest.Models;
using LoadTest.Services;
using System.Net;

/// <summary>
/// Checks what a whole run shows. The output is shared by the app, so these can't run at the same time as other tests.
/// </summary>
[CollectionDefinition(nameof(RunOutputTests), DisableParallelization = true)]
[Collection(nameof(RunOutputTests))]
public sealed class RunOutputTests : IDisposable
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

    private readonly OutputWriter _originalWriter = Output.Writer;
    private readonly RecordingWriter _output = new();
    private readonly string _urlsPath = Path.GetTempFileName();
    private readonly FakeHttpMessageHandler _handler = new();
    private readonly RunController _run = new();

    public RunOutputTests()
    {
        Output.Writer = new OutputWriter(() => _output, () => _output, () => 200);
    }

    public void Dispose()
    {
        Output.Writer = _originalWriter;
        _output.Dispose();
        File.Delete(_urlsPath);
    }

    private async Task RunLoadAsync(LoadTestOptions options)
    {
        var httpClient = _handler.CreateClient();
        await new LoadTester(httpClient, new UrlsRetriever(httpClient)).RunLoadTestAsync(options, CancellationToken.None, _run).WaitAsync(_timeout);
    }

    private async Task WaitForOutputAsync(string expected)
    {
        using var cts = new CancellationTokenSource(_timeout);

        while (!_output.ToString().Contains(expected))
        {
            Assert.False(cts.IsCancellationRequested, $"Expected \"{expected}\" in: {_output}");
            await Task.Delay(20, CancellationToken.None);
        }
    }

    private string[] GetSummary()
    {
        return _output.ToString().Split(Environment.NewLine).SkipWhile(x => !x.StartsWith("Most frequent failures:")).Skip(1).Where(x => x.Length > 0).ToArray();
    }

    [Fact]
    public async Task Load_status_counts_finished_pages_and_errors()
    {
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/a", "https://example.com/missing", "https://example.com/b"]);
        _handler.AddHtml("https://example.com/a", "a").AddHtml("https://example.com/b", "b");
        _handler.OnRequest = x =>
        {
            if (x.Url.EndsWith("/missing"))
            {
                _run.Pause();
            }
        };

        var load = RunLoadAsync(new LoadTestOptions { SitemapUrl = _urlsPath, ThreadCount = 1, SecondsToRun = 0 });
        await WaitForOutputAsync("Paused | 2/3 pages (66%) | 1 error | ");
        _run.Resume();
        await load;

        Assert.Equal(["  1x 404 NotFound https://example.com/missing"], GetSummary());
    }

    [Fact]
    public async Task Warm_status_counts_errors_and_pages_found_by_the_spider()
    {
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/a"]);
        _handler.AddHtml("https://example.com/a", "<a href=\"/missing\">1</a><a href=\"/b\">2</a>").AddHtml("https://example.com/b", "b");
        _handler.OnRequest = x =>
        {
            if (x.Url.EndsWith("/missing"))
            {
                _run.Pause();
            }
        };

        var httpClient = _handler.CreateClient();
        var warmer = new SiteWarmer(httpClient, new SiteCrawler(new UrlsRetriever(httpClient)), new HtmlContentRetriever(httpClient));
        var options = new WarmOptions { SitemapUrl = _urlsPath, ThreadCount = 1, IsSpiderEnabled = true, PrimaryDomain = "example.com" };

        var warm = warmer.WarmAsync(options, CancellationToken.None, _run);
        await WaitForOutputAsync("Paused | 2/3 pages (66%) | 1 error | ");
        _run.Resume();
        await warm.WaitAsync(_timeout);
    }

    [Fact]
    public async Task Archive_shows_where_the_results_are()
    {
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/a"]);
        _handler.AddHtml("https://example.com/a", "a");
        var folder = Path.Combine(Path.GetTempPath(), "LoadTestTests", Guid.NewGuid().ToString("N"));

        try
        {
            var httpClient = _handler.CreateClient();
            var archiver = new PageArchiver(new SiteCrawler(new UrlsRetriever(httpClient)), new HtmlContentRetriever(httpClient));
            await archiver.ArchiveHtmlAsync(new PageArchiveOptions { SitemapUrl = _urlsPath, OutputPath = folder }, CancellationToken.None, _run).WaitAsync(_timeout);

            const string label = "Results saved to ";
            var line = Assert.Single(_output.ToString().Split(Environment.NewLine), x => x.StartsWith(label));
            Assert.True(File.Exists(line[label.Length..]));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Failures_on_random_urls_are_counted_together()
    {
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/a"]);
        _handler.OnRequest = x =>
        {
            // The 404 page has a missing resource relative to the random URL.
            if (!x.Url.EndsWith(".css"))
            {
                _handler.Add(x.Url, () => new HttpResponseMessage(HttpStatusCode.InternalServerError)
                {
                    RequestMessage = new HttpRequestMessage(HttpMethod.Get, $"{x.Url}/"),
                    Content = new StringContent("<link rel=\"stylesheet\" href=\"site.css\">", null, "text/html"),
                });
            }
        };

        await RunLoadAsync(new LoadTestOptions { SitemapUrl = _urlsPath, ThreadCount = 1, SecondsToRun = 1, ChanceOf404 = 100, IncludeResources = true });

        var summary = GetSummary();
        Assert.Equal(2, summary.Length);
        Assert.Contains(summary, x => x.EndsWith("x 500 InternalServerError https://example.com/a{random}"));
        Assert.Contains(summary, x => x.EndsWith("x 404 NotFound https://example.com/a{random}/site.css"));
        Assert.DoesNotContain(summary, x => x.StartsWith("  1x"));
    }
}
