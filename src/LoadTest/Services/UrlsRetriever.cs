using LoadTest.Helpers;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace LoadTest.Services;

public class UrlsRetriever(HttpClient httpClient)
{
    /// <summary>
    /// Get URLs from a local file, local/remote sitemap (plain or gzipped), or a root domain whose robots.txt lists sitemaps.
    /// </summary>
    /// <remarks>
    /// Sitemaps that can't be read are logged and skipped. <paramref name="onSitemapError"/> is called for each.
    /// Custom headers aren't sent to other sites after a redirect, unless they're one of the <paramref name="trustedDomains"/>.
    /// </remarks>
    public async Task<string[]> GetUrlsAsync(string path, List<string>? customHeaders, string? userAgent, CancellationToken cancellationToken,
        Action? onSitemapError = null, string?[]? trustedDomains = null)
    {
        if (!File.Exists(path) && UriHelpers.GetDomain(path) is null)
        {
            throw new FileNotFoundException($"'{path}' isn't a URL or an existing file.");
        }

        var urls = File.Exists(path) && !path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
            ? await GetUrlsFromUrlListFileAsync(path, cancellationToken)
            : await GetUrlsFromSitemapUrlAsync(path, new(customHeaders, userAgent, trustedDomains), onSitemapError, cancellationToken);

        Output.WriteLine($"Found {OutputFormat.Count(urls.Length, "URL")}.");

        return urls;
    }

    /// <summary>
    /// Get URLs and save them to a local file.
    /// </summary>
    public async Task SaveUrlsAsync(string path, string outputPath, List<string>? customHeaders, string? userAgent,
        string? primaryDomain, string[]? primaryDomainEquivalents, CancellationToken cancellationToken)
    {
        var urls = (await GetUrlsAsync(path, customHeaders, userAgent, cancellationToken, trustedDomains: [primaryDomain, .. primaryDomainEquivalents ?? []]))
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.GetNormalizedUri(primaryDomain, primaryDomainEquivalents, null))
            .Where(x => x is not null)
            .Select(x => x!.ToString())
            .Distinct()
            .ToArray();

        if (urls.Length == 0)
        {
            Output.WriteLine("No URLs found. Exiting.");
            return;
        }

        Output.WriteLine($"Writing URLs to {outputPath}.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        await File.WriteAllLinesAsync(outputPath, urls, cancellationToken);
    }

    private static async Task<string[]> GetUrlsFromUrlListFileAsync(string filePath, CancellationToken cancellationToken)
    {
        Output.WriteLine("Getting URLs from file.");
        return (await File.ReadAllLinesAsync(filePath, cancellationToken))
            .Distinct()
            .ToArray();
    }

    private async Task<string[]> GetUrlsFromSitemapUrlAsync(string sitemapUrl, HeaderOptions headers, Action? onSitemapError, CancellationToken cancellationToken)
    {
        Output.WriteLine("Getting URLs from sitemap.");

        var sitemapUrls = await GetSitemapUrlsFromRobotsAsync(sitemapUrl, headers, cancellationToken) ?? [sitemapUrl];

        var urls = new List<string>();
        var visitedSitemapUrls = new HashSet<string>();

        foreach (var url in sitemapUrls)
        {
            urls.AddRange(await GetUrlsFromSitemapRecursiveAsync(url, headers, visitedSitemapUrls, onSitemapError, cancellationToken));
        }

        return urls
            .Distinct()
            .ToArray();
    }

    /// <summary>
    /// If the path is a root domain, finds sitemap URLs in its robots.txt, falling back to /sitemap.xml
    /// if robots.txt is missing or lists none. Returns null if the path isn't a root domain.
    /// </summary>
    private async Task<string[]?> GetSitemapUrlsFromRobotsAsync(string path, HeaderOptions headers, CancellationToken cancellationToken)
    {
        var robotsUri = SitemapHelpers.GetRobotsUri(path);

        if (robotsUri is null)
        {
            return null;
        }

        var defaultSitemapUrl = new Uri(robotsUri, "/sitemap.xml").ToString();

        Output.WriteLine($"Looking for sitemaps in {robotsUri}.");

        try
        {
            var robotsContent = Encoding.UTF8.GetString(await GetBytesAsync(robotsUri.ToString(), headers, cancellationToken));
            var sitemapUrls = SitemapHelpers.GetSitemapUrlsFromRobots(robotsContent);

            if (sitemapUrls.Length == 0)
            {
                Output.WriteLine($"No sitemaps found in {robotsUri}. Trying {defaultSitemapUrl}.");

                return [defaultSitemapUrl];
            }

            return sitemapUrls;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Output.WriteLine($"Timed out retrieving robots.txt at {robotsUri}. Trying {defaultSitemapUrl}.");

            return [defaultSitemapUrl];
        }
        catch (HttpRequestException ex)
        {
            Output.WriteLine($"Error retrieving robots.txt at {robotsUri} ({OutputFormat.RequestError(ex)}). Trying {defaultSitemapUrl}.");

            return [defaultSitemapUrl];
        }
        catch (InvalidDataException ex)
        {
            Output.WriteLine($"Error reading robots.txt at {robotsUri} (Exception: {ex.Message}). Trying {defaultSitemapUrl}.");

            return [defaultSitemapUrl];
        }
    }

