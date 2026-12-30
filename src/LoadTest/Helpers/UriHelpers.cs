using VoidCore.Model.Text;

namespace LoadTest.Helpers;

public static class UriHelpers
{
    /// <summary>
    /// Gets the domain of an HTTP(S) URL, including the port if it isn't the default. Null for anything else, such as a file path.
    /// </summary>
    public static string? GetDomain(string url)
    {
        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri.Authority
            : null;
    }

    /// <summary>
    /// Checks if the URI is on the domain. If the domain doesn't include a port, then any port matches unless <paramref name="isPortStrict"/>,
    /// where only the default port matches.
    /// </summary>
    public static bool IsOnDomain(this Uri uri, string? domain, bool isPortStrict = false)
    {
        var (host, port) = SplitDomain(domain);

        var isPortMatch = port is null ? !isPortStrict || uri.IsDefaultPort : port == uri.Port;

        return isPortMatch && uri.Host.EqualsIgnoreCase(host);
    }

    /// <summary>
    /// Checks if a redirect left the site. Redirects to the primary domain are still on the site.
    /// </summary>
    public static bool IsCrossDomainRedirect(this Uri finalUri, Uri requestedUri, string? primaryDomain)
    {
        return finalUri.Host != requestedUri.Host && !finalUri.IsOnDomain(primaryDomain);
    }

    private static (string? Host, int? Port) SplitDomain(string? domain)
    {
        domain = RemoveScheme(domain);

        if (!Uri.TryCreate($"https://{domain}", UriKind.Absolute, out var uri))
        {
            return (domain, null);
        }

        // Normalized URLs don't include default ports.
        return (uri.Host, uri.Port is 80 or 443 ? null : uri.Port);
    }

    private static string? RemoveScheme(string? domain)
    {
        domain = domain?.Trim();

        return domain is null ? null : GetDomain(domain) ?? domain;
    }

    /// <summary>
    /// Will normalize local URLs to be fully-qualified, and will remove query strings and fragments.
    /// </summary>
    public static Uri? GetNormalizedUri(this string url, string? primaryDomain, string[]? primaryDomainEquivalents, string? foundAt, bool quiet = false)
    {
        try
        {
            // Basic cleanup
            url = url.Trim().ToLowerInvariant().TrimStart('~');
            primaryDomain = RemoveScheme(primaryDomain)?.ToLowerInvariant();

            // Protocol normalization
            if (url.StartsWith("//"))
            {
                url = "https:" + url;
            }
            else if (url.StartsWith("http://"))
            {
                url = "https:" + url[5..];
            }

            // Relative URL resolution
            if (url.StartsWith('/'))
            {
                var hostToUse = !string.IsNullOrWhiteSpace(foundAt) ? new Uri(foundAt).Authority : primaryDomain;

                if (!string.IsNullOrWhiteSpace(hostToUse))
                {
                    var baseUri = new Uri($"https://{hostToUse}");
                    var resolvedUri = new Uri(baseUri, url);
                    url = resolvedUri.ToString();
                }
            }

            // Ensure https for external URLs
            if (!url.StartsWith("https://") && !url.Contains("://"))
            {
                url = "https://" + url;
            }

            var uriBuilder = new UriBuilder(url);

            // Lowercase encoded characters too, so that %C3%89 and É are the same page.
            uriBuilder.Path = uriBuilder.Uri.GetComponents(UriComponents.Path, UriFormat.SafeUnescaped).ToLowerInvariant();

            // Port normalization - remove default ports
            if (uriBuilder.Port == 80 || uriBuilder.Port == 443)
            {
                uriBuilder.Port = -1;
            }

            // Query and fragment removal
            uriBuilder.Query = string.Empty;
            uriBuilder.Fragment = string.Empty;

            // Trailing slash normalization
            if (uriBuilder.Path.Length > 1 && uriBuilder.Path.EndsWith('/'))
            {
                uriBuilder.Path = uriBuilder.Path.TrimEnd('/');
            }

            // Domain equivalents normalization
            var equivalent = primaryDomainEquivalents?.FirstOrDefault(x => uriBuilder.Uri.IsOnDomain(x));

            if (equivalent is not null)
            {
                if (string.IsNullOrWhiteSpace(primaryDomain))
                {
                    throw new InvalidOperationException("--domain-alts requires --domain.");
                }

                var (host, port) = SplitDomain(primaryDomain);
                uriBuilder.Host = host;

                // Keep the original port unless either domain specifies one.
                if (port is not null || SplitDomain(equivalent).Port is not null)
                {
                    uriBuilder.Port = port ?? -1;
                }
            }

            return uriBuilder.Uri;
        }
        catch (Exception ex)
        {
            if (!quiet)
            {
                Console.WriteLine($"Error normalizing {url}. {ex.Message}");
            }

            return null;
        }
    }
}
