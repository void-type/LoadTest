namespace LoadTest.Test;

using CsvHelper;
using LoadTest.Models;
using LoadTest.Services;
using System.Globalization;

public sealed class PageArchiverSaveTests : IDisposable
{
    private readonly string _tempFolder = Path.Combine(Path.GetTempPath(), "LoadTestTests", Guid.NewGuid().ToString("N"));
    private readonly string _outputFolder;
    private readonly string _urlsPath;
    private readonly FakeHttpMessageHandler _handler = new();
    private readonly HtmlContentRetriever _retriever;
    private readonly PageArchiver _archiver;

    public PageArchiverSaveTests()
    {
        Directory.CreateDirectory(_tempFolder);
        _outputFolder = Path.Combine(_tempFolder, "output");
        _urlsPath = Path.Combine(_tempFolder, "urls.txt");

        var httpClient = _handler.CreateClient();
        _retriever = new HtmlContentRetriever(httpClient);
        _archiver = new PageArchiver(new SiteCrawler(new UrlsRetriever(httpClient)), _retriever);
    }

    public void Dispose()
    {
        _retriever.Dispose();
        Directory.Delete(_tempFolder, recursive: true);
    }

    private async Task<string[]> ArchiveAsync(PageArchiveOptions options)
    {
        await _archiver.ArchiveHtmlAsync(options, CancellationToken.None, new());

        return [.. Directory.GetFiles(_outputFolder, "*.html", SearchOption.AllDirectories).Select(Path.GetFileName).Order()];
    }

    [Fact]
    public async Task Only_save_if_term_found_saves_matching_pages()
    {
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/match", "https://example.com/other"]);
        _handler.AddHtml("https://example.com/match", "<html><body>needle</body></html>");
        _handler.AddHtml("https://example.com/other", "<html><body>hay</body></html>");

        var saved = await ArchiveAsync(new() { SitemapUrl = _urlsPath, OutputPath = _outputFolder, ContentSearchTerms = ["needle"], OnlySaveIfTermFound = true });

        Assert.Equal(["match.html"], saved);
    }

    [Theory]
    [InlineData(false, new string[0])]
    [InlineData(true, new[] { "old.html" })]
    public async Task Cross_domain_redirects_are_saved_only_when_enabled(bool scanCrossDomainRedirects, string[] expectedFiles)
    {
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/old"]);
        _handler.AddRedirectedHtml("https://example.com/old", "https://other.com/", "<html><body>hi</body></html>");

        var saved = await ArchiveAsync(new() { SitemapUrl = _urlsPath, OutputPath = _outputFolder, ScanCrossDomainRedirects = scanCrossDomainRedirects });

        Assert.Equal(expectedFiles, saved);
    }

    [Fact]
    public async Task Redirects_to_the_primary_domain_are_saved()
    {
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/old"]);
        _handler.AddRedirectedHtml("https://example.com/old", "https://www.example.com/", "<html><body>hi</body></html>");

        var saved = await ArchiveAsync(new() { SitemapUrl = _urlsPath, OutputPath = _outputFolder, PrimaryDomain = "www.example.com" });

        Assert.Equal(["old.html"], saved);
    }

    [Fact]
    public async Task Csv_reports_status_errors_and_spidered_pages()
    {
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/a"]);
        _handler.AddHtml("https://example.com/a", "<html><body><a href=\"/missing\">missing</a></body></html>");

        await ArchiveAsync(new() { SitemapUrl = _urlsPath, OutputPath = _outputFolder, IsSpiderEnabled = true, PrimaryDomain = "example.com" });

        using var reader = new StreamReader(Assert.Single(Directory.GetFiles(_outputFolder, "*.csv")));
        using var csv = new CsvReader(reader, CultureInfo.InvariantCulture);
        var rows = csv.GetRecords<dynamic>()
            .Select(x => $"{x.Url} {x.StatusCode} {x.IsRetrieveError} {x.IsOnlyFoundBySpider}")
            .ToArray();

        Assert.Equal(["https://example.com/a 200 False False", "https://example.com/missing 404 True True"], rows);
    }

    [Fact]
    public async Task Timed_out_page_does_not_stop_the_run()
    {
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/slow", "https://example.com/good"]);
        _handler.AddHtml("https://example.com/good", "<html><body>hi</body></html>");
        _handler.OnRequest = x =>
        {
            if (x.Url.EndsWith("/slow"))
            {
                throw new TaskCanceledException("Timed out.");
            }
        };

        var saved = await ArchiveAsync(new() { SitemapUrl = _urlsPath, OutputPath = _outputFolder, ThreadCount = 1 });

        Assert.Equal(["good.html"], saved);
    }
}