    private async Task<List<string>> GetUrlsFromSitemapRecursiveAsync(string sitemapUrl, HeaderOptions headers, HashSet<string> visitedSitemapUrls, Action? onSitemapError, CancellationToken cancellationToken)
    {
        // Sitemaps can list each other, or themselves.
        if (!visitedSitemapUrls.Add(sitemapUrl))
        {
            return [];
        }

        try
        {
            var xml = await GetSitemapXmlAsync(sitemapUrl, headers, cancellationToken);

            var urls = new List<string>();

            var urlSet = xml.DescendantsAndSelf()
                .FirstOrDefault(x => x.Name.LocalName == "urlset");

            if (urlSet is not null)
            {
                var locs = xml.Descendants()
                    // Skip nested locations, such as image:loc.
                    .Where(x => x.Name.LocalName == "loc" && x.Parent?.Name.LocalName == "url")
                    .Select(x => x.Value);

                urls.AddRange(locs);

                var alts = xml.Descendants()
                    .Where(x => x.Name.LocalName == "link" && x.Attribute("rel")?.Value == "alternate" && !string.IsNullOrWhiteSpace(x.Attribute("href")?.Value))
                    .Select(x => x.Attribute("href")!.Value);

                urls.AddRange(alts);
            }

            var childSitemapUrls = xml
                .DescendantsAndSelf()
                .Where(x => x.Name.LocalName == "sitemap")
                .SelectMany(sitemap => sitemap.Descendants()
                    .Where(loc => loc.Name.LocalName == "loc")
                    .Select(x => x.Value));

            foreach (var childSitemapUrl in childSitemapUrls)
            {
                // Also keeps a remote sitemap from reading local or network files.
                if (UriHelpers.GetDomain(childSitemapUrl) is null)
                {
                    Output.WriteLine($"Skipping child sitemap at {childSitemapUrl} because it isn't an HTTP(S) URL.");
                    onSitemapError?.Invoke();
                    continue;
                }

                Output.WriteLine($"Following child sitemap at {childSitemapUrl}.");
                urls.AddRange(await GetUrlsFromSitemapRecursiveAsync(childSitemapUrl, headers, visitedSitemapUrls, onSitemapError, cancellationToken));
            }

            return urls;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Output.WriteLine($"Timed out retrieving sitemap at {sitemapUrl}.");
            onSitemapError?.Invoke();

            return [];
        }
        catch (HttpRequestException ex)
        {
            Output.WriteLine($"Error retrieving sitemap at {sitemapUrl} ({OutputFormat.RequestError(ex)}).");
            onSitemapError?.Invoke();

            return [];
        }
        catch (Exception ex) when (ex is XmlException or InvalidDataException)
        {
            Output.WriteLine($"Error reading sitemap at {sitemapUrl} (Exception: {ex.Message}).");
            onSitemapError?.Invoke();

            return [];
        }
    }

    /// <summary>
    /// Can get XML from a file or URL. Gzipped sitemaps are decompressed.
    /// </summary>
    private async Task<XElement> GetSitemapXmlAsync(string sitemapUrl, HeaderOptions headers, CancellationToken cancellationToken)
    {
        var content = File.Exists(sitemapUrl)
            ? await File.ReadAllBytesAsync(sitemapUrl, cancellationToken)
            : await GetBytesAsync(sitemapUrl, headers, cancellationToken);

        return XElement.Parse(await SitemapHelpers.DecodeSitemapAsync(content, cancellationToken));
    }

    private async Task<byte[]> GetBytesAsync(string url, HeaderOptions headers, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        HttpRequestHelper.ApplyHeaders(request, headers.CustomHeaders, headers.UserAgent, headers.TrustedDomains);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadDecodedBytesAsync(cancellationToken);
    }

    private sealed record HeaderOptions(List<string>? CustomHeaders, string? UserAgent, string?[]? TrustedDomains);
}
