using CsvHelper;
using LoadTest.Csv;

namespace LoadTest.Models;

[CsvRecord]
public partial class PageArchivePageResult(Uri url) : ICrawlPageResult
{
    // Without this, the column is named after the constructor parameter.
    [CsvColumn(nameof(Url))]
    [CsvConverter(typeof(UriConverter))]
    public Uri Url { get; } = url;

    [CsvConverter(typeof(UriConverter))]
    public Uri? FinalUrl { get; set; }

    public bool IsRedirected { get; set; }

    public bool IsCrossDomainRedirect { get; set; }

    public int StatusCode { get; set; }

    public bool IsError { get; set; }

    public bool IsRetrieveError { get; set; }

    public bool HtmlSaved { get; set; }

    public bool IsOnlyFoundBySpider { get; set; }

    public bool IsScanError { get; set; }

    [CsvConverter(typeof(UriListConverter))]
    public List<Uri> SpiderLinks { get; set; } = [];

    public bool WasSearchTermsFound { get; set; }

    [CsvConverter(typeof(StringListConverter))]
    public List<string> SearchTermsFoundInHtml { get; set; } = [];

    [CsvConverter(typeof(StringListConverter))]
    public List<string> SearchTermsFoundInText { get; set; } = [];

    // Only for progress. Not part of the archive results.
    int ICrawlPageResult.ErrorCount => IsError || IsRetrieveError || IsScanError ? 1 : 0;
}
