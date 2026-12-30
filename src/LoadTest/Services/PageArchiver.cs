using LoadTest.Helpers;
using LoadTest.Models;

namespace LoadTest.Services;

public class PageArchiver(SiteCrawler siteCrawler, HtmlContentRetriever htmlContentRetriever)
{

    /// <summary>
    /// Saves a copy of the page HTML.
    /// </summary>
    /// <remarks>
    /// See <see cref="SiteCrawler.CrawlAsync"/> for how <paramref name="run"/> is used.
    /// </remarks>
    public async Task ArchiveHtmlAsync(PageArchiveOptions options, CancellationToken cancellationToken, RunController? run = null)
    {
        var csvFilePath = $"{options.OutputPath.TrimEnd('/')}/{DateTime.Now:yyyyMMdd_HHmmss}_{nameof(PageArchiver)}.csv";

        var pages = await siteCrawler.CrawlAsync(options, "Performing HTML archive.",
            (uri, isSpiderPass, token) => ProcessPageAsync(options, htmlContentRetriever, uri, isSpiderPass, token), run, cancellationToken);

        if (pages is null)
        {
            return;
        }

        var jobResult = new PageArchiveResult { PageResults = pages };

        WriteErrorCount(jobResult.RetrieveErrorCount, "retrieve error");
        WriteErrorCount(jobResult.ScanErrorCount, "scan error");
        WriteErrorCount(jobResult.OtherErrorCount, "other error");

        await FileHelper.SaveResultsCsvAsync(csvFilePath, jobResult);
        Output.WriteLine($"Results saved to {csvFilePath}");

        void WriteErrorCount(long count, string name)
        {
            Output.WriteLine($"{OutputFormat.Count(count, name)} = {OutputFormat.Percent(count, jobResult.RequestCount)}");
        }
    }

    private static async Task<PageArchivePageResult> ProcessPageAsync(PageArchiveOptions options, HtmlContentRetriever client, Uri uri, bool isSpiderPass, CancellationToken cancellationToken)
    {
        var pageResult = new PageArchivePageResult(uri)
        {
            IsOnlyFoundBySpider = isSpiderPass
        };

        try
        {
            var page = await client.GetContentAsync(options, uri, cancellationToken);

            if (page.FinalUrl is not null)
            {
                // Uri equivalency uses .ToString()
                // We can assume they are both normalized, so we don't need to ignore casing.
                pageResult.FinalUrl = page.FinalUrl;
                pageResult.IsRedirected = uri != pageResult.FinalUrl;
                pageResult.IsCrossDomainRedirect = pageResult.FinalUrl.IsCrossDomainRedirect(uri, options.PrimaryDomain);
            }

            pageResult.IsRetrieveError = page.IsRetrieveError;
            pageResult.StatusCode = page.StatusCode;

            if (pageResult.IsRetrieveError)
            {
                return pageResult;
            }

            if (!options.ScanCrossDomainRedirects && pageResult.IsCrossDomainRedirect)
            {
                if (options.IsVerbose)
                {
                    Output.WriteLine($"Skipping save for {uri} as it is a cross-domain redirect.");
                }

                return pageResult;
            }

            var scanResult = await HtmlScanner.ScanAsync(options, (page.ResponseUrl ?? uri).AbsoluteUri, page.HtmlContent, cancellationToken);

            pageResult.IsScanError = scanResult.IsScanError;
            pageResult.SpiderLinks = scanResult.SpiderLinks;
            pageResult.WasSearchTermsFound = scanResult.SearchTermsFoundInHtml.Count > 0 || scanResult.SearchTermsFoundInText.Count > 0;
            pageResult.SearchTermsFoundInHtml = scanResult.SearchTermsFoundInHtml;
            pageResult.SearchTermsFoundInText = scanResult.SearchTermsFoundInText;

            if (options.IsSaveDisabled)
            {
                if (pageResult.WasSearchTermsFound)
                {
                    Output.WriteLine($"Found search terms {string.Join(", ", pageResult.SearchTermsFoundInHtml.Union(pageResult.SearchTermsFoundInText))} on {uri}");
                }

                return pageResult;
            }

            if (options.OnlySaveIfTermFound)
            {
                if (!pageResult.WasSearchTermsFound)
                {
                    return pageResult;
                }

                Output.WriteLine($"Saving {uri}. Found search terms {string.Join(", ", pageResult.SearchTermsFoundInHtml.Union(pageResult.SearchTermsFoundInText))}");
            }

            await FileHelper.SaveHtmlContentAsync(options, uri, page.HtmlContent, cancellationToken);

            pageResult.HtmlSaved = true;

            return pageResult;
        }
        catch (OperationCanceledException)
        {
            return pageResult;
        }
        catch (Exception ex)
        {
            Output.WriteLine($"Error archiving {uri.OriginalString}. {ex.Message}");
            pageResult.IsError = true;
            return pageResult;
        }
    }
}
