namespace LoadTest.Test;

using LoadTest.Models;
using LoadTest.Services;

public sealed class PageArchiverNoSaveTests : IDisposable
{
    private readonly string _tempFolder = Path.Combine(Path.GetTempPath(), "LoadTestTests", Guid.NewGuid().ToString("N"));
    private readonly string _outputFolder;
    private readonly string _urlsPath;
    private readonly HtmlContentRetriever _retriever;
    private readonly PageArchiver _archiver;

    public PageArchiverNoSaveTests()
    {
        Directory.CreateDirectory(_tempFolder);
        _outputFolder = Path.Combine(_tempFolder, "output");
        _urlsPath = Path.Combine(_tempFolder, "urls.txt");
        File.WriteAllLines(_urlsPath, ["https://example.com/match", "https://example.com/other"]);

        var httpClient = new FakeHttpMessageHandler()
            .AddHtml("https://example.com/match", "<html><body>needle</body></html>")
            .AddHtml("https://example.com/other", "<html><body>hay</body></html>")
            .CreateClient();

        _retriever = new HtmlContentRetriever(httpClient);
        _archiver = new PageArchiver(new SiteCrawler(new UrlsRetriever(httpClient)), _retriever);
    }

    public void Dispose()
    {
        _retriever.Dispose();
        Directory.Delete(_tempFolder, recursive: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task No_save_writes_search_results_but_no_html(bool onlySaveIfTermFound)
    {
        await _archiver.ArchiveHtmlAsync(new PageArchiveOptions
        {
            SitemapUrl = _urlsPath,
            OutputPath = _outputFolder,
            ContentSearchTerms = ["needle"],
            OnlySaveIfTermFound = onlySaveIfTermFound,
            IsSaveDisabled = true,
        }, CancellationToken.None, new());

        Assert.Empty(Directory.GetFiles(_outputFolder, "*.html", SearchOption.AllDirectories));

        var rows = await File.ReadAllLinesAsync(Assert.Single(Directory.GetFiles(_outputFolder, "*.csv")));
        Assert.Equal(3, rows.Length);
        Assert.Contains("needle", Assert.Single(rows, x => x.StartsWith("https://example.com/match")));
        Assert.DoesNotContain("needle", Assert.Single(rows, x => x.StartsWith("https://example.com/other")));
    }
}
