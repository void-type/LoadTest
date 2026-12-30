namespace LoadTest.Helpers;

public static class HttpRequestHelper
{
    private static readonly HttpRequestOptionsKey<HeaderSettings> HeaderSettingsKey = new(nameof(HeaderSettings));

    // These don't hold secrets, and some sites respond differently without them.
    private static readonly string[] HeadersSafeForAnySite = ["User-Agent", "Accept", "Accept-Encoding", "Accept-Language"];

    /// <summary>
    /// Apply custom headers and User-Agent to an HttpRequestMessage.
    /// </summary>
    /// <remarks>
    /// Custom headers are only sent to the site of the <paramref name="requestedUri"/> and <paramref name="trustedDomains"/>, including after redirects.
    /// </remarks>
    /// <param name="request">Request to add headers to.</param>
    /// <param name="customHeaders">Headers formatted as "Key: Value".</param>
    /// <param name="userAgent">User-Agent, sent to every site.</param>
    /// <param name="trustedDomains">Other domains that custom headers can be sent to.</param>
    /// <param name="requestedUri">For a page's resources, the URL of the page before redirects. Defaults to the URL of the request.</param>
    public static void ApplyHeaders(HttpRequestMessage request, List<string>? customHeaders, string? userAgent, string?[]? trustedDomains = null, Uri? requestedUri = null)
    {
        requestedUri ??= request.RequestUri;

        if (requestedUri is null)
        {
            throw new ArgumentException("The request needs a URL.", nameof(request));
        }

        request.Options.Set(HeaderSettingsKey, new(requestedUri, customHeaders, userAgent, trustedDomains));
        ApplyAllowedHeaders(request);
    }

    /// <summary>
    /// Set headers for the request's current URL, leaving out those that shouldn't be sent there. Call again after a redirect changes the URL.
    /// </summary>
    public static void ApplyAllowedHeaders(HttpRequestMessage request)
    {
        if (request.RequestUri is null || !request.Options.TryGetValue(HeaderSettingsKey, out var settings))
        {
            return;
        }

        request.Headers.Clear();
        AddHeaders(request, GetHeadersFor(settings.CustomHeaders, settings.RequestedUri, request.RequestUri, settings.TrustedDomains), settings.UserAgent);
    }

    /// <summary>
    /// Get the custom headers that can be sent to <paramref name="targetUri"/> while loading <paramref name="requestedUri"/>.
    /// </summary>
    /// <returns>All headers if the target is on the same site or a trusted domain. Otherwise, only those that can't hold secrets.</returns>
    public static List<KeyValuePair<string, string>> GetHeadersFor(List<string>? customHeaders, Uri requestedUri, Uri targetUri, string?[]? trustedDomains)
    {
        var headers = ParseHeaders(customHeaders);

        return IsTrusted(requestedUri, targetUri, trustedDomains)
            ? headers
            : headers.FindAll(x => HeadersSafeForAnySite.Contains(x.Key, StringComparer.OrdinalIgnoreCase));
    }

    private static bool IsTrusted(Uri requestedUri, Uri targetUri, string?[]? trustedDomains)
    {
        // Don't send headers in clear text if they were meant to be encrypted.
        if (requestedUri.Scheme == Uri.UriSchemeHttps && targetUri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        // Another port can be another app, so it's only trusted if the domain includes it.
        return targetUri.Authority == requestedUri.Authority ||
            (trustedDomains?.Any(x => !string.IsNullOrWhiteSpace(x) && targetUri.IsOnDomain(x, isPortStrict: true)) ?? false);
    }

    private static void AddHeaders(HttpRequestMessage request, List<KeyValuePair<string, string>> customHeaders, string? userAgent)
    {
        if (!string.IsNullOrWhiteSpace(userAgent))
        {
            request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        }

        foreach (var (key, value) in customHeaders)
        {
            request.Headers.TryAddWithoutValidation(key, value);
        }
    }

    private static List<KeyValuePair<string, string>> ParseHeaders(List<string>? customHeaders)
    {
        var headers = new List<KeyValuePair<string, string>>();

        foreach (var header in customHeaders ?? [])
        {
            var separatorIndex = header.IndexOf(':');

            if (separatorIndex < 1)
            {
                continue;
            }

            headers.Add(new(header[..separatorIndex].Trim(), header[(separatorIndex + 1)..].Trim()));
        }

        return headers;
    }

    private sealed record HeaderSettings(Uri RequestedUri, List<string>? CustomHeaders, string? UserAgent, string?[]? TrustedDomains);
}
