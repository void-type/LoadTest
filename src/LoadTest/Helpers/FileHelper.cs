using CsvHelper;
using LoadTest.Models;
using VoidCore.Model.Text;

namespace LoadTest.Helpers;

public static class FileHelper
{
    public static async Task SaveHtmlContentAsync(PageArchiveOptions options, Uri uri, string content, CancellationToken cancellationToken)
    {
        var htmlFileFolder = GetHtmlFileFolder(options, uri);
        var htmlFileName = GetHtmlFileName(uri);
        var htmlFilePath = Path.Combine(htmlFileFolder, htmlFileName);

        if (options.IsVerbose)
        {
            Console.WriteLine($"Writing {content.Length} chars to {htmlFilePath}");
        }

        Directory.CreateDirectory(htmlFileFolder);
        await File.WriteAllTextAsync(htmlFilePath, content, cancellationToken);
    }

    public static string GetHtmlFileFolder(PageArchiveOptions config, Uri uri)
    {
        // Only clean the parts from the URL. The output path is the user's choice and can include "..".
        var folders = uri.Segments[..^1]
            .Select(x => x.TrimEnd('/'))
            .Where(x => x.Length > 0)
            .Select(x => x.GetSafeFileName());

        return Path.Combine([config.OutputPath, "html", uri.Host.GetSafeFileName(), .. folders]);
    }

    public static string GetHtmlFileName(Uri uri)
    {
        var lastUriSegment = uri.Segments[^1];

        if (lastUriSegment.IsNullOrWhiteSpace() || lastUriSegment == "/")
        {
            lastUriSegment = "index";
        }

        lastUriSegment = lastUriSegment.TrimEnd('/');

        // The home page is saved as index.html, so /index needs another name.
        if (uri.AbsolutePath.Trim('/').EqualsIgnoreCase("index"))
        {
            lastUriSegment = "_index";
        }

        return (lastUriSegment + ".html").GetSafeFileName();
    }

    public static async Task SaveResultsCsvAsync(string csvFilePath, PageArchiveResult jobResult)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(csvFilePath)!);
        var csvOptions = new CsvWriterOptions { Quoting = CsvQuoting.WhenNeededOrWhitespace };
        await using var csv = CsvWriter.ToFile(csvFilePath, csvOptions);
        await csv.WriteRecordsAsync(jobResult.PageResults);
    }
}
