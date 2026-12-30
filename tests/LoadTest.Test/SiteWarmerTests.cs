namespace LoadTest.Test;

using LoadTest.Helpers;
using LoadTest.Models;
using LoadTest.Services;
using System.ComponentModel.DataAnnotations;
using System.Net;

public sealed class SiteWarmerTests : IDisposable
{
    private readonly string _urlsPath = Path.GetTempFileName();
    private readonly FakeHttpMessageHandler _handler = new();
    private readonly HtmlContentRetriever _retriever;
    private readonly SiteWarmer _warmer;

    public SiteWarmerTests()
    {
        var httpClient = _handler.CreateClient();
        _retriever = new HtmlContentRetriever(httpClient);
        _warmer = new SiteWarmer(httpClient, new SiteCrawler(new UrlsRetriever(httpClient)), _retriever);
    }

    public void Dispose()
    {
        _retriever.Dispose();
        File.Delete(_urlsPath);
    }

    private Task<bool> WarmAsync(WarmOptions options, RunController run = null, CancellationToken cancellationToken = default) =>
        _warmer.WarmAsync(options, cancellationToken, run ?? new RunController());

    private void SetUrls(params string[] urls) => File.WriteAllLines(_urlsPath, urls);

    private string[] RequestedUrls() => [.. _handler.Requests.Select(x => x.Url).Order()];

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(20)]
    public async Task Requests_every_page_once(int threadCount)
    {
        var urls = Enumerable.Range(1, 9).Select(i => $"https://example.com/page{i}").ToArray();
        SetUrls([.. urls, urls[0]]);

        foreach (var url in urls)
        {
            _handler.AddHtml(url, "<html><body>hi</body></html>");
        }

        Assert.True(await WarmAsync(new() { SitemapUrl = _urlsPath, ThreadCount = threadCount }));
        Assert.Equal(urls, RequestedUrls());
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Fails_when_a_page_fails(HttpStatusCode statusCode)
    {
        SetUrls("https://example.com/bad", "https://example.com/good");
        _handler.Add("https://example.com/bad", statusCode);
        _handler.AddHtml("https://example.com/good", "<html></html>");

        Assert.False(await WarmAsync(new() { SitemapUrl = _urlsPath, ThreadCount = 1 }));
        Assert.Equal(2, _handler.Requests.Count);
    }

    [Fact]
    public async Task Timed_out_page_fails_without_stopping_the_run()
    {
        SetUrls("https://example.com/slow", "https://example.com/good");
        _handler.AddHtml("https://example.com/good", "<html></html>");
        _handler.OnRequest = x =>
        {
            if (x.Url.EndsWith("/slow"))
            {
                throw new TaskCanceledException("Timed out.");
            }
        };

        Assert.False(await WarmAsync(new() { SitemapUrl = _urlsPath, ThreadCount = 1 }));
        Assert.Equal(2, _handler.Requests.Count);
    }

    [Fact]
    public async Task Non_html_page_is_a_success_and_is_not_scanned()
    {
        SetUrls("https://example.com/file.pdf");
        _handler.Add("https://example.com/file.pdf", "<img src=\"/missing.png\">");

        Assert.True(await WarmAsync(new() { SitemapUrl = _urlsPath, IncludeResources = true }));
    }

    [Fact]
    public async Task Fails_but_warms_the_rest_when_a_child_sitemap_fails()
    {
        _handler.Add("https://example.com/sitemap.xml", "<sitemapindex><sitemap><loc>https://example.com/missing.xml</loc></sitemap><sitemap><loc>https://example.com/ok.xml</loc></sitemap></sitemapindex>");
        _handler.Add("https://example.com/ok.xml", "<urlset><url><loc>https://example.com/a</loc></url></urlset>");
        _handler.AddHtml("https://example.com/a", "<html></html>");

        Assert.False(await WarmAsync(new() { SitemapUrl = "https://example.com/sitemap.xml" }));
        Assert.Contains("https://example.com/a", RequestedUrls());
    }

    [Fact]
    public async Task Timed_out_robots_and_sitemap_fail_without_throwing()
    {
        _handler.OnRequest = _ => throw new TaskCanceledException("Timed out.");

        Assert.False(await WarmAsync(new() { SitemapUrl = "https://example.com" }));
        Assert.Equal(["https://example.com/robots.txt", "https://example.com/sitemap.xml"], RequestedUrls());
    }

    [Fact]
    public async Task Spider_keeps_the_port()
    {
        SetUrls("https://localhost:5111/a");
        _handler.AddHtml("https://localhost:5111/a", "<html><body><a href=\"/b\">b</a></body></html>");
        _handler.AddHtml("https://localhost:5111/b", "<html></html>");

        Assert.True(await WarmAsync(new() { SitemapUrl = _urlsPath, IsSpiderEnabled = true, PrimaryDomain = "localhost" }));
        Assert.Equal(["https://localhost:5111/a", "https://localhost:5111/b"], RequestedUrls());
    }

    [Fact]
    public async Task Fails_when_there_are_no_urls()
    {
        Assert.False(await WarmAsync(new() { SitemapUrl = _urlsPath }));
    }

    [Fact]
    public async Task Requests_each_resource_once_for_the_whole_site()
    {
        const string html = "<html><head><link rel=\"stylesheet\" href=\"/Site.css?v=1\"></head><body><img src=\"/logo.png\"></body></html>";
        SetUrls("https://example.com/a", "https://example.com/b");
        _handler.AddHtml("https://example.com/a", html);
        _handler.AddHtml("https://example.com/b", html);
        _handler.Add("https://example.com/Site.css?v=1", "css");
        _handler.Add("https://example.com/logo.png", "png");

        Assert.True(await WarmAsync(new() { SitemapUrl = _urlsPath, IncludeResources = true }));
        Assert.Equal(
            new[] { "https://example.com/a", "https://example.com/b", "https://example.com/logo.png", "https://example.com/Site.css?v=1" }.Order(),
            RequestedUrls());
    }

    [Fact]
    public async Task Fails_when_a_resource_fails()
    {
        SetUrls("https://example.com/a");
        _handler.AddHtml("https://example.com/a", "<html><body><img src=\"/missing.png\"></body></html>");

        Assert.False(await WarmAsync(new() { SitemapUrl = _urlsPath, IncludeResources = true }));
    }

    [Fact]
    public async Task Ignores_resources_by_default()
    {
        SetUrls("https://example.com/a");
        _handler.AddHtml("https://example.com/a", "<html><body><img src=\"/missing.png\"></body></html>");

        Assert.True(await WarmAsync(new() { SitemapUrl = _urlsPath }));
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task Spider_requests_each_linked_page_once()
    {
        const string html = "<html><body><a href=\"/a\">a</a><a href=\"/b\">b</a><a href=\"/c\">c</a><a href=\"/skip\">skip</a><a href=\"https://other.com/\">x</a></body></html>";
        SetUrls("https://example.com/a");
        _handler.AddHtml("https://example.com/a", html);
        _handler.AddHtml("https://example.com/b", html);
        _handler.AddHtml("https://example.com/c", html);

        Assert.True(await WarmAsync(new()
        {
            SitemapUrl = _urlsPath,
            IsSpiderEnabled = true,
            PrimaryDomain = "example.com",
            ExcludedUrlsRegexPatterns = ["^/skip"],
        }));
        Assert.Equal(["https://example.com/a", "https://example.com/b", "https://example.com/c"], RequestedUrls());
    }

    [Fact]
    public async Task Spider_without_a_domain_fails_before_requesting()
    {
        SetUrls("https://example.com/a");

        await Assert.ThrowsAsync<ValidationException>(() => WarmAsync(new() { SitemapUrl = _urlsPath, IsSpiderEnabled = true }));
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task Spider_uses_the_domain_of_the_path()
    {
        _handler.Add("https://localhost:5111/sitemap.xml", "<urlset><url><loc>https://localhost:5111/a</loc></url></urlset>");
        _handler.AddHtml("https://localhost:5111/a", "<html><body><a href=\"b\">b</a></body></html>");
        _handler.AddHtml("https://localhost:5111/b", "<html></html>");

        Assert.True(await WarmAsync(new() { SitemapUrl = "https://localhost:5111/sitemap.xml", IsSpiderEnabled = true }));
        Assert.Contains("https://localhost:5111/b", RequestedUrls());
    }

    [Fact]
    public async Task Relative_spider_links_resolve_against_the_redirected_url()
    {
        SetUrls("https://example.com/docs");
        _handler.AddRedirectedHtml("https://example.com/docs", "https://example.com/docs/", "<html><body><a href=\"intro\">intro</a></body></html>");
        _handler.AddHtml("https://example.com/docs/intro", "<html></html>");

        Assert.True(await WarmAsync(new() { SitemapUrl = _urlsPath, IsSpiderEnabled = true, PrimaryDomain = "example.com" }));
        Assert.Contains("https://example.com/docs/intro", RequestedUrls());
    }

    [Fact]
    public async Task Requests_every_srcset_image()
    {
        SetUrls("https://example.com/a");
        _handler.AddHtml("https://example.com/a", "<html><body><img src=\"/1.png\" srcset=\"/2.png 2x\"></body></html>");
        _handler.Add("https://example.com/1.png", "png");
        _handler.Add("https://example.com/2.png", "png");

        Assert.True(await WarmAsync(new() { SitemapUrl = _urlsPath, IncludeResources = true }));
        Assert.Equal(["https://example.com/1.png", "https://example.com/2.png", "https://example.com/a"], RequestedUrls());
    }

    [Fact]
    public async Task Cancelling_fails_and_stops_the_run()
    {
        SetUrls("https://example.com/a", "https://example.com/b");
        _handler.AddHtml("https://example.com/a", "<html></html>");
        using var cts = new CancellationTokenSource();
        _handler.OnRequest = _ => cts.Cancel();

        Assert.False(await WarmAsync(new() { SitemapUrl = _urlsPath, ThreadCount = 1 }, cancellationToken: cts.Token));
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task Quit_stops_before_the_next_page()
    {
        SetUrls("https://example.com/a", "https://example.com/b");
        _handler.AddHtml("https://example.com/a", "<html></html>");
        var run = new RunController();
        _handler.OnRequest = _ => run.Quit();

        Assert.True(await WarmAsync(new() { SitemapUrl = _urlsPath, ThreadCount = 1 }, run));
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task Timed_out_resource_fails_without_stopping_the_run()
    {
        SetUrls("https://example.com/a", "https://example.com/b");
        _handler.AddHtml("https://example.com/a", "<html><body><img src=\"/slow.png\"></body></html>");
        _handler.AddHtml("https://example.com/b", "<html></html>");
        _handler.OnRequest = x =>
        {
            if (x.Url.EndsWith("/slow.png"))
            {
                throw new TaskCanceledException("Timed out.");
            }
        };

        Assert.False(await WarmAsync(new() { SitemapUrl = _urlsPath, ThreadCount = 1, IncludeResources = true }));
        Assert.Contains("https://example.com/b", RequestedUrls());
    }

    [Fact]
    public async Task Relative_resources_resolve_against_the_redirected_url()
    {
        SetUrls("https://example.com/old");
        _handler.AddRedirectedHtml("https://example.com/old", "https://example.com/New/", "<html><body><img src=\"logo.png\"></body></html>");
        _handler.Add("https://example.com/New/logo.png", "png");

        Assert.True(await WarmAsync(new() { SitemapUrl = _urlsPath, IncludeResources = true }));
        Assert.Contains("https://example.com/New/logo.png", RequestedUrls());
    }

    [Fact]
    public async Task Does_not_spider_pages_redirected_to_another_domain()
    {
        SetUrls("https://example.com/old");
        _handler.AddRedirectedHtml("https://example.com/old", "https://other.com/", "<html><body><a href=\"/about\">about</a></body></html>");

        Assert.True(await WarmAsync(new() { SitemapUrl = _urlsPath, IsSpiderEnabled = true, PrimaryDomain = "example.com" }));
        Assert.Equal(["https://example.com/old"], RequestedUrls());
    }

    [Fact]
    public async Task Spiders_pages_redirected_to_the_primary_domain()
    {
        SetUrls("https://example.com/a");
        _handler.AddRedirectedHtml("https://example.com/a", "https://www.example.com/a", "<html><body><a href=\"/b\">b</a></body></html>");
        _handler.AddHtml("https://www.example.com/b", "<html></html>");

        Assert.True(await WarmAsync(new() { SitemapUrl = _urlsPath, IsSpiderEnabled = true, PrimaryDomain = "www.example.com" }));
        Assert.Contains("https://www.example.com/b", RequestedUrls());
    }

    [Fact]
    public async Task Sends_custom_headers_with_pages_and_resources()
    {
        SetUrls("https://example.com/a");
        _handler.AddHtml("https://example.com/a", "<html><body><img src=\"/logo.png\"></body></html>");
        _handler.Add("https://example.com/logo.png", "png");

        await WarmAsync(new() { SitemapUrl = _urlsPath, IncludeResources = true, UserAgent = "warmer", CustomHeaders = ["X-Test: yes"] });

        Assert.Equal(2, _handler.Requests.Count);
        Assert.All(_handler.Requests, x =>
        {
            Assert.Equal("warmer", x.Headers["User-Agent"]);
            Assert.Equal("yes", x.Headers["X-Test"]);
        });
    }

    [Fact]
    public async Task Spiders_and_warms_resources_of_xhtml_pages()
    {
        SetUrls("https://example.com/xhtml");
        _handler.Add("https://example.com/xhtml", () => new(HttpStatusCode.OK)
        {
            Content = new StringContent("<html><body><a href=\"/linked\">x</a><img src=\"/logo.png\"/></body></html>", System.Text.Encoding.UTF8, "application/xhtml+xml"),
        });
        _handler.AddHtml("https://example.com/linked", "<html></html>").Add("https://example.com/logo.png", "png");

        Assert.True(await WarmAsync(new() { SitemapUrl = _urlsPath, IsSpiderEnabled = true, IncludeResources = true, PrimaryDomain = "example.com" }));
        Assert.Equal(["https://example.com/linked", "https://example.com/logo.png", "https://example.com/xhtml"], RequestedUrls());
    }

    [Fact]
    public async Task Custom_headers_are_only_sent_to_resources_on_the_requested_site()
    {
        SetUrls("https://example.com/old", "https://example.com/page");
        _handler.AddRedirectedHtml("https://example.com/old", "https://other.com/new", "<html><body><img src=\"/other.png\"></body></html>")
            .AddHtml("https://example.com/page", "<html><body><img src=\"/logo.png\"><img src=\"http://example.com/clear.png\"><img src=\"https://cdn.com/cdn.png\"></body></html>");

        await WarmAsync(new() { SitemapUrl = _urlsPath, IncludeResources = true, ResourceDomains = ["cdn.com"], CustomHeaders = ["X-Api-Key: secret"] });

        Assert.Equal(
            ["http://example.com/clear.png", "https://other.com/other.png"],
            _handler.Requests.Where(x => !x.Headers.ContainsKey("X-Api-Key")).Select(x => x.Url).Order());
        Assert.Equal(6, _handler.Requests.Count);
    }
}
