namespace LoadTest.Test;

using LoadTest.Models;
using LoadTest.Services;
using System.Net;

public sealed class PageArchiverContentTypeTests : IDisposable
{
    private readonly string _tempFolder = Path.Combine(Path.GetTempPath(), "LoadTestTests", Guid.NewGuid().ToString("N"));

    public PageArchiverContentTypeTests() => Directory.CreateDirectory(_tempFolder);

    public void Dispose() => Directory.Delete(_tempFolder, recursive: true);

    [Theory]
    [InlineData(false, new string[0])]
    [InlineData(true, new[] { "none.html", "plain.html", "spidered.html" })]
    public async Task Saves_and_spiders_responses_not_labeled_as_html_only_when_ignoring_content_type(bool ignoreContentType, string[] expectedFiles)
    {
        var urlsPath = Path.Combine(_tempFolder, "urls.txt");
        await File.WriteAllLinesAsync(urlsPath, ["https://example.com/plain", "https://example.com/none", "https://example.com/error"]);

        // Strings are served as text/plain and bytes without a content type.
        var httpClient = new FakeHttpMessageHandler()
            .Add("https://example.com/plain", "<html><body><a href=\"/spidered\">more</a></body></html>")
            .Add("https://example.com/none", "<html><body>hi</body></html>"u8.ToArray())
            .Add("https://example.com/error", HttpStatusCode.InternalServerError)
            .AddHtml("https://example.com/spidered", "<html><body>hi</body></html>")
            .CreateClient();

        using var retriever = new HtmlContentRetriever(httpClient);

        await new PageArchiver(new SiteCrawler(new UrlsRetriever(httpClient)), retriever).ArchiveHtmlAsync(new PageArchiveOptions
        {
            SitemapUrl = urlsPath,
            OutputPath = Path.Combine(_tempFolder, "output"),
            PrimaryDomain = "example.com",
            IsSpiderEnabled = true,
            IgnoreContentType = ignoreContentType,
        }, CancellationToken.None, new());

        Assert.Equal(expectedFiles, Directory.GetFiles(_tempFolder, "*.html", SearchOption.AllDirectories).Select(Path.GetFileName).Order());
    }
}
